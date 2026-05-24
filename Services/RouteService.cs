using Microsoft.EntityFrameworkCore;
using Routa.Data;
using Routa.DTOs;
using Routa.Infrastructure.GooglePlaces;
using Routa.Models;

namespace Routa.Services;

public class RouteService : IRouteService
{
    private readonly ApplicationDbContext _db;
    private readonly IGooglePlacesService _googlePlaces;

    public RouteService(ApplicationDbContext db, IGooglePlacesService googlePlaces)
    {
        _db = db;
        _googlePlaces = googlePlaces;
    }

    public async Task<RouteDetailDto> CreateRouteAsync(string userId, CreateRouteDto request, CancellationToken cancellationToken = default)
    {
        // Kullanıcının mevcut Active rotasını Expired yap
        var activeRoutes = await _db.UserRoutes
            .Where(r => r.UserId == userId && r.Status == RouteStatus.Active)
            .ToListAsync(cancellationToken);

        foreach (var route in activeRoutes)
        {
            route.Status = RouteStatus.Expired;
        }

        // PlaceIds'in hepsinin veritabanında mevcut olduğunu doğrula
        if (request.PlaceIds is null || request.PlaceIds.Count == 0)
        {
            throw new ArgumentException("En az bir mekan seçilmelidir.", nameof(request));
        }

        var existingPlaceIds = await _db.Places
            .Where(p => request.PlaceIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

        var missing = request.PlaceIds.Except(existingPlaceIds).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException($"Mekanlar bulunamadı: {string.Join(", ", missing)}", nameof(request));
        }

        var excludedIds = await _db.Places
            .Where(p => request.PlaceIds.Contains(p.Id) && p.ExcludedFromLeisureRouting)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        if (excludedIds.Count > 0)
        {
            throw new ArgumentException(
                $"Şu mekanlar gezi / eğlence rotası için uygun değil: {string.Join(", ", excludedIds)}",
                nameof(request));
        }

        var userRoute = new UserRoute
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAt = DateTime.UtcNow,
            Status = RouteStatus.Active
        };

        for (var i = 0; i < request.PlaceIds.Count; i++)
        {
            userRoute.RouteItems.Add(new RouteItem
            {
                Id = Guid.NewGuid(),
                UserRouteId = userRoute.Id,
                PlaceId = request.PlaceIds[i],
                Order = i + 1
            });
        }

        _db.UserRoutes.Add(userRoute);
        await _db.SaveChangesAsync(cancellationToken);

        return await MapToRouteDtoAsync(userRoute.Id, cancellationToken);
    }

    public async Task<RouteDetailDto?> GetActiveRouteAsync(string userId, CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow.AddHours(-24);

        var staleActives = await _db.UserRoutes
            .Where(r => r.UserId == userId && r.Status == RouteStatus.Active && r.CreatedAt < cutoff)
            .ToListAsync(cancellationToken);

        foreach (var r in staleActives)
            r.Status = RouteStatus.Expired;

        if (staleActives.Count > 0)
            await _db.SaveChangesAsync(cancellationToken);

        var route = await _db.UserRoutes
            .Include(r => r.RouteItems.OrderBy(ri => ri.Order))
            .ThenInclude(ri => ri.Place)
            .ThenInclude(p => p.Tags)
            .FirstOrDefaultAsync(r => r.UserId == userId && r.Status == RouteStatus.Active, cancellationToken);

        return route is null ? null : await MapToRouteDtoAsync(route.Id, cancellationToken);
    }

    public async Task<bool> ChangeRouteStatusAsync(Guid routeId, string userId, RouteStatus newStatus, CancellationToken cancellationToken = default)
    {
        var route = await _db.UserRoutes
            .FirstOrDefaultAsync(r => r.Id == routeId, cancellationToken);

        if (route is null || route.UserId != userId)
            return false;

        route.Status = newStatus;
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<List<RouteDetailDto>> GetRouteHistoryAsync(string userId, CancellationToken cancellationToken = default)
    {
        var routes = await _db.UserRoutes
            .Include(r => r.RouteItems)
                .ThenInclude(ri => ri.Place)
                .ThenInclude(p => p.Tags)
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        var result = new List<RouteDetailDto>();
        foreach (var r in routes)
        {
            var places = r.RouteItems
                .OrderBy(ri => ri.Order)
                .Select(ri => ri.Place != null ? MapPlaceToDto(ri.Place) : null)
                .Where(p => p != null)
                .Cast<PlaceDto>()
                .ToList();

            result.Add(new RouteDetailDto
            {
                Id = r.Id,
                Status = r.Status,
                CreatedAt = r.CreatedAt,
                Places = places
            });
        }

        return result;
    }

    private async Task<RouteDetailDto> MapToRouteDtoAsync(Guid routeId, CancellationToken cancellationToken)
    {
        var route = await _db.UserRoutes
            .Include(r => r.RouteItems.OrderBy(ri => ri.Order))
            .ThenInclude(ri => ri.Place)
            .ThenInclude(p => p.Tags)
            .FirstAsync(r => r.Id == routeId, cancellationToken);

        var orderedPlaces = route.RouteItems.OrderBy(ri => ri.Order).Select(ri => ri.Place).ToList();
        await EnrichMissingPlacePhotosAsync(orderedPlaces, cancellationToken);

        var places = route.RouteItems
            .OrderBy(ri => ri.Order)
            .Select(ri => MapPlaceToDto(ri.Place))
            .ToList();

        return new RouteDetailDto
        {
            Id = route.Id,
            Status = route.Status,
            CreatedAt = route.CreatedAt,
            Places = places
        };
    }

    /// <summary>
    /// DB'de PhotoUrl boşsa Google Place.Get ile doldurur ve kaydeder (aktif rota kartlarında foto görünsün).
    /// </summary>
    private async Task EnrichMissingPlacePhotosAsync(IReadOnlyList<Place> places, CancellationToken cancellationToken)
    {
        foreach (var place in places)
        {
            if (!string.IsNullOrWhiteSpace(place.PhotoUrl))
                continue;

            try
            {
                var fresh = await _googlePlaces.GetPlaceByIdAsync(place.Id, cancellationToken: cancellationToken);
                if (!string.IsNullOrWhiteSpace(fresh?.PhotoUrl))
                    place.PhotoUrl = fresh.PhotoUrl;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Tek mekan hatası rotanın tamamını düşürmesin
            }
        }

        if (_db.ChangeTracker.HasChanges())
            await _db.SaveChangesAsync(cancellationToken);
    }

    private static PlaceDto MapPlaceToDto(Place place)
    {
        return new PlaceDto
        {
            Id = place.Id,
            Name = place.Name,
            Latitude = place.Latitude,
            Longitude = place.Longitude,
            Rating = place.Rating,
            Address = place.Address,
            Category = place.Category,
            PriceLevel = place.PriceLevel,
            HasOutdoorSeating = place.HasOutdoorSeating,
            IsReservable = place.IsReservable,
            HasLiveMusic = place.HasLiveMusic,
            PhotoUrl = place.PhotoUrl,
            ExcludedFromLeisureRouting = place.ExcludedFromLeisureRouting,
            Tags = place.Tags?.Select(t => t.Name).ToList() ?? new List<string>()
        };
    }
}
