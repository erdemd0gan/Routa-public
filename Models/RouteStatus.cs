namespace Routa.Models;

/// Kullanıcı rotasının durumu.Gidildi mi iptal mi expired mı?
public enum RouteStatus
{
    Active,
    Completed,
    Cancelled,
    Expired
}
