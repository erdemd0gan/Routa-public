namespace Routa.DTOs;

public record CategoryStatDto(string Category, int FavoriteCount, int RouteCount);
 
public record DistrictStatDto(string District, int FavoriteCount, int RouteCount);
 
public record CategoryDistrictDto( string Category, string District, int Count);
 
public record DailyTrendDto(string Date, int Favorites, int Routes);
 
public record AnalyticsDashboardDto(
    IReadOnlyList<CategoryStatDto>     CategoryStats,
    IReadOnlyList<DistrictStatDto>     DistrictStats,
    IReadOnlyList<CategoryDistrictDto> CategoryDistrict,
    IReadOnlyList<DailyTrendDto>       DailyTrend
);