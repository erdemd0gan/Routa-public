using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Routa.Data;
using Routa.DTOs;
using Routa.Infrastructure.GooglePlaces;
using Routa.Infrastructure.OpenAi;
using Routa.Models;

namespace Routa.Services;

public class PlaceService : IPlaceService
{
    private readonly IGooglePlacesService _googlePlacesService;
    private readonly IOpenAiPlaceTaggerService _openAiTaggerService;
    private readonly ApplicationDbContext _db;
    private readonly IServiceScopeFactory _scopeFactory;

    private const int ExploreTargetCandidateCount = 60;
    private const int ExploreMaxRadiusMeters = 8000;

    public PlaceService(
        IGooglePlacesService googlePlacesService,
        IOpenAiPlaceTaggerService openAiTaggerService,
        ApplicationDbContext db,
        IServiceScopeFactory scopeFactory)
    {
        _googlePlacesService = googlePlacesService;
        _openAiTaggerService = openAiTaggerService;
        _db = db;
        _scopeFactory = scopeFactory;
    }

    /// <summary>NonLeisure + DB exclusion; Google gezi tipi netse DB'deki hatalı exclusion'ı yok say.</summary>
    private static bool KeepForLeisureDiscovery(PlaceDto p)
    {
        if (NonLeisurePlaceFilter.ShouldExclude(p))
            return false;
        if (!p.ExcludedFromLeisureRouting)
            return true;
        return NonLeisurePlaceFilter.HasLeisureGoogleTypeSignal(p);
    }

    public async Task<IReadOnlyList<PlaceDto>> NearbyPlacesAsync(
        double latitude,
        double longitude,
        double radiusInMeters,
        RoutaCategory? category = null,
        bool deferOpenAiForNewPlaces = false,
        CancellationToken cancellationToken = default)
    {
        if (radiusInMeters <= 0)
            return Array.Empty<PlaceDto>();

        var places = (await _googlePlacesService.GetNearbyPlacesAsync(
            latitude,
            longitude,
            radiusInMeters,
            category,
            cancellationToken: cancellationToken)).Where(p => !NonLeisurePlaceFilter.ShouldExclude(p)).ToList();

        if (places.Count == 0)
            return Array.Empty<PlaceDto>();

        var placeIds = places.Select(p => p.Id).ToList();
        var existingIds = await _db.Places
            .Where(p => placeIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

        var newPlaces = places.Where(p => !existingIds.Contains(p.Id)).ToList();
        if (newPlaces.Count > 0)
        {
            if (deferOpenAiForNewPlaces)
            {
                await UpsertPlacePlaceholdersAsync(newPlaces, cancellationToken);
                QueueDeferredOpenAiTagging(newPlaces);
            }
            else
            {
                await _openAiTaggerService.TagAndSavePlacesAsync(newPlaces, cancellationToken);
            }
        }

        var enriched = await EnrichWithDbTagsAsync(places.ToList(), cancellationToken);
        return enriched.Where(KeepForLeisureDiscovery).ToList();
    }

    public async Task<IReadOnlyList<PlaceDto>> ExplorePlacesAsync(
        string? query,
        string? category,
        double? lat,
        double? lng,
        int radius,
        string? tagFilter,
        bool deferOpenAiForNewPlaces = false,
        CancellationToken cancellationToken = default)
    {
        // Kategori seçiliyken Google Nearby tek çağrıda 20 sonuçla sınırlı kalıyor.
        // Daha zengin liste için radius'u kademeli artırıp sonuçları birleştir.
        var places = await ExploreMultiFetchAsync(query, category, lat, lng, radius, cancellationToken);
        places = places.Where(p => !NonLeisurePlaceFilter.ShouldExclude(p)).ToList();

        if (places.Count == 0)
            return Array.Empty<PlaceDto>();

        var placeIds = places.Select(p => p.Id).ToList();
        var existingIds = await _db.Places
            .Where(p => placeIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

        var newPlaces = places.Where(p => !existingIds.Contains(p.Id)).ToList();
        if (newPlaces.Count > 0)
        {
            if (deferOpenAiForNewPlaces)
            {
                await UpsertPlacePlaceholdersAsync(newPlaces, cancellationToken);
                QueueDeferredOpenAiTagging(newPlaces);
            }
            else
            {
                await _openAiTaggerService.TagAndSavePlacesAsync(newPlaces, cancellationToken);
            }
        }

        var placesWithTags = await EnrichWithDbTagsAsync(places.ToList(), cancellationToken);
        var visible = placesWithTags.Where(KeepForLeisureDiscovery).ToList();

        if (!string.IsNullOrWhiteSpace(tagFilter))
        {
            var tokens = tagFilter
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => s.Length > 0)
                .ToList();
            if (tokens.Count > 0)
            {
                visible = visible
                    .Where(p => p.Tags != null &&
                        p.Tags.Any(t => tokens.Any(tok =>
                            string.Equals(t, tok, StringComparison.OrdinalIgnoreCase))))
                    .ToList();
            }
        }

        return visible;
    }

    private async Task<List<PlaceDto>> ExploreMultiFetchAsync(
        string? query,
        string? category,
        double? lat,
        double? lng,
        int radius,
        CancellationToken cancellationToken)
    {
        var result = new List<PlaceDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Eğer kategori enum ise, doğrudan Nearby(category) çağrısı ile daha temiz sonuç alırız.
        var hasCoords = lat.HasValue && lng.HasValue;
        var userCap = Math.Clamp(radius <= 0 ? 1000 : radius, 200, ExploreMaxRadiusMeters);
        var baseRadius = userCap;
        // API yarıçapı kullanıcı isteğini aşmasın; aksi halde 1 km seçilince 8 km'ye kadar çekilip
        // sıralamada uzak mekanlar listeleniyordu.
        var radii = new List<int>();
        foreach (var step in new[] { baseRadius, baseRadius * 2, baseRadius * 4, ExploreMaxRadiusMeters })
        {
            var r = Math.Min(ExploreMaxRadiusMeters, step);
            r = Math.Min(r, userCap);
            if (r >= 200 && !radii.Contains(r))
                radii.Add(r);
        }

        radii.Sort();

        RoutaCategory? cat = null;
        if (!string.IsNullOrWhiteSpace(category) &&
            Enum.TryParse<RoutaCategory>(category.Trim(), ignoreCase: true, out var parsed))
            cat = parsed;

        foreach (var r in radii)
        {
            IReadOnlyList<PlaceDto> batch;

            if (hasCoords && cat.HasValue && string.IsNullOrWhiteSpace(query))
            {
                // Kategori filtresi: direkt nearby + includedTypes
                batch = await _googlePlacesService.GetNearbyPlacesAsync(
                    lat!.Value, lng!.Value, r, cat.Value, cancellationToken: cancellationToken);
            }
            else
            {
                // Metin/kategori yok: "mekan" Text Search seyrek ve filtrelere takılıyor; tek searchNearby
                // (geniş leisure includedTypes, max 20) daha dolu ve tek SKU.
                if (hasCoords && string.IsNullOrWhiteSpace(query) && !cat.HasValue)
                {
                    batch = await _googlePlacesService.GetNearbyPlacesAsync(
                        lat!.Value, lng!.Value, r, category: null, cancellationToken: cancellationToken);
                }
                else
                {
                    var searchQuery = string.IsNullOrWhiteSpace(query) ? "mekan" : query.Trim();
                    batch = await _googlePlacesService.SearchPlacesAsync(
                        searchQuery, category, lat, lng, r, cancellationToken);
                }
            }

            foreach (var p in batch)
            {
                if (string.IsNullOrWhiteSpace(p.Id)) continue;
                if (seen.Add(p.Id))
                    result.Add(p);
            }

            if (result.Count >= ExploreTargetCandidateCount)
                break;
        }

        return result;
    }

    public async Task<IReadOnlyList<PlaceAutocompleteDto>> AutocompletePlacesAsync(
        string query,
        double? latitude,
        double? longitude,
        string? sessionToken = null,
        CancellationToken cancellationToken = default)
    {
        const int maxTotal = 5;
        var term = query.Trim();
        var literal = string.Concat(term.Where(c => !char.IsControl(c) && c is not '%' and not '_'));
        if (literal.Length > 64)
            literal = literal[..64];

        var merged = await MatchPlacesFromDbAsync(literal, maxTotal, cancellationToken);
        if (merged.Count >= maxTotal)
            return merged;

        var google = await _googlePlacesService.AutocompletePlacesAsync(
            query,
            latitude,
            longitude,
            sessionToken,
            forceRefresh: false,
            cancellationToken);

        var seen = new HashSet<string>(merged.Select(m => m.PlaceId), StringComparer.Ordinal);
        foreach (var g in google)
        {
            if (string.IsNullOrWhiteSpace(g.PlaceId) || !seen.Add(g.PlaceId))
                continue;
            merged.Add(g);
            if (merged.Count >= maxTotal)
                break;
        }

        return merged;
    }

    public Task<PlaceDto?> GetPlaceByIdAsync(string placeId, string? sessionToken = null, CancellationToken cancellationToken = default)
        => _googlePlacesService.GetPlaceByIdAsync(placeId, sessionToken, cancellationToken);

    private async Task<List<PlaceAutocompleteDto>> MatchPlacesFromDbAsync(
        string literal,
        int take,
        CancellationToken cancellationToken)
    {
        if (literal.Length < 2)
            return new List<PlaceAutocompleteDto>();

        var pattern = $"%{literal}%";
        return await _db.Places.AsNoTracking()
            .Where(p => EF.Functions.ILike(p.Name, pattern))
            .OrderBy(p => p.Name.Length)
            .Take(take)
            .Select(p => new PlaceAutocompleteDto
            {
                PlaceId = p.Id,
                Name = p.Name,
                Address = string.IsNullOrWhiteSpace(p.Address) ? null : p.Address,
                Latitude = p.Latitude,
                Longitude = p.Longitude
            })
            .ToListAsync(cancellationToken);
    }

    private async Task<List<PlaceDto>> EnrichWithDbTagsAsync(List<PlaceDto> places, CancellationToken cancellationToken)
    {
        var placeIds = places.Select(p => p.Id).ToList();
        var dbPlaces = await _db.Places
            .Include(p => p.Tags)
            .Where(p => placeIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var hasPhotoBackfill = false;

        foreach (var dto in places)
        {
            if (!dbPlaces.TryGetValue(dto.Id, out var dbPlace))
            {
                dto.ExcludedFromLeisureRouting = false;
                continue;
            }

            dto.ExcludedFromLeisureRouting = dbPlace.ExcludedFromLeisureRouting;

            if (dbPlace.Tags?.Count > 0)
            {
                dto.Tags = dbPlace.Tags.Select(t => t.Name).ToList();
            }

            if (string.IsNullOrWhiteSpace(dbPlace.PhotoUrl) && !string.IsNullOrWhiteSpace(dto.PhotoUrl))
            {
                dbPlace.PhotoUrl = dto.PhotoUrl;
                hasPhotoBackfill = true;
            }
        }

        if (hasPhotoBackfill)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        return places;
    }

    /// <summary>
    /// OpenAI beklemeden mekan satırı oluşturur; rotaya ekleme ve FK için DB'de kayıt gerekir.
    /// GPT <see cref="IOpenAiPlaceTaggerService.TagAndSavePlacesAsync"/> sonra çalışabilir.
    /// </summary>
    private async Task UpsertPlacePlaceholdersAsync(IReadOnlyList<PlaceDto> newPlaces, CancellationToken cancellationToken)
    {
        foreach (var dto in newPlaces)
        {
            if (string.IsNullOrWhiteSpace(dto.Id))
                continue;

            var place = await _db.Places.FirstOrDefaultAsync(p => p.Id == dto.Id, cancellationToken);
            if (place == null)
            {
                _db.Places.Add(new Place
                {
                    Id = dto.Id,
                    Name = dto.Name,
                    Latitude = dto.Latitude,
                    Longitude = dto.Longitude,
                    Address = dto.Address ?? string.Empty,
                    Rating = dto.Rating,
                    Category = dto.Category,
                    PriceLevel = dto.PriceLevel,
                    HasOutdoorSeating = dto.HasOutdoorSeating,
                    IsReservable = dto.IsReservable,
                    HasLiveMusic = dto.HasLiveMusic,
                    PhotoUrl = dto.PhotoUrl,
                    ExcludedFromLeisureRouting = false,
                    CreatedAt = DateTime.UtcNow
                });
            }
            else
            {
                place.Name = dto.Name;
                place.Latitude = dto.Latitude;
                place.Longitude = dto.Longitude;
                place.Address = dto.Address ?? place.Address;
                place.Rating = dto.Rating;
                place.Category = dto.Category;
                place.PriceLevel = dto.PriceLevel;
                place.HasOutdoorSeating = dto.HasOutdoorSeating;
                place.IsReservable = dto.IsReservable;
                place.HasLiveMusic = dto.HasLiveMusic;
                place.PhotoUrl = dto.PhotoUrl ?? place.PhotoUrl;
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private void QueueDeferredOpenAiTagging(IReadOnlyList<PlaceDto> newPlaces)
    {
        if (newPlaces.Count == 0)
            return;

        var snapshot = newPlaces.ToList();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(50).ConfigureAwait(false);
                await using var scope = _scopeFactory.CreateAsyncScope();
                var tagger = scope.ServiceProvider.GetRequiredService<IOpenAiPlaceTaggerService>();
                await tagger.TagAndSavePlacesAsync(snapshot, CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // Arka plan etiketleme; ana isteği etkilemez
            }
        });
    }
}
