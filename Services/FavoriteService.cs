using Microsoft.EntityFrameworkCore;
using Routa.Data;
using Routa.DTOs;
using Routa.Models;

namespace Routa.Services;

public class FavoriteService : IFavoriteService
{
    private readonly ApplicationDbContext _db;

    public FavoriteService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<bool> ToggleFavoriteAsync(string userId, string placeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(placeId))
            return false;

        var existing = await _db.FavoritePlaces
            .FirstOrDefaultAsync(f => f.UserId == userId && f.PlaceId == placeId, cancellationToken);

        if (existing != null)
        {
            _db.FavoritePlaces.Remove(existing);
            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }

        // Favoriye ekle - Place veritabanında mevcut ve gezi önerileri için uygun olmalı
        var place = await _db.Places.FirstOrDefaultAsync(p => p.Id == placeId, cancellationToken);
        if (place is null || place.ExcludedFromLeisureRouting)
            return false;

        _db.FavoritePlaces.Add(new UserFavoritePlace
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            PlaceId = placeId,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<List<PlaceDto>> GetUserFavoritesAsync(string userId, CancellationToken cancellationToken = default)
    {
        var favorites = await _db.FavoritePlaces
            .Where(f => f.UserId == userId)
            .Include(f => f.Place)
            .ThenInclude(p => p!.Tags)
            .OrderByDescending(f => f.CreatedAt)
            .ToListAsync(cancellationToken);

        return favorites
            .Where(f => f.Place != null && !f.Place.ExcludedFromLeisureRouting)
            .Select(f => MapPlaceToDto(f.Place!))
            .ToList();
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
