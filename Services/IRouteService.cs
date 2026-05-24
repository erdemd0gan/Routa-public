using Routa.DTOs;
using Routa.Models;

namespace Routa.Services;

/// <summary>
/// Kullanıcı rotalarını yöneten servis.
/// </summary>
public interface IRouteService
{
    /// <summary>
    /// Kullanıcı için yeni rota oluşturur. Önceki Active rotayı Expired yapar.
    /// </summary>
    Task<RouteDetailDto> CreateRouteAsync(string userId, CreateRouteDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Kullanıcının aktif rotasını getirir. Bulunamazsa null döner.
    /// </summary>
    Task<RouteDetailDto?> GetActiveRouteAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rotanın statüsünü günceller. Sadece rota sahibi işlem yapabilir.
    /// </summary>
    Task<bool> ChangeRouteStatusAsync(Guid routeId, string userId, RouteStatus newStatus, CancellationToken cancellationToken = default);

    /// <summary>
    /// Kullanıcının tüm geçmiş rotalarını getirir (Active, Completed, Cancelled, Expired).
    /// </summary>
    Task<List<RouteDetailDto>> GetRouteHistoryAsync(string userId, CancellationToken cancellationToken = default);
}
