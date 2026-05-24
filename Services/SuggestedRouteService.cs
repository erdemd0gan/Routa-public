using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Routa.Data;
using Routa.DTOs;
using Routa.Models;
using System.Text.Json;

namespace Routa.Services;

public class SuggestedRouteService : ISuggestedRouteService
{
    private readonly IPlaceService _placeService;
    private readonly ApplicationDbContext _db;
    private readonly IDistributedCache _cache;
    private readonly ILogger<SuggestedRouteService> _logger;

    private const double MinRatingIfPresent = 3.05;
    private const double MaxLegKm = 3.2;
    private const int TargetRouteCount = 3;
    private const int StopsPerRoute = 3;

    private static readonly RoutaCategory[][][] SlotProfiles =
    {
        // Rota 1: gez + kahve + yemek
        new[]
        {
            new[] { RoutaCategory.Culture, RoutaCategory.Park, RoutaCategory.Shopping, RoutaCategory.Activity },
            new[] { RoutaCategory.Cafe, RoutaCategory.Culture, RoutaCategory.Park, RoutaCategory.Shopping },
            new[] { RoutaCategory.Restaurant, RoutaCategory.PubBar, RoutaCategory.Cafe }
        },
        // Rota 2: park/aktivite + mola + akşam
        new[]
        {
            new[] { RoutaCategory.Park, RoutaCategory.Activity, RoutaCategory.Culture },
            new[] { RoutaCategory.Cafe, RoutaCategory.Shopping, RoutaCategory.Culture },
            new[] { RoutaCategory.PubBar, RoutaCategory.Restaurant, RoutaCategory.Cafe }
        },
        // Rota 3: alışveriş + kahve + yemek
        new[]
        {
            new[] { RoutaCategory.Shopping, RoutaCategory.Culture, RoutaCategory.Park },
            new[] { RoutaCategory.Cafe, RoutaCategory.Culture, RoutaCategory.Shopping },
            new[] { RoutaCategory.Restaurant, RoutaCategory.PubBar, RoutaCategory.Cafe }
        }
    };

    public SuggestedRouteService(
        IPlaceService placeService,
        ApplicationDbContext db,
        IDistributedCache cache,
        ILogger<SuggestedRouteService> logger)
    {
        _placeService = placeService;
        _db = db;
        _cache = cache;
        _logger = logger;
    }

    public async Task<PublicSuggestedRoutesResponseDto> GetPublicSuggestedRoutesAsync(
        double latitude,
        double longitude,
        int radiusMeters,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (radiusMeters < 200)
                radiusMeters = 200;

            // Tek çağrıda en fazla ~20 sonuç geliyor; çeşitli rota üretmek için yarıçapları birleştir.
            var candidates = await MergeNearbyCandidatesAsync(
                latitude,
                longitude,
                radiusMeters,
                cancellationToken);

            if (candidates.Count == 0)
            {
                return new PublicSuggestedRoutesResponseDto
                {
                    Routes = new List<PublicSuggestedRouteDto>()
                };
            }

            var radiusKm = Math.Max(radiusMeters / 1000.0, 0.001);

            Dictionary<string, int> favCounts;
            try
            {
                favCounts = await GetFavoriteCountsAsync(candidates.Select(p => p.Id).ToList(), cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Favori sayıları okunamadı; rating odaklı devam ediliyor.");
                favCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            }

            var maxFav = favCounts.Count == 0 ? 0 : favCounts.Values.Max();

            var scored = candidates
                .Select(p =>
                {
                    favCounts.TryGetValue(p.Id, out var fav);
                    var favNorm = maxFav <= 0 ? 0.0 : Math.Clamp(fav / (double)maxFav, 0.0, 1.0);
                    return (Place: p, Score: GeneralPopularityScore(p, favNorm, latitude, longitude, radiusKm));
                })
                .OrderByDescending(x => x.Score)
                .ToList();

            // AI rotası yerine deterministik: popüler + yakın + tema uyumu (kullanıcıya saçma sürpriz yok)
            var routes = await BuildThreeHeuristicRoutesNonRepeatingAsync(scored, latitude, longitude, radiusMeters, cancellationToken);

            return new PublicSuggestedRoutesResponseDto { Routes = routes };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Genel önerilen rota üretimi başarısız.");
            return new PublicSuggestedRoutesResponseDto { Routes = new List<PublicSuggestedRouteDto>() };
        }
    }

