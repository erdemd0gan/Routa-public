using Microsoft.EntityFrameworkCore;
using Routa.Data;
using Routa.Models;

namespace Routa.Infrastructure.BackgroundServices;
/// Periyodik olarak oluşturulmasından 24 saat geçmiş aktif rotaları Expired yapar
public class RouteCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RouteCleanupService> _logger;

    public RouteCleanupService(IServiceScopeFactory scopeFactory, ILogger<RouteCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Her 1 saatte bir tetikle (gece yarısı dahil)
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CleanupExpiredRoutesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Rota temizleme servisi sırasında hata oluştu.");
            }
        }
    }

    private async Task CleanupExpiredRoutesAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var cutoff = DateTime.UtcNow.AddHours(-24);

        var expiredRoutes = await db.UserRoutes
            .Where(r => r.Status == RouteStatus.Active && r.CreatedAt < cutoff)
            .ToListAsync(cancellationToken);

        foreach (var route in expiredRoutes)
        {
            route.Status = RouteStatus.Expired;
        }

        if (expiredRoutes.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("{Count} adet eski rota temizlendi.", expiredRoutes.Count);
        }
    }
}
