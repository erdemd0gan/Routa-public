namespace Routa.DTOs;

public class RecommendedPlaceDto
{
    public PlaceDto Place      { get; set; } = null!;
    public double   FinalScore { get; set; }
    public double   DistanceKm { get; set; }
}