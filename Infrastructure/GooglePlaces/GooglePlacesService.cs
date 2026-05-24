using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Routa.DTOs;
using Routa.Models;

namespace Routa.Infrastructure.GooglePlaces;

public class GoogleMapsOptions
{
    public string ApiKey { get; set; } = string.Empty;
}

public class GooglePlacesService : IGooglePlacesService
{
    private const string BaseUrl = "https://places.googleapis.com/v1/";
    // Google Places API (New) tek istekte en fazla 20 sonuç döndürebiliyor.
    // maxResultCount değerini burada sabit tuttuk; ileride istenirse konfigürasyondan
    // veya metot parametresinden okunacak şekilde genişletilebilir.
    private const int MaxResultCount = 20;
    private const int PlacePhotoMaxWidthPx = 400;
    private const int PlacePhotoMaxHeightPx = 400;
    /// <summary>Mutlak Redis süresi; yakın ızgarada tekrarlayan Google çağrılarını keser.</summary>
    private static readonly TimeSpan PlacesCacheHardTtl = TimeSpan.FromHours(72);
    /// <summary>Bu süreden sonra önbellek kullanıcıya hemen döner, Google yenilemesi arka planda kuyruklanır.</summary>
    private static readonly TimeSpan PlacesCacheStaleAfter = TimeSpan.FromHours(48);
    private const int AutocompleteMaxResults = 5;
    private const int AutocompleteLocationRadiusM = 1000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly IDistributedCache _cache;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<GooglePlacesService> _logger;
    private readonly string _apiKey;

    public GooglePlacesService(
        HttpClient httpClient,
        IDistributedCache cache,
        IServiceScopeFactory scopeFactory,
        IOptions<GoogleMapsOptions> googleMapsOptions,
        ILogger<GooglePlacesService> logger)
    {
        _httpClient = httpClient;
        _cache = cache;
        _scopeFactory = scopeFactory;
        _logger = logger;

        _apiKey = googleMapsOptions.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            throw new InvalidOperationException("Google Maps API key is not configured. Please set GoogleMaps:ApiKey in configuration.");
        }

