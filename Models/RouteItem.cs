namespace Routa.Models;

/// Rotadaki tek bir mekan (sıra ile).
public class RouteItem
{
    public Guid Id { get; set; }
    public Guid UserRouteId { get; set; }
    public string PlaceId { get; set; } = string.Empty;
    public int Order { get; set; }

    public UserRoute UserRoute { get; set; } = null!;
    public Place Place { get; set; } = null!;
}