    private async Task<List<PublicSuggestedRouteDto>> BuildThreeHeuristicRoutesNonRepeatingAsync(
        List<(PlaceDto Place, double Score)> scored,
        double anchorLat,
        double anchorLon,
        int radiusMeters,
        CancellationToken cancellationToken)
    {
        // Aynı lokasyon için yakın zamanda gösterilen rota kombinasyonlarını hatırla,
        // bir sonraki çağrıda aynı rotaları tekrar seçme.
        var recent = await LoadRecentRouteSignaturesAsync(anchorLat, anchorLon, radiusMeters, cancellationToken);

        var candidates = GenerateRouteCandidates(scored, anchorLat, anchorLon);
        if (candidates.Count == 0)
            return new List<PublicSuggestedRouteDto>();

        // 1) Önce "recent" içinde olmayanlardan seç
        var picked = PickBestDiverseThree(candidates, recent, allowRepeatSignatures: false);

        // 2) Eğer havuz çok küçükse, tekrar imkanı aç (yine de yer tekrarını minimum tutar)
        if (picked.Count < TargetRouteCount)
            picked = PickBestDiverseThree(candidates, recent, allowRepeatSignatures: true);

        // 3) Redis'te biriken imzalar tüm adayları eleyebiliyor — son çare: recent yok say
        if (picked.Count < TargetRouteCount)
            picked = PickBestDiverseThree(candidates, new HashSet<string>(StringComparer.Ordinal), allowRepeatSignatures: true);

        // 4) Aday listesi yetersizse klasik 3 rota üreticisiyle tamamla (farklı imza)
        if (picked.Count < TargetRouteCount)
            picked = FillRoutesFromHeuristicFallback(scored, anchorLat, anchorLon, picked);

        // Cache güncelle: bu response'ta kullanılan rota signature'larını ekle
        await SaveRecentRouteSignaturesAsync(anchorLat, anchorLon, radiusMeters, picked.Select(p => p.Signature).ToList(), cancellationToken);

        return picked
            .Take(TargetRouteCount)
            .Select((p, idx) => new PublicSuggestedRouteDto
            {
                Title = HeuristicRouteTitle(idx, p.Stops),
                Stops = p.Stops.ToList(),
                ApproxDurationMinutes = EstimateDurationMinutes(p.Stops.Count),
                Source = "heuristic"
            })
            .ToList();
    }

    private async Task<List<PlaceDto>> MergeNearbyCandidatesAsync(
        double latitude,
        double longitude,
        int baseRadiusMeters,
        CancellationToken cancellationToken)
    {
        var radii = new[]
        {
            baseRadiusMeters,
            Math.Min(8000, Math.Max(200, baseRadiusMeters * 2)),
            8000
        }.Distinct().OrderBy(r => r).ToList();

        var merged = new List<PlaceDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var r in radii)
        {
            var batch = await _placeService.NearbyPlacesAsync(
                latitude,
                longitude,
                r,
                category: null,
                cancellationToken: cancellationToken);

            foreach (var p in batch)
            {
                if (!IsAcceptableCandidate(p) || NonLeisurePlaceFilter.ShouldExclude(p))
                    continue;
                if (string.IsNullOrWhiteSpace(p.Id) || !seen.Add(p.Id))
                    continue;
                merged.Add(p);
            }

            if (merged.Count >= 45)
                break;
        }

        return merged;
    }

    private List<RouteCandidate> FillRoutesFromHeuristicFallback(
        List<(PlaceDto Place, double Score)> scored,
        double anchorLat,
        double anchorLon,
        List<RouteCandidate> picked)
    {
        var scoreById = scored
            .GroupBy(x => x.Place.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Score, StringComparer.Ordinal);

        var sigs = new HashSet<string>(picked.Select(p => p.Signature), StringComparer.Ordinal);
        var fallback = BuildThreeHeuristicRoutes(scored, anchorLat, anchorLon);

        foreach (var route in fallback)
        {
            if (picked.Count >= TargetRouteCount)
                break;
            var stops = route.Stops;
            if (stops.Count != StopsPerRoute)
                continue;
            var sig = string.Join("|", stops.Select(s => s.Id).OrderBy(x => x, StringComparer.Ordinal));
            if (sigs.Contains(sig))
                continue;
            sigs.Add(sig);
            var sum = stops.Sum(s => scoreById.GetValueOrDefault(s.Id, 0.0));
            picked.Add(new RouteCandidate(sig, stops, sum));
        }

        return picked;
    }

    private sealed record RouteCandidate(string Signature, IReadOnlyList<PlaceDto> Stops, double ScoreSum);

    private static bool IsFoodCategory(RoutaCategory c) =>
        c is RoutaCategory.Restaurant or RoutaCategory.Cafe or RoutaCategory.PubBar or RoutaCategory.NightClub;

    private static bool IsAcceptableRoute(IReadOnlyList<PlaceDto> stops)
    {
        if (stops.Count != StopsPerRoute) return false;
        var distinctCats = stops.Select(s => s.Category).Distinct().Count();
        if (distinctCats < 2) return false; // aynı kategori 3 kez olmasın
        if (stops.All(s => IsFoodCategory(s.Category))) return false; // tüm gün yemek olmasın
        return true;
    }

    private List<RouteCandidate> GenerateRouteCandidates(
        List<(PlaceDto Place, double Score)> scored,
        double anchorLat,
        double anchorLon)
    {
        var all = scored.Select(x => x.Place).ToList();
        if (all.Count < StopsPerRoute)
            return new List<RouteCandidate>();

        var scoreById = scored
            .GroupBy(x => x.Place.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Score, StringComparer.Ordinal);

        var list = new List<RouteCandidate>();

        // Farklı slot profilleri ve offset'ler ile çok sayıda rota adayı üret
        var offsets = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18 };
        for (var profileIndex = 0; profileIndex < SlotProfiles.Length; profileIndex++)
        {
            var slots = SlotProfiles[profileIndex];
            foreach (var off in offsets)
            {
                var stops = SelectThreeDeterministic(all, anchorLat, anchorLon, slots, scoreById, off);
                if (!IsAcceptableRoute(stops))
                    continue;

                // Signature: sıradan bağımsız (aynı 3 yer farklı sırayla da aynı kabul)
                var sig = string.Join("|", stops.Select(s => s.Id).OrderBy(x => x, StringComparer.Ordinal));
                var sum = stops.Sum(s => scoreById.GetValueOrDefault(s.Id, 0.0));
                list.Add(new RouteCandidate(sig, stops, sum));
            }
        }

        // Aynı signature'ları birleştir (en yüksek skoru tut)
        return list
            .GroupBy(x => x.Signature, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(x => x.ScoreSum).First())
            .OrderByDescending(x => x.ScoreSum)
            .ToList();
    }

    private List<RouteCandidate> PickBestDiverseThree(
        List<RouteCandidate> candidates,
        HashSet<string> recentSignatures,
        bool allowRepeatSignatures)
    {
        var picked = new List<RouteCandidate>(TargetRouteCount);
        var usedPlaces = new HashSet<string>(StringComparer.Ordinal);

        foreach (var c in candidates)
        {
            if (!allowRepeatSignatures && recentSignatures.Contains(c.Signature))
                continue;

            // Aynı response içinde mekan tekrarına izin verme (mümkünse)
            if (c.Stops.Any(s => usedPlaces.Contains(s.Id)))
                continue;

            picked.Add(c);
            foreach (var s in c.Stops) usedPlaces.Add(s.Id);

            if (picked.Count == TargetRouteCount)
                break;
        }

        // Eğer tamamen benzersiz 3 rota seçilemediyse: yine de signature filtresine uyarak doldur.
        if (picked.Count < TargetRouteCount)
        {
            foreach (var c in candidates)
            {
                if (picked.Count == TargetRouteCount) break;
                if (!allowRepeatSignatures && recentSignatures.Contains(c.Signature)) continue;
                if (picked.Any(p => p.Signature == c.Signature)) continue;
                picked.Add(c);
            }
        }

        // Hala 3 değilse: artık place çakışmasına da izin ver (ama rota signature farklı kalsın)
        if (picked.Count < TargetRouteCount)
        {
            foreach (var c in candidates)
            {
                if (picked.Count == TargetRouteCount) break;
                if (!allowRepeatSignatures && recentSignatures.Contains(c.Signature)) continue;
                if (picked.Any(p => p.Signature == c.Signature)) continue;
                picked.Add(c);
            }
        }

        return picked;
    }

    private static string BuildRecentCacheKey(double lat, double lng, int radiusMeters)
    {
        // Yaklaşık grid (F3) ile aynı bölgede "yakın" sonuçları paylaş
        var latKey = lat.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
        var lngKey = lng.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
        var rKey = Math.Clamp(radiusMeters, 200, 8000);
        return $"suggested_routes_recent_{latKey}_{lngKey}_{rKey}";
    }

    private async Task<HashSet<string>> LoadRecentRouteSignaturesAsync(
        double lat,
        double lng,
        int radiusMeters,
        CancellationToken cancellationToken)
    {
        try
        {
            var key = BuildRecentCacheKey(lat, lng, radiusMeters);
            var raw = await _cache.GetStringAsync(key, cancellationToken);
            if (string.IsNullOrWhiteSpace(raw))
                return new HashSet<string>(StringComparer.Ordinal);

            var list = JsonSerializer.Deserialize<List<string>>(raw) ?? new List<string>();
            return new HashSet<string>(list.Where(s => !string.IsNullOrWhiteSpace(s)), StringComparer.Ordinal);
        }
        catch
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    private async Task SaveRecentRouteSignaturesAsync(
        double lat,
        double lng,
        int radiusMeters,
        List<string> newOnes,
        CancellationToken cancellationToken)
    {
        if (newOnes.Count == 0) return;
        try
        {
            var key = BuildRecentCacheKey(lat, lng, radiusMeters);
            var raw = await _cache.GetStringAsync(key, cancellationToken);
            var list = string.IsNullOrWhiteSpace(raw)
                ? new List<string>()
                : JsonSerializer.Deserialize<List<string>>(raw) ?? new List<string>();

            foreach (var s in newOnes)
            {
                if (!string.IsNullOrWhiteSpace(s))
                    list.Add(s);
            }

            // FIFO: çok birikince tüm adaylar "recent" sayılıp tek rota kalıyordu.
            const int maxRecent = 12;
            while (list.Count > maxRecent)
                list.RemoveAt(0);

            await _cache.SetStringAsync(
                key,
                JsonSerializer.Serialize(list),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6) },
                cancellationToken);
        }
        catch
        {
            // ignore
        }
    }

    private List<PublicSuggestedRouteDto> BuildThreeHeuristicRoutes(
        List<(PlaceDto Place, double Score)> scored,
        double anchorLat,
        double anchorLon)
    {
        var all = scored.Select(x => x.Place).ToList();
        var scoreById = scored
            .GroupBy(x => x.Place.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Score, StringComparer.Ordinal);

        // Aynı yanıt içinde tekrarları minimuma indir.
        // Eğer havuz 9'dan küçükse tamamen benzersiz rota mümkün olmayabilir.
        var used = new HashSet<string>(StringComparer.Ordinal);
        var routes = new List<PublicSuggestedRouteDto>();

        for (var r = 0; r < TargetRouteCount; r++)
        {
            var slots = SlotProfiles[r % SlotProfiles.Length];
            var startOffset = (r * 6) % Math.Max(1, all.Count);

            // 1) Önce kullanılmamışlardan seçmeye çalış
            var remaining = all.Where(p => !used.Contains(p.Id)).ToList();
            var stops = SelectThreeDeterministic(remaining, anchorLat, anchorLon, slots, scoreById, startOffset);

            // 2) Havuz yetersizse: eksik kalanları en az tekrar ile tamamla
            if (stops.Count < StopsPerRoute)
            {
                var needed = StopsPerRoute - stops.Count;
                var fallbackPool = all
                    .Where(p => stops.All(x => x.Id != p.Id))
                    .OrderByDescending(p => scoreById.GetValueOrDefault(p.Id, 0.0))
                    .ThenBy(p => HaversineKm(anchorLat, anchorLon, p.Latitude, p.Longitude))
                    .ToList();

                foreach (var p in fallbackPool)
                {
                    if (needed <= 0) break;
                    // Eğer mümkünse daha önce kullanılanı en sona bırak
                    if (used.Contains(p.Id) && remaining.Count >= needed)
                        continue;
                    stops.Add(p);
                    needed--;
                }
            }

            // global used güncelle
            foreach (var s in stops)
                used.Add(s.Id);

            routes.Add(new PublicSuggestedRouteDto
            {
                Title = HeuristicRouteTitle(r, stops),
                Stops = stops,
                ApproxDurationMinutes = EstimateDurationMinutes(stops.Count),
                Source = "heuristic"
            });
        }

        return routes;
    }

    private static string HeuristicRouteTitle(int routeIndex, IReadOnlyList<PlaceDto> stops)
    {
        if (stops.Count == 0)
            return routeIndex switch { 0 => "Rota I", 1 => "Rota II", _ => "Rota III" };

        return routeIndex switch
        {
            0 => "Gezi & keşif",
            1 => "Mola rotası",
            _ => "Lezzet & eğlence"
        };
    }

    private static bool IsAcceptableCandidate(PlaceDto p)
    {
        if (string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Name))
            return false;
        if (p.Latitude is 0 or > 90 or < -90 || p.Longitude is 0 or > 180 or < -180)
            return false;
        if (p.Rating is < MinRatingIfPresent)
            return false;
        return true;
    }

    private static double GeneralPopularityScore(PlaceDto place, double favoriteNorm, double anchorLat, double anchorLon, double radiusKm)
    {
        var distKm = HaversineKm(anchorLat, anchorLon, place.Latitude, place.Longitude);
        var distScore = Math.Max(0.0, 1.0 - distKm / radiusKm);
        var rating = (place.Rating ?? 3.8) / 5.0;
        // Popülerlik: rating (Google) + favori sayısı (yerel) + yakınlık
        return 0.20 * distScore + 0.55 * rating + 0.25 * favoriteNorm;
    }

    private static List<PlaceDto> BuildDiversePool(
        List<(PlaceDto Place, double Score)> scored,
        int maxSize)
    {
        var result = new List<PlaceDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var cat in Enum.GetValues<RoutaCategory>())
        {
            foreach (var (place, _) in scored.Where(x => x.Place.Category == cat))
            {
                if (seen.Add(place.Id))
                    result.Add(place);
                if (result.Count >= maxSize)
                    return result;
            }
        }

        foreach (var (place, _) in scored)
        {
            if (seen.Add(place.Id))
                result.Add(place);
            if (result.Count >= maxSize)
                break;
        }

        return result;
    }

    private static List<PlaceDto> SelectThreeDeterministic(
        IReadOnlyList<PlaceDto> rankedByScore,
        double anchorLat,
        double anchorLon,
        RoutaCategory[][] slots,
        IReadOnlyDictionary<string, double> scoreById,
        int startOffset)
    {
        // Skora göre sıralı bir liste; startOffset ile rota bazında çeşitlilik sağlar.
        var ordered = rankedByScore
            .OrderByDescending(p => scoreById.GetValueOrDefault(p.Id, 0.0))
            .ThenBy(p => HaversineKm(anchorLat, anchorLon, p.Latitude, p.Longitude))
            .ToList();
        if (ordered.Count == 0)
            return new List<PlaceDto>();

        // Offset rotayı aynı "top 3"e kilitlemesin diye listeyi döndür.
        var list = new List<PlaceDto>(ordered.Count);
        startOffset = Math.Clamp(startOffset, 0, ordered.Count - 1);
        list.AddRange(ordered.Skip(startOffset));
        if (startOffset > 0)
            list.AddRange(ordered.Take(startOffset));

        if (list.Count == 0)
            return new List<PlaceDto>();
        if (list.Count <= StopsPerRoute)
            return list.Take(StopsPerRoute).ToList();

        var picks = new List<PlaceDto>();
        PlaceDto? last = null;

        for (var slotIndex = 0; slotIndex < StopsPerRoute; slotIndex++)
        {
            var preferred = slots[slotIndex];
            PlaceDto? best = null;
            var bestScore = double.MinValue;

            foreach (var p in list)
            {
                if (picks.Any(x => x.Id == p.Id))
                    continue;
                if (!preferred.Contains(p.Category))
                    continue;
                // Aynı kategoriyi tekrar etme (alternatif varsa)
                if (picks.Any() && picks.Any(x => x.Category == p.Category) &&
                    list.Any(x => !picks.Any(y => y.Id == x.Id) && preferred.Contains(x.Category) && !picks.Any(y => y.Category == x.Category)))
                    continue;
                if (last != null)
                {
                    var leg = HaversineKm(last.Latitude, last.Longitude, p.Latitude, p.Longitude);
                    if (leg > MaxLegKm)
                        continue;
                }

                // Slot içi seçim: genel skoru kullan
                var score = scoreById.GetValueOrDefault(p.Id, 0.0);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }

            if (best != null)
            {
                picks.Add(best);
                last = best;
                continue;
            }

            foreach (var p in list)
            {
                if (picks.Any(x => x.Id == p.Id))
                    continue;
                // mümkünse kategori çeşitliliğini koru
                if (picks.Any() && picks.Any(x => x.Category == p.Category) &&
                    list.Any(x => !picks.Any(y => y.Id == x.Id) && !picks.Any(y => y.Category == x.Category)))
                    continue;
                if (last != null)
                {
                    var leg = HaversineKm(last.Latitude, last.Longitude, p.Latitude, p.Longitude);
                    if (leg > MaxLegKm * 1.35)
                        continue;
                }

                var score = scoreById.GetValueOrDefault(p.Id, 0.0);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }

            if (best != null)
            {
                picks.Add(best);
                last = best;
            }
        }

        while (picks.Count < StopsPerRoute && picks.Count < list.Count)
        {
            var next = list.FirstOrDefault(p =>
                picks.All(x => x.Id != p.Id) &&
                (!picks.Any(x => x.Category == p.Category) || // çeşitlilik
                 !list.Any(x => picks.All(y => y.Id != x.Id) && !picks.Any(y => y.Category == x.Category))));
            if (next == null)
                break;
            picks.Add(next);
        }

        return picks.Take(StopsPerRoute).ToList();
    }

    private static int EstimateDurationMinutes(int stopCount)
    {
        if (stopCount <= 0)
            return 0;
        return 25 + stopCount * 40;
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return R * 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
    }

    private static double ToRad(double deg) => deg * Math.PI / 180.0;

    private async Task<Dictionary<string, int>> GetFavoriteCountsAsync(
        List<string> placeIds,
        CancellationToken cancellationToken)
    {
        if (placeIds.Count == 0)
            return new Dictionary<string, int>(StringComparer.Ordinal);

        // PostgreSQL: IN listesi çok büyümesin diye aday havuz zaten sınırlı (Nearby max 20, ama güvenli)
        var rows = await _db.FavoritePlaces
            .AsNoTracking()
            .Where(f => placeIds.Contains(f.PlaceId))
            .GroupBy(f => f.PlaceId)
            .Select(g => new { PlaceId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows
            .Where(r => !string.IsNullOrWhiteSpace(r.PlaceId))
            .ToDictionary(r => r.PlaceId, r => r.Count, StringComparer.Ordinal);
    }
}
