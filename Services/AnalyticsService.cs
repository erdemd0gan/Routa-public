using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using Routa.Data;
using Routa.DTOs;
using Routa.Models;

namespace Routa.Services;

public class AnalyticsService : IAnalyticsService
{
    private readonly ApplicationDbContext _db;

    public AnalyticsService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<AnalyticsDashboardDto> GetDashboardAsync(string userId, int days = 30, bool allUsers = false, CancellationToken cancellationToken = default)
    {
        var since = DateTime.UtcNow.AddDays(-Math.Abs(days));

        var favoritesQuery = _db.FavoritePlaces.AsQueryable();
        var routesQuery = _db.UserRoutes.AsQueryable();

        if (!allUsers)
        {
            favoritesQuery = favoritesQuery.Where(f => f.UserId == userId);
            routesQuery = routesQuery.Where(r => r.UserId == userId);
        }

        var favorites = await favoritesQuery
            .Where(f => f.CreatedAt >= since)
            .Include(f => f.Place)
            .ToListAsync(cancellationToken);

        var routes = await routesQuery
            .Where(r => r.CreatedAt >= since)
            .Include(r => r.RouteItems)
            .ThenInclude(ri => ri.Place)
            .ToListAsync(cancellationToken);

        var routeItems = routes.SelectMany(r => r.RouteItems).ToList();

        var categoryStats    = BuildCategoryStats(favorites, routeItems);
        var districtStats    = BuildDistrictStats(favorites, routeItems);
        var categoryDistrict = BuildCategoryDistrict(favorites);
        var dailyTrend       = BuildDailyTrend(favorites, routes, since, days);

        return new AnalyticsDashboardDto(
            categoryStats,
            districtStats,
            categoryDistrict,
            dailyTrend);
    }

    // ── Kategori istatistikleri ───────────────────────────────────────────────

    private static IReadOnlyList<CategoryStatDto> BuildCategoryStats(List<UserFavoritePlace> favorites, List<RouteItem> routeItems)
    {
        var favByCat = favorites
            .GroupBy(f => f.Place.Category)
            .ToDictionary(g => g.Key, g => g.Count());

        var routeByCat = routeItems
            .GroupBy(ri => ri.Place.Category)
            .ToDictionary(g => g.Key, g => g.Count());

        return Enum.GetValues<RoutaCategory>()
            .Select(cat => new CategoryStatDto(
                Category:      cat.ToString(),
                FavoriteCount: favByCat.GetValueOrDefault(cat, 0),
                RouteCount:    routeByCat.GetValueOrDefault(cat, 0)))
            .Where(c => c.FavoriteCount > 0 || c.RouteCount > 0)
            .OrderByDescending(c => c.FavoriteCount + c.RouteCount)
            .ToList();
    }

    // ── İlçe istatistikleri ───────────────────────────────────────────────────

    private static IReadOnlyList<DistrictStatDto> BuildDistrictStats( List<UserFavoritePlace> favorites, List<RouteItem> routeItems)
    {
        var favByDistrict = favorites
            .GroupBy(f => ExtractDistrict(f.Place.Address))
            .ToDictionary(g => g.Key, g => g.Count());

        var routeByDistrict = routeItems
            .GroupBy(ri => ExtractDistrict(ri.Place.Address))
            .ToDictionary(g => g.Key, g => g.Count());

        var allDistricts = favByDistrict.Keys.Union(routeByDistrict.Keys);

        return allDistricts
            .Select(d => new DistrictStatDto(
                District:      d,
                FavoriteCount: favByDistrict.GetValueOrDefault(d, 0),
                RouteCount:    routeByDistrict.GetValueOrDefault(d, 0)))
            .OrderByDescending(d => d.FavoriteCount + d.RouteCount)
            .Take(15)
            .ToList();
    }

    // ── Kategori × ilçe matrisi ───────────────────────────────────────────────

    private static IReadOnlyList<CategoryDistrictDto> BuildCategoryDistrict(List<UserFavoritePlace> favorites)
    {
        return favorites
            .GroupBy(f => new
            {
                Category = f.Place.Category.ToString(),
                District = ExtractDistrict(f.Place.Address)
            })
            .Select(g => new CategoryDistrictDto(
                g.Key.Category,
                g.Key.District,
                g.Count()))
            .OrderByDescending(x => x.Count)
            .Take(30)
            .ToList();
    }

    // ── Günlük trend ─────────────────────────────────────────────────────────

    private static IReadOnlyList<DailyTrendDto> BuildDailyTrend(List<UserFavoritePlace> favorites, List<UserRoute> routes, DateTime since, int days)
    {
        var favByDay = favorites
            .Where(f => f.CreatedAt >= since)
            .GroupBy(f => f.CreatedAt.Date)
            .ToDictionary(g => g.Key, g => g.Count());

        var routeByDay = routes
            .Where(r => r.CreatedAt >= since)
            .GroupBy(r => r.CreatedAt.Date)
            .ToDictionary(g => g.Key, g => g.Count());

        return Enumerable
            .Range(0, Math.Abs(days))
            .Select(i => DateTime.UtcNow.Date.AddDays(-i))
            .OrderBy(d => d)
            .Select(date => new DailyTrendDto(
                Date:      date.ToString("yyyy-MM-dd"),
                Favorites: favByDay.GetValueOrDefault(date, 0),
                Routes:    routeByDay.GetValueOrDefault(date, 0)))
            .ToList();
    }

    // ── Yardımcı ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Google Places adres formatından ilçeyi çıkarır.
    /// Format: "Mahalle, Sokak No, İlçe/İl, Türkiye"
    /// İlçe genellikle sondan 2. parçadadır.
    /// </summary>
    private static string ExtractDistrict(string address)
    {
        if (string.IsNullOrWhiteSpace(address)) return "Bilinmiyor";

        var parts = address
            .Split(',')
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .ToArray();

        string extractedValue = "Bilinmiyor";

        if (parts.Length >= 2)
        {
            var candidate = parts[^2];
            var slash = candidate.IndexOf('/');
            extractedValue = slash >= 0 ? candidate[..slash].Trim() : candidate;
        }
        else
        {
            extractedValue = parts.FirstOrDefault() ?? "Bilinmiyor";
        }
        
        string finalDistrict = Regex.Replace(extractedValue, @"^\d+\s*", "").Trim();

        return string.IsNullOrWhiteSpace(finalDistrict) ? "Bilinmiyor" : finalDistrict;
    }
}