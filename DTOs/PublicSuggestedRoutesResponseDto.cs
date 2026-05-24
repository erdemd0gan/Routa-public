namespace Routa.DTOs;

/// <summary>
/// Genel önerilen rota listesi (varsayılan 3 rota, her biri 3 durak hedefi).
/// </summary>
public class PublicSuggestedRoutesResponseDto
{
    public List<PublicSuggestedRouteDto> Routes { get; set; } = new();
}