        if (_httpClient.BaseAddress == null)
        {
            _httpClient.BaseAddress = new Uri(BaseUrl);
        }
    }

    public async Task<IReadOnlyList<PlaceDto>> GetNearbyPlacesAsync(
        double latitude,
        double longitude,
        double radiusInMeters,
        RoutaCategory? category = null,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = BuildCacheKey(latitude, longitude, radiusInMeters, category);

        if (!forceRefresh)
        {
            try
            {
                var cached = await _cache.GetStringAsync(cacheKey, cancellationToken);
                if (TryDeserializePlacesCache(cached, out var cachedList, out var cachedAt))
                {
                    _logger.LogInformation("Google Places verisi cache'den okundu. Key: {CacheKey}", cacheKey);
                    if (DateTimeOffset.UtcNow - cachedAt >= PlacesCacheStaleAfter)
                        QueueNearbyRefresh(latitude, longitude, radiusInMeters, category);
                    return cachedList;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis cache'den okuma sırasında hata oluştu. Key: {CacheKey}", cacheKey);
            }
        }

        try
        {
            var places = await FetchNearbyPlacesFromGoogleAsync(latitude, longitude, radiusInMeters, category, cancellationToken);

            try
            {
                var envelope = new CachedPlacesEnvelope
                {
                    CachedAt = DateTimeOffset.UtcNow,
                    Items = places.ToList()
                };
                var serialized = JsonSerializer.Serialize(envelope, JsonOptions);
                var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = PlacesCacheHardTtl };
                await _cache.SetStringAsync(cacheKey, serialized, options, cancellationToken);
                _logger.LogInformation("Google Places verisi cache'e yazıldı. Key: {CacheKey}", cacheKey);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis cache'e yazma sırasında hata oluştu. Key: {CacheKey}", cacheKey);
            }

            return places;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Google Places API isteği sırasında beklenmeyen bir hata oluştu.");
            return Array.Empty<PlaceDto>();
        }
    }

    private async Task<List<PlaceDto>> FetchNearbyPlacesFromGoogleAsync(
        double latitude,
        double longitude,
        double radiusInMeters,
        RoutaCategory? category,
        CancellationToken cancellationToken)
    {
        var requestBody = BuildRequestBody(latitude, longitude, radiusInMeters, category);

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:searchNearby")
        {
            Content = new StringContent(JsonSerializer.Serialize(requestBody, JsonOptions), Encoding.UTF8, "application/json")
        };

        request.Headers.Add("X-Goog-Api-Key", _apiKey);
        request.Headers.Add("X-Goog-FieldMask",
            "places.id,places.displayName,places.location,places.rating,places.formattedAddress," +
            "places.primaryType,places.types,places.priceLevel,places.outdoorSeating,places.reservable,places.liveMusic," +
            "places.photos");

        using var response = await _httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Google Places API isteği başarısız. StatusCode: {StatusCode}, Body: {Body}",
                (int)response.StatusCode, errorBody);
            return new List<PlaceDto>();
        }

        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var apiResponse = await JsonSerializer.DeserializeAsync<SearchNearbyResponse>(responseStream, JsonOptions, cancellationToken);

        return apiResponse?.Places?
                   .Select(p =>
                   {
                       RoutaCategory cat;
                       if (TryGetCategoryForGoogleType(p.PrimaryType, out var fromPrimary))
                           cat = fromPrimary;
                       else if (p.Types is { Count: > 0 })
                       {
                           cat = RoutaCategory.Activity;
                           foreach (var t in p.Types)
                           {
                               if (TryGetCategoryForGoogleType(t, out var fromTypes))
                               {
                                   cat = fromTypes;
                                   break;
                               }
                           }
                       }
                       else
                           cat = RoutaCategory.Activity;

                       return new PlaceDto
                       {
                           Id = p.Id ?? string.Empty,
                           Name = p.DisplayName?.Text ?? string.Empty,
                           Latitude = p.Location?.Latitude ?? 0,
                           Longitude = p.Location?.Longitude ?? 0,
                           Rating = p.Rating,
                           Address = p.FormattedAddress,
                           Category = cat,
                           PriceLevel = MapGooglePriceLevelToInt(p.PriceLevel),
                           HasOutdoorSeating = p.OutdoorSeating,
                           IsReservable = p.Reservable,
                           HasLiveMusic = p.LiveMusic,
                           PhotoUrl = BuildPlacePhotoMediaUrl(GetFirstPhotoName(p.Photos)),
                           GooglePrimaryType = p.PrimaryType,
                           GoogleTypes = BuildGoogleTypesList(p)
                       };
                   })
                   .Where(p => !string.IsNullOrWhiteSpace(p.Id))
                   .ToList()
               ?? new List<PlaceDto>();
    }

    private void QueueNearbyRefresh(
        double latitude,
        double longitude,
        double radiusInMeters,
        RoutaCategory? category)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(50).ConfigureAwait(false);
                await using var scope = _scopeFactory.CreateAsyncScope();
                var svc = scope.ServiceProvider.GetRequiredService<IGooglePlacesService>();
                await svc.GetNearbyPlacesAsync(latitude, longitude, radiusInMeters, category, forceRefresh: true, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Stale-while-revalidate: Nearby yenileme başarısız.");
            }
        });
    }

    private static bool TryDeserializePlacesCache(string? cached, out List<PlaceDto> places, out DateTimeOffset cachedAt)
    {
        places = new List<PlaceDto>();
        cachedAt = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(cached))
            return false;

        var trimmed = cached.TrimStart();
        if (trimmed.StartsWith('{'))
        {
            var envelope = JsonSerializer.Deserialize<CachedPlacesEnvelope>(cached, JsonOptions);
            if (envelope?.Items is { Count: > 0 })
            {
                places = envelope.Items;
                cachedAt = envelope.CachedAt == default ? DateTimeOffset.UtcNow : envelope.CachedAt;
                return true;
            }
        }

        if (trimmed.StartsWith('['))
        {
            var legacy = JsonSerializer.Deserialize<List<PlaceDto>>(cached, JsonOptions);
            if (legacy is { Count: > 0 })
            {
                places = legacy;
                cachedAt = DateTimeOffset.UtcNow;
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<PlaceDto>> SearchPlacesAsync(
        string query,
        string? type,
        double? lat,
        double? lng,
        int radius = 1000,
        CancellationToken cancellationToken = default)
    {
        var useNearby = !string.IsNullOrWhiteSpace(type) || IsCategoryQuery(query);
        var latitude = lat ?? 41.0082;
        var longitude = lng ?? 28.9784;

        if (useNearby)
        {
            var category = ParseCategoryFromTypeOrQuery(type, query);
            return await GetNearbyPlacesAsync(latitude, longitude, radius, category, cancellationToken: cancellationToken);
        }

        return await SearchTextAsync(query, latitude, longitude, radius, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PlaceAutocompleteDto>> AutocompletePlacesAsync(
        string query,
        double? latitude,
        double? longitude,
        string? sessionToken = null,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return Array.Empty<PlaceAutocompleteDto>();

        var lat = latitude ?? 41.0082;
        var lng = longitude ?? 28.9784;
        var cacheKey = BuildAutocompleteCacheKey(query, lat, lng, AutocompleteLocationRadiusM);

        if (!forceRefresh)
        {
            try
            {
                var cached = await _cache.GetStringAsync(cacheKey, cancellationToken);
                if (TryDeserializeAutocompleteCache(cached, out var cachedAc, out var acCachedAt))
                {
                    if (DateTimeOffset.UtcNow - acCachedAt >= PlacesCacheStaleAfter)
                        QueueAutocompleteRefresh(query, lat, lng);
                    return cachedAc;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Autocomplete Redis okunamadı. Key: {Key}", cacheKey);
            }
        }

        var list = await FetchAutocompleteFromGoogleAsync(query.Trim(), lat, lng, sessionToken, cancellationToken);

        try
        {
            var envelope = new CachedAutocompleteEnvelope { CachedAt = DateTimeOffset.UtcNow, Items = list.ToList() };
            var serialized = JsonSerializer.Serialize(envelope, JsonOptions);
            await _cache.SetStringAsync(
                cacheKey,
                serialized,
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = PlacesCacheHardTtl },
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Autocomplete Redis yazılamadı. Key: {Key}", cacheKey);
        }

        return list;
    }

    private async Task<List<PlaceAutocompleteDto>> FetchAutocompleteFromGoogleAsync(
        string input,
        double lat,
        double lng,
        string? sessionToken,
        CancellationToken cancellationToken)
    {
        var requestBody = new Dictionary<string, object?>
        {
            ["input"] = input,
            ["languageCode"] = "tr",
            ["includedRegionCodes"] = new[] { "tr" },
            ["locationBias"] = new
            {
                circle = new
                {
                    center = new { latitude = lat, longitude = lng },
                    radius = (double)AutocompleteLocationRadiusM
                }
            }
        };
        if (!string.IsNullOrWhiteSpace(sessionToken))
            requestBody["sessionToken"] = sessionToken.Trim();

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:autocomplete")
        {
            Content = new StringContent(JsonSerializer.Serialize(requestBody, JsonOptions), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Goog-Api-Key", _apiKey);
        request.Headers.Add(
            "X-Goog-FieldMask",
            "suggestions.placePrediction.placeId,suggestions.placePrediction.place," +
            "suggestions.placePrediction.text,suggestions.placePrediction.structuredFormat");

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Google Autocomplete API hatası. Status: {Status}, Body: {Body}", response.StatusCode, err);
            return new List<PlaceAutocompleteDto>();
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var apiResponse = await JsonSerializer.DeserializeAsync<AutocompleteApiResponse>(stream, JsonOptions, cancellationToken);
        var suggestions = apiResponse?.Suggestions ?? new List<AutocompleteSuggestionDto>();

        var list = new List<PlaceAutocompleteDto>(AutocompleteMaxResults);
        foreach (var s in suggestions)
        {
            var pred = s.PlacePrediction;
            if (pred is null)
                continue;

            var pid = pred.PlaceId;
            if (string.IsNullOrWhiteSpace(pid) && !string.IsNullOrWhiteSpace(pred.Place))
            {
                var r = pred.Place.Trim();
                if (r.StartsWith("places/", StringComparison.OrdinalIgnoreCase))
                    pid = r["places/".Length..].TrimStart('/');
            }

            if (string.IsNullOrWhiteSpace(pid))
                continue;

            var name = pred.StructuredFormat?.MainText?.Text
                       ?? pred.Text?.Text
                       ?? string.Empty;
            var address = pred.StructuredFormat?.SecondaryText?.Text;

            list.Add(new PlaceAutocompleteDto
            {
                PlaceId = pid,
                Name = name,
                Address = address,
                Latitude = 0,
                Longitude = 0
            });
            if (list.Count >= AutocompleteMaxResults)
                break;
        }

        return list;
    }

    private void QueueAutocompleteRefresh(string query, double lat, double lng)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(50).ConfigureAwait(false);
                await using var scope = _scopeFactory.CreateAsyncScope();
                var svc = scope.ServiceProvider.GetRequiredService<IGooglePlacesService>();
                await svc.AutocompletePlacesAsync(query, lat, lng, sessionToken: null, forceRefresh: true, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Stale-while-revalidate: Autocomplete yenileme başarısız.");
            }
        });
    }

    private static string BuildAutocompleteCacheKey(string query, double lat, double lng, int radiusMeters)
    {
        var q = NormalizeAutocompleteQuery(query);
        var latG = lat.ToString("F3", CultureInfo.InvariantCulture);
        var lngG = lng.ToString("F3", CultureInfo.InvariantCulture);
        return $"place_ac_v2_{q}_{latG}_{lngG}_{radiusMeters}";
    }

    private static string NormalizeAutocompleteQuery(string query)
    {
        var q = query.Trim().ToLowerInvariant();
        while (q.Contains("  ", StringComparison.Ordinal))
            q = q.Replace("  ", " ", StringComparison.Ordinal);
        return q;
    }

    private static bool TryDeserializeAutocompleteCache(string? cached, out List<PlaceAutocompleteDto> items, out DateTimeOffset cachedAt)
    {
        items = new List<PlaceAutocompleteDto>();
        cachedAt = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(cached))
            return false;

        var trimmed = cached.TrimStart();
        if (trimmed.StartsWith('{'))
        {
            var envelope = JsonSerializer.Deserialize<CachedAutocompleteEnvelope>(cached, JsonOptions);
            if (envelope?.Items is { Count: > 0 })
            {
                items = envelope.Items;
                cachedAt = envelope.CachedAt == default ? DateTimeOffset.UtcNow : envelope.CachedAt;
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public async Task<PlaceDto?> GetPlaceByIdAsync(string placeId, string? sessionToken = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(placeId))
            return null;

        var idPart = placeId.Trim();
        if (idPart.StartsWith("places/", StringComparison.OrdinalIgnoreCase))
            idPart = idPart["places/".Length..].TrimStart('/');

        if (string.IsNullOrWhiteSpace(idPart))
            return null;

        var cacheKey = $"place_details_photo_{idPart}";
        try
        {
            var cached = await _cache.GetStringAsync(cacheKey, cancellationToken);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var dto = JsonSerializer.Deserialize<PlaceDto>(cached, JsonOptions);
                if (dto != null && !string.IsNullOrWhiteSpace(dto.Id))
                    return dto;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Place detay cache okunamadı. Key: {Key}", cacheKey);
        }

        try
        {
            var path = $"places/{Uri.EscapeDataString(idPart)}";
            if (!string.IsNullOrWhiteSpace(sessionToken))
                path += $"?sessionToken={Uri.EscapeDataString(sessionToken.Trim())}";
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.TryAddWithoutValidation("X-Goog-Api-Key", _apiKey);
            request.Headers.TryAddWithoutValidation("X-Goog-FieldMask",
                "id,displayName,location,rating,formattedAddress,primaryType,types,priceLevel," +
                "outdoorSeating,reservable,liveMusic,photos");

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("Google Place.Get hatası. PlaceId: {PlaceId}, Status: {Status}, Body: {Body}",
                    idPart, response.StatusCode, err);
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var p = await JsonSerializer.DeserializeAsync<PlaceResult>(stream, JsonOptions, cancellationToken);
            if (p is null || string.IsNullOrWhiteSpace(p.Id))
                return null;

            RoutaCategory category;
            if (TryGetCategoryForGoogleType(p.PrimaryType, out var fromPrimary))
                category = fromPrimary;
            else if (p.Types is { Count: > 0 })
            {
                category = RoutaCategory.Activity;
                foreach (var t in p.Types)
                {
                    if (TryGetCategoryForGoogleType(t, out var fromTypes))
                    {
                        category = fromTypes;
                        break;
                    }
                }
            }
            else
                category = RoutaCategory.Activity;

            var result = new PlaceDto
            {
                Id = placeId.Trim(),
                Name = p.DisplayName?.Text ?? string.Empty,
                Latitude = p.Location?.Latitude ?? 0,
                Longitude = p.Location?.Longitude ?? 0,
                Rating = p.Rating,
                Address = p.FormattedAddress,
                Category = category,
                PriceLevel = MapGooglePriceLevelToInt(p.PriceLevel),
                HasOutdoorSeating = p.OutdoorSeating,
                IsReservable = p.Reservable,
                HasLiveMusic = p.LiveMusic,
                PhotoUrl = BuildPlacePhotoMediaUrl(GetFirstPhotoName(p.Photos)),
                GooglePrimaryType = p.PrimaryType,
                GoogleTypes = BuildGoogleTypesList(p)
            };

            try
            {
                var serialized = JsonSerializer.Serialize(result, JsonOptions);
                await _cache.SetStringAsync(
                    cacheKey,
                    serialized,
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = PlacesCacheHardTtl },
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Place detay cache yazılamadı. Key: {Key}", cacheKey);
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Google Place.Get istisnası. PlaceId: {PlaceId}", idPart);
            return null;
        }
    }

    private static bool IsCategoryQuery(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return false;
        var q = query.Trim().ToLowerInvariant();
        var categories = new[] { "restaurant", "restoran", "cafe", "kafe", "kahve", "bar", "pub", "gece kulübü", "nightclub",
            "aktivite", "activity", "kültür", "culture", "müze", "museum", "alışveriş", "shopping", "kütüphane", "library",
            "park", "market" };
        return categories.Contains(q) || Enum.GetNames<RoutaCategory>().Any(c => c.Equals(q, StringComparison.OrdinalIgnoreCase));
    }

    private static RoutaCategory? ParseCategoryFromTypeOrQuery(string? type, string query)
    {
        if (!string.IsNullOrWhiteSpace(type) && Enum.TryParse<RoutaCategory>(type, true, out var cat))
            return cat;
        var q = query.Trim().ToLowerInvariant();
        return q switch
        {
            "restaurant" or "restoran" => RoutaCategory.Restaurant,
            "cafe" or "kafe" or "kahve" => RoutaCategory.Cafe,
            "bar" or "pub" => RoutaCategory.PubBar,
            "gece kulübü" or "nightclub" => RoutaCategory.NightClub,
            "aktivite" or "activity" => RoutaCategory.Activity,
            "kültür" or "culture" or "müze" or "museum" => RoutaCategory.Culture,
            "alışveriş" or "shopping" or "market" => RoutaCategory.Shopping,
            "kütüphane" or "library" => RoutaCategory.Library,
            "park" => RoutaCategory.Park,
            _ => null
        };
    }

    private async Task<IReadOnlyList<PlaceDto>> SearchTextAsync(string query, double lat, double lng, int radius, CancellationToken cancellationToken)
    {
        var cacheKey = BuildTextSearchCacheKey(query, lat, lng, radius);

        try
        {
            var cached = await _cache.GetStringAsync(cacheKey, cancellationToken);
            if (TryDeserializePlacesCache(cached, out var cachedList, out var cachedAt))
            {
                if (DateTimeOffset.UtcNow - cachedAt >= PlacesCacheStaleAfter)
                    QueueTextSearchRefresh(query, lat, lng, radius);
                return cachedList;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Text Search Redis okunamadı. Key: {Key}", cacheKey);
        }

        var results = await FetchSearchTextFromGoogleAsync(query, lat, lng, radius, cancellationToken);
        var list = results.ToList();

        try
        {
            var envelope = new CachedPlacesEnvelope { CachedAt = DateTimeOffset.UtcNow, Items = list };
            await _cache.SetStringAsync(
                cacheKey,
                JsonSerializer.Serialize(envelope, JsonOptions),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = PlacesCacheHardTtl },
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Text Search Redis yazılamadı. Key: {Key}", cacheKey);
        }

        return list;
    }

    private void QueueTextSearchRefresh(string query, double lat, double lng, int radius)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(50).ConfigureAwait(false);
                await using var scope = _scopeFactory.CreateAsyncScope();
                if (scope.ServiceProvider.GetRequiredService<IGooglePlacesService>() is not GooglePlacesService gps)
                    return;
                await gps.ReplaceTextSearchCacheAsync(query, lat, lng, radius, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Stale-while-revalidate: Text Search yenileme başarısız.");
            }
        });
    }

    private async Task ReplaceTextSearchCacheAsync(string query, double lat, double lng, int radius, CancellationToken cancellationToken)
    {
        var fresh = await FetchSearchTextFromGoogleAsync(query, lat, lng, radius, cancellationToken);
        var cacheKey = BuildTextSearchCacheKey(query, lat, lng, radius);
        var envelope = new CachedPlacesEnvelope { CachedAt = DateTimeOffset.UtcNow, Items = fresh.ToList() };
        await _cache.SetStringAsync(
            cacheKey,
            JsonSerializer.Serialize(envelope, JsonOptions),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = PlacesCacheHardTtl },
            cancellationToken);
    }

    private static string BuildTextSearchCacheKey(string query, double lat, double lng, int radius)
    {
        var q = NormalizeAutocompleteQuery(query);
        var latG = lat.ToString("F3", CultureInfo.InvariantCulture);
        var lngG = lng.ToString("F3", CultureInfo.InvariantCulture);
        return $"textsearch_{q}_{latG}_{lngG}_{radius}";
    }

    private async Task<List<PlaceDto>> FetchSearchTextFromGoogleAsync(
        string query,
        double lat,
        double lng,
        int radius,
        CancellationToken cancellationToken)
    {
        var requestBody = new Dictionary<string, object?>
        {
            ["textQuery"] = query.Trim(),
            ["pageSize"] = MaxResultCount,
            ["locationBias"] = new
            {
                circle = new
                {
                    center = new { latitude = lat, longitude = lng },
                    radius
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:searchText")
        {
            Content = new StringContent(JsonSerializer.Serialize(requestBody, JsonOptions), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Goog-Api-Key", _apiKey);
        request.Headers.Add("X-Goog-FieldMask",
            "places.id,places.displayName,places.location,places.rating,places.formattedAddress," +
            "places.primaryType,places.types,places.priceLevel,places.outdoorSeating,places.reservable,places.liveMusic," +
            "places.photos");

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Google Text Search API hatası. Status: {Status}, Body: {Body}", response.StatusCode, err);
            return new List<PlaceDto>();
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var apiResponse = await JsonSerializer.DeserializeAsync<SearchNearbyResponse>(stream, JsonOptions, cancellationToken);
        return MapPlaceResultsToDtos(apiResponse?.Places ?? new List<PlaceResult>());
    }

    /// <summary>Places API (New) — <c>photos[].name</c> ile Place Photos medya URL'si (eski photo_reference akışı değil).</summary>
    private string? BuildPlacePhotoMediaUrl(string? photoResourceName)
    {
        if (string.IsNullOrWhiteSpace(photoResourceName))
            return null;

        return $"https://places.googleapis.com/v1/{photoResourceName.Trim().Trim('/')}/media" +
               $"?maxWidthPx={PlacePhotoMaxWidthPx}&maxHeightPx={PlacePhotoMaxHeightPx}&key={Uri.EscapeDataString(_apiKey)}";
    }

    private static string? GetFirstPhotoName(List<PlacePhoto>? photos)
    {
        if (photos == null || photos.Count == 0)
            return null;
        return photos[0].Name;
    }

    private List<PlaceDto> MapPlaceResultsToDtos(List<PlaceResult> places)
    {
        return places.Select(p =>
        {
            RoutaCategory category;
            if (TryGetCategoryForGoogleType(p.PrimaryType, out var fromPrimary))
                category = fromPrimary;
            else if (p.Types is { Count: > 0 })
            {
                category = RoutaCategory.Activity;
                foreach (var t in p.Types)
                {
                    if (TryGetCategoryForGoogleType(t, out var fromTypes)) { category = fromTypes; break; }
                }
            }
            else category = RoutaCategory.Activity;

            return new PlaceDto
            {
                Id = p.Id ?? string.Empty,
                Name = p.DisplayName?.Text ?? string.Empty,
                Latitude = p.Location?.Latitude ?? 0,
                Longitude = p.Location?.Longitude ?? 0,
                Rating = p.Rating,
                Address = p.FormattedAddress,
                Category = category,
                PriceLevel = MapGooglePriceLevelToInt(p.PriceLevel),
                HasOutdoorSeating = p.OutdoorSeating,
                IsReservable = p.Reservable,
                HasLiveMusic = p.LiveMusic,
                PhotoUrl = BuildPlacePhotoMediaUrl(GetFirstPhotoName(p.Photos)),
                GooglePrimaryType = p.PrimaryType,
                GoogleTypes = BuildGoogleTypesList(p)
            };
        }).Where(p => !string.IsNullOrWhiteSpace(p.Id)).ToList();
    }

    private static List<string> BuildGoogleTypesList(PlaceResult p)
    {
        var list = new List<string>();
        if (!string.IsNullOrWhiteSpace(p.PrimaryType))
            list.Add(p.PrimaryType.Trim());
        if (p.Types is { Count: > 0 })
        {
            foreach (var t in p.Types)
            {
                if (string.IsNullOrWhiteSpace(t)) continue;
                var x = t.Trim();
                if (list.Any(y => string.Equals(y, x, StringComparison.OrdinalIgnoreCase)))
                    continue;
                list.Add(x);
                if (list.Count >= 16)
                    break;
            }
        }

        return list;
    }

    private static string BuildCacheKey(double latitude, double longitude, double radiusInMeters, RoutaCategory? category)
    {
        // F3 formatı ile yaklaşık 110 metrelik grid hücrelerine yuvarlama yapıyoruz.
        var lat = latitude.ToString("F3", CultureInfo.InvariantCulture);
        var lng = longitude.ToString("F3", CultureInfo.InvariantCulture);
        var radius = radiusInMeters.ToString("F0", CultureInfo.InvariantCulture);
        // null kategori: eski "all" önbelleği kategorisiz+geniş-tipte seyrek sonuç tutuyordu; leisure_union ile yenilenir.
        var cat = category?.ToString()?.ToLowerInvariant() ?? "leisure_union";

        return $"places_{lat}_{lng}_{radius}_{cat}";
    }

    /// <summary>
    /// Google Places API type değerini RoutaCategory enum'una eşler.
    /// </summary>
    private static RoutaCategory MapGoogleTypeToRoutaCategory(string googleType)
    {
        return TryGetCategoryForGoogleType(googleType, out var category)
            ? category
            : RoutaCategory.Activity;
    }

    /// <summary>
    /// Google type string'ini sözlük anahtar formatına normalize eder.
    /// </summary>
    private static string NormalizeGoogleTypeKey(string googleType)
    {
        return googleType.Trim().ToLowerInvariant().Replace(" ", "_");
    }

    /// <summary>
    /// Verilen Google place type için sözlükten kategori bulmaya çalışır.
    /// </summary>
    private static bool TryGetCategoryForGoogleType(string? googleType, out RoutaCategory category)
    {
        if (string.IsNullOrWhiteSpace(googleType))
        {
            category = RoutaCategory.Activity;
            return false;
        }

        var key = NormalizeGoogleTypeKey(googleType);
        return _googleTypeToRoutaCategory.TryGetValue(key, out category);
    }
    
    /// RoutaCategory değerini Google Places API Table A arama tiplerine dönüştürür.
    private static List<string> GetGoogleTypesForCategory(RoutaCategory category)
    {
        return category switch
        {
            RoutaCategory.Restaurant => ["restaurant", "steak_house", "seafood_restaurant", "fast_food_restaurant"],
            RoutaCategory.Cafe => ["cafe", "coffee_shop"],
            RoutaCategory.PubBar => ["bar", "pub"],
            RoutaCategory.NightClub => ["night_club"],
            RoutaCategory.Activity => ["amusement_center", "amusement_park", "bowling_alley", "casino", "movie_theater", "sports_complex", "athletic_field", "fitness_center"],
            RoutaCategory.Culture => ["museum", "historical_landmark", "art_gallery", "tourist_attraction", "performing_arts_theater"],
            RoutaCategory.Shopping => ["shopping_mall", "clothing_store", "book_store", "market"],
            RoutaCategory.Library => ["library"],
            RoutaCategory.Park => ["park", "national_park", "hiking_area", "dog_park"],
            _ => ["establishment"]
        };
    }

    /// <summary>
    /// Kategorisiz Nearby: Google "tüm tipler" döndürünce çoğu kayıt <see cref="NonLeisurePlaceFilter"/> ile eleniyordu.
    /// Ek ücret yok — tek istekte OR ile geniş gezi/restoran seti; maxResultCount=20 ile doldurmaya yaklaşır.
    /// </summary>
    private static readonly Lazy<List<string>> LazyDefaultNearbyLeisureIncludedTypes = new(() =>
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (RoutaCategory cat in Enum.GetValues<RoutaCategory>())
        {
            foreach (var t in GetGoogleTypesForCategory(cat))
                set.Add(t);
        }

        set.Add("bakery");
        set.Add("meal_takeaway");
        set.Add("spa");
        set.Add("zoo");
        set.Add("aquarium");
        set.Add("dog_park");
        return set.ToList();
    });

    private static readonly Dictionary<string, RoutaCategory> _googleTypeToRoutaCategory = new(StringComparer.OrdinalIgnoreCase)
    {
        // Restaurant
        ["restaurant"] = RoutaCategory.Restaurant,
        ["meal_restaurant"] = RoutaCategory.Restaurant,
        ["meal_takeaway"] = RoutaCategory.Restaurant,
        ["meal_delivery"] = RoutaCategory.Restaurant,
        ["food"] = RoutaCategory.Restaurant,

        // Cafe
        ["cafe"] = RoutaCategory.Cafe,
        ["coffee_shop"] = RoutaCategory.Cafe,

        // PubBar
        ["bar"] = RoutaCategory.PubBar,
        ["pub"] = RoutaCategory.PubBar,
        ["liquor_store"] = RoutaCategory.PubBar,

        // NightClub
        ["night_club"] = RoutaCategory.NightClub,
        ["nightclub"] = RoutaCategory.NightClub,
        ["disco"] = RoutaCategory.NightClub,

        // Activity
        ["amusement_park"] = RoutaCategory.Activity,
        ["bowling_alley"] = RoutaCategory.Activity,
        ["stadium"] = RoutaCategory.Activity,
        ["gym"] = RoutaCategory.Activity,
        ["gymnasium"] = RoutaCategory.Activity,
        ["fitness_center"] = RoutaCategory.Activity,
        ["sports_complex"] = RoutaCategory.Activity,
        ["movie_theater"] = RoutaCategory.Activity,
        ["movie_rental"] = RoutaCategory.Activity,
        ["casino"] = RoutaCategory.Activity,
        ["spa"] = RoutaCategory.Activity,
        ["entertainment"] = RoutaCategory.Activity,
        ["recreation_area"] = RoutaCategory.Activity,
        ["zoo"] = RoutaCategory.Activity,
        ["aquarium"] = RoutaCategory.Activity,
        ["water_park"] = RoutaCategory.Activity,
        ["golf_course"] = RoutaCategory.Activity,
        ["ice_rink"] = RoutaCategory.Activity,
        ["bowling_center"] = RoutaCategory.Activity,
        ["ski_resort"] = RoutaCategory.Activity,

        // Culture
        ["museum"] = RoutaCategory.Culture,
        ["historical_landmark"] = RoutaCategory.Culture,
        ["art_gallery"] = RoutaCategory.Culture,
        ["cultural_center"] = RoutaCategory.Culture,
        ["performing_arts_theater"] = RoutaCategory.Culture,
        ["theater"] = RoutaCategory.Culture,
        ["opera_house"] = RoutaCategory.Culture,
        ["convention_center"] = RoutaCategory.Culture,
        ["monument"] = RoutaCategory.Culture,
        ["place_of_worship"] = RoutaCategory.Culture,
        ["church"] = RoutaCategory.Culture,
        ["mosque"] = RoutaCategory.Culture,
        ["synagogue"] = RoutaCategory.Culture,
        ["temple"] = RoutaCategory.Culture,
        ["fountain"] = RoutaCategory.Culture,
        ["town_square"] = RoutaCategory.Culture,
        ["plaza"] = RoutaCategory.Culture,
        ["city_hall"] = RoutaCategory.Culture,
        ["tourist_attraction"] = RoutaCategory.Culture,

        // Shopping
        ["shopping_mall"] = RoutaCategory.Shopping,
        ["clothing_store"] = RoutaCategory.Shopping,
        ["department_store"] = RoutaCategory.Shopping,
        ["store"] = RoutaCategory.Shopping,
        ["supermarket"] = RoutaCategory.Shopping,
        ["grocery_store"] = RoutaCategory.Shopping,
        ["convenience_store"] = RoutaCategory.Shopping,
        ["book_store"] = RoutaCategory.Shopping,
        ["electronics_store"] = RoutaCategory.Shopping,
        ["furniture_store"] = RoutaCategory.Shopping,
        ["home_goods_store"] = RoutaCategory.Shopping,
        ["jewelry_store"] = RoutaCategory.Shopping,
        ["shoe_store"] = RoutaCategory.Shopping,
        ["florist"] = RoutaCategory.Shopping,
        ["hardware_store"] = RoutaCategory.Shopping,
        ["pharmacy"] = RoutaCategory.Shopping,
        ["drugstore"] = RoutaCategory.Shopping,
        ["shopping_center"] = RoutaCategory.Shopping,
        ["market"] = RoutaCategory.Shopping,

        // Library
        ["library"] = RoutaCategory.Library,

        // Park
        ["park"] = RoutaCategory.Park,
        ["national_park"] = RoutaCategory.Park,
        ["city_park"] = RoutaCategory.Park,
        ["nature_preserve"] = RoutaCategory.Park,
        ["forest"] = RoutaCategory.Park,
        ["garden"] = RoutaCategory.Park,
        ["botanical_garden"] = RoutaCategory.Park,
        ["playground"] = RoutaCategory.Park,
    };

    /// <summary>
    /// Google priceLevel string değerini 0-4 arası int'e çevirir.
    /// </summary>
    private static int? MapGooglePriceLevelToInt(string? priceLevel)
    {
        if (string.IsNullOrWhiteSpace(priceLevel))
            return null;

        return priceLevel.ToUpperInvariant() switch
        {
            "PRICE_LEVEL_FREE" or "FREE" => 0,
            "PRICE_LEVEL_INEXPENSIVE" or "INEXPENSIVE" => 1,
            "PRICE_LEVEL_MODERATE" or "MODERATE" => 2,
            "PRICE_LEVEL_EXPENSIVE" or "EXPENSIVE" => 3,
            "PRICE_LEVEL_VERY_EXPENSIVE" or "VERY_EXPENSIVE" => 4,
            _ => null
        };
    }

    private static object BuildRequestBody(double latitude, double longitude, double radiusInMeters, RoutaCategory? category)
    {
        var body = new Dictionary<string, object?>
        {
            ["locationRestriction"] = new
            {
                circle = new
                {
                    center = new
                    {
                        latitude,
                        longitude
                    },
                    radius = radiusInMeters
                }
            },
            ["maxResultCount"] = MaxResultCount,
            ["rankPreference"] = "POPULARITY"
        };

        if (category.HasValue)
            body["includedTypes"] = GetGoogleTypesForCategory(category.Value);
        else
            body["includedTypes"] = LazyDefaultNearbyLeisureIncludedTypes.Value;

        return body;
    }

    #region Internal API Response Models

    private sealed class CachedPlacesEnvelope
    {
        public DateTimeOffset CachedAt { get; set; }
        public List<PlaceDto> Items { get; set; } = new();
    }

    private sealed class CachedAutocompleteEnvelope
    {
        public DateTimeOffset CachedAt { get; set; }
        public List<PlaceAutocompleteDto> Items { get; set; } = new();
    }

    private sealed class AutocompleteApiResponse
    {
        public List<AutocompleteSuggestionDto>? Suggestions { get; set; }
    }

    private sealed class AutocompleteSuggestionDto
    {
        public AutocompletePlacePredictionDto? PlacePrediction { get; set; }
    }

    private sealed class AutocompletePlacePredictionDto
    {
        public string? Place { get; set; }
        public string? PlaceId { get; set; }
        public AutocompleteTextDto? Text { get; set; }
        public AutocompleteStructuredFormatDto? StructuredFormat { get; set; }
    }

    private sealed class AutocompleteTextDto
    {
        public string? Text { get; set; }
    }

    private sealed class AutocompleteStructuredFormatDto
    {
        public AutocompleteTextDto? MainText { get; set; }
        public AutocompleteTextDto? SecondaryText { get; set; }
    }

    private sealed class SearchNearbyResponse
    {
        public List<PlaceResult>? Places { get; set; }
        // NOTE: API yanıtında nextPageToken alanı da bulunabilir.
        // İleride sayfalama (pagination) desteği eklemek için bu property
        // eklenip controller/DTO seviyesine taşınabilir.
        // public string? NextPageToken { get; set; }
    }

    private sealed class PlaceResult
    {
        public string? Id { get; set; }
        public DisplayName? DisplayName { get; set; }
        public PlaceLocation? Location { get; set; }
        public double? Rating { get; set; }
        public string? FormattedAddress { get; set; }
        public string? PrimaryType { get; set; }
        public List<string>? Types { get; set; }
        public string? PriceLevel { get; set; }
        public bool? OutdoorSeating { get; set; }
        public bool? Reservable { get; set; }
        public bool? LiveMusic { get; set; }
        public List<PlacePhoto>? Photos { get; set; }
    }

    private sealed class PlacePhoto
    {
        public string? Name { get; set; }
    }

    private sealed class DisplayName
    {
        public string? Text { get; set; }
    }

    private sealed class PlaceLocation
    {
        public double Latitude { get; set; }
        public double Longitude { get; set; }
    }

    #endregion
}

