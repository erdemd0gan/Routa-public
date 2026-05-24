using Routa.DTOs;

namespace Routa.Services;

public interface IAnalyticsService
{
    Task<AnalyticsDashboardDto> GetDashboardAsync(string userId, int days = 30, bool allUsers = false, CancellationToken cancellationToken = default);
}