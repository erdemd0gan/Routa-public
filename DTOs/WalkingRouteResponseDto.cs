namespace Routa.DTOs;

/// <summary>OSRM yürüme geometrisi — haritada polyline için sıralı noktalar.</summary>
public class WalkingRouteResponseDto
{
    /// <summary>Başarılı rota yoksa boş; en az 2 nokta polyline çizmek için yeterli.</summary>
    public List<WalkingRoutePointDto> Polyline { get; set; } = new();
}

public class WalkingRoutePointDto
{
    public double Lat { get; set; }
    public double Lng { get; set; }
}
