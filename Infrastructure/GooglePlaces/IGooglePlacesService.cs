using Routa.DTOs;
using Routa.Models;

namespace Routa.Infrastructure.GooglePlaces;

public interface IGooglePlacesService
{
    Task<IReadOnlyList<PlaceDto>> GetNearbyPlacesAsync(
        double latitude,
        double longitude,
        double radiusInMeters,
        RoutaCategory? category = null,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);
    
    /// Metin veya kategori ile mekan arar. Spesifik isim için Text Search,
    /// genel kategori veya type filtresi için Nearby Search kullanır
    Task<IReadOnlyList<PlaceDto>> SearchPlacesAsync(
        string query,
        string? type,
        double? lat,
        double? lng,
        int radius = 1000,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Places Autocomplete (New) ile en fazla 5 yer tahmini; Redis önbellek (oturum anahtarı hariç).
    /// </summary>
    Task<IReadOnlyList<PlaceAutocompleteDto>> AutocompletePlacesAsync(
        string query,
        double? latitude,
        double? longitude,
        string? sessionToken = null,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Places API (New) tek mekan detayı — öncelikle fotoğraf URL'si için (DB backfill).
    /// </summary>
    Task<PlaceDto?> GetPlaceByIdAsync(string placeId, string? sessionToken = null, CancellationToken cancellationToken = default);
}

