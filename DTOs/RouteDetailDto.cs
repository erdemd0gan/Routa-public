using Routa.Models;

namespace Routa.DTOs;

/// <summary>
/// Oluşturulan veya getirilen rotanın tam detayı (duraklar, koordinatlar dahil).
/// </summary>
public class RouteDetailDto
{
    public Guid Id { get; set; }
    public RouteStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Mekanlar rota sırasına göre (Order).</summary>
    public List<PlaceDto> Places { get; set; } = new();
}
