using Routa.DTOs;

namespace Routa.Services;

public interface IPlaceRecommendationService
{
    /// <summary>
    /// Nearby veya Explore ile üretilmiş aday listesini alır; tekrar harici arama yapmaz,
    /// yalnızca kişiselleştirme + mesafe skoruna göre sıralar.
    /// </summary>
    Task<List<RecommendedPlaceDto>> RankPlacesAsync(
        string userId,
        IReadOnlyList<PlaceDto> candidates,
        double anchorLat,
        double anchorLon,
        int radiusMeters,
        int topN = 20,
        CancellationToken cancellationToken = default);
}