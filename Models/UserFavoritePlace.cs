namespace Routa.Models;
/// Kullanıcının favori mekanı. Öneri Algoritmasını buradan alınan verilerle yap.
public class UserFavoritePlace
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string PlaceId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;
    public Place Place { get; set; } = null!;
}
