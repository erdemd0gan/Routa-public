namespace Routa.Models;

/// Kullanıcının günlük planı, rotası
public class UserRoute
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public RouteStatus Status { get; set; } = RouteStatus.Active;
    
    /// Rotadaki mekanlar (sıralı)
    public ICollection<RouteItem> RouteItems { get; set; } = new List<RouteItem>();
}
