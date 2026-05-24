using Routa.DTOs;

namespace Routa.Services;

/// <summary>
/// Konuma göre genel (kişiselleştirilmemiş) kısa rota önerisi.
/// </summary>
public interface ISuggestedRouteService
{
    Task<PublicSuggestedRoutesResponseDto> GetPublicSuggestedRoutesAsync(
        double latitude,
        double longitude,
        int radiusMeters,
        CancellationToken cancellationToken = default);
}
