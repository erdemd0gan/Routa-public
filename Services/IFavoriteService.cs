using Routa.DTOs;

namespace Routa.Services;

/// Kullanıcı favori mekan işlemleri.
public interface IFavoriteService
{
    /// Mekanı favorilere ekler veya favorilerden çıkarır (Toggle)
    /// <returns>İşlem başarılıysa true, Place bulunamazsa false.</returns>
    Task<bool> ToggleFavoriteAsync(string userId, string placeId, CancellationToken cancellationToken = default);
    
    /// Kullanıcının favori mekanlarını (etiketleriyle) getirir.
    Task<List<PlaceDto>> GetUserFavoritesAsync(string userId, CancellationToken cancellationToken = default);
}
