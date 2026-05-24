using Microsoft.EntityFrameworkCore;
using Routa.Data;
using Routa.DTOs;
using Routa.Models;

namespace Routa.Services;

public class PlaceRecommendationService: IPlaceRecommendationService
{
    private readonly ApplicationDbContext _db;

    private const double WeightDistance = 0.30;
    private const double WeightRating   = 0.25;
    private const double WeightCategory = 0.25;
    private const double WeightTag      = 0.20;
    private const double FavoriteBoost  = 0.10;

    public PlaceRecommendationService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<List<RecommendedPlaceDto>> RankPlacesAsync(
        string userId,
        IReadOnlyList<PlaceDto> candidates,
        double anchorLat,
        double anchorLon,
        int radiusMeters,
        int topN = 20,
        CancellationToken cancellationToken = default)
    {
        if (candidates.Count == 0)
            return new List<RecommendedPlaceDto>();

        double radiusKm = Math.Max(radiusMeters / 1000.0, 0.001);
        const double radiusSlackKm = 0.06;

        var userProfile = await BuildUserProfileAsync(userId, cancellationToken);

        return candidates
            .Select(place => new RecommendedPlaceDto
            {
                Place      = place,
                DistanceKm = HaversineKm(anchorLat, anchorLon, place.Latitude, place.Longitude),
                FinalScore = ComputeHybridScore(place, anchorLat, anchorLon, userProfile, radiusKm)
            })
            .Where(r => r.DistanceKm <= radiusKm + radiusSlackKm)
            .OrderByDescending(r => r.FinalScore)
            .Take(topN)
            .ToList();
    }
    
    private async Task<UserPreferenceProfile> BuildUserProfileAsync(string userId, CancellationToken cancellationToken)
    {
        var favorites = await _db.FavoritePlaces
            .Where(f => f.UserId == userId)
            .Include(f => f.Place)
            .ThenInclude(p => p.Tags)
            .ToListAsync(cancellationToken);
 
        var profile = new UserPreferenceProfile();
 
        if (!favorites.Any())
            return profile;
 
        foreach (var fav in favorites)
        {
            profile.FavoritePlaceIds.Add(fav.PlaceId);
            
            var cat = fav.Place.Category;
            profile.CategoryFrequency[cat] =
                profile.CategoryFrequency.GetValueOrDefault(cat, 0.0) + 1.0;
 
            foreach (var tag in fav.Place.Tags)
            {
                profile.TagFrequency[tag.Name] =
                    profile.TagFrequency.GetValueOrDefault(tag.Name, 0.0) + 1.0;
            }
 
            if (fav.Place.PriceLevel.HasValue)
                profile.PriceLevelSamples.Add(fav.Place.PriceLevel.Value);
        }
 
        NormalizeFrequency(profile.CategoryFrequency);
        NormalizeFrequency(profile.TagFrequency);
 
        if (profile.PriceLevelSamples.Any())
            profile.AveragePriceLevel = profile.PriceLevelSamples.Average();
 
        return profile;
    }
    
    private double ComputePersonalizationScore(PlaceDto place, UserPreferenceProfile profile)
    {
        if (!profile.CategoryFrequency.Any())
            return 0.0;
 
        double categoryScore = profile.CategoryFrequency
            .GetValueOrDefault(place.Category, 0.0);
 
        double tagScore = place.Tags.Count > 0
            ? place.Tags
                .Select(t => profile.TagFrequency.GetValueOrDefault(t, 0.0))
                .Average()
            : 0.0;
 
        double priceScore = 1.0;
        if (profile.AveragePriceLevel.HasValue && place.PriceLevel.HasValue)
        {
            double diff = Math.Abs(place.PriceLevel.Value - profile.AveragePriceLevel.Value);
            priceScore = Math.Max(0.0, 1.0 - diff / 4.0);
        }
 
        const double wPrice = 0.10;
        return (categoryScore * WeightCategory
                + tagScore      * WeightTag
                + priceScore    * wPrice)
               / (WeightCategory + WeightTag + wPrice);
    }
    
    private double ComputeHybridScore(PlaceDto place, double userLat, double userLon, UserPreferenceProfile profile, double radiusKm)
    {
        double distKm = HaversineKm(userLat, userLon, place.Latitude, place.Longitude);
        double distanceScore = Math.Max(0.0, 1.0 - distKm / radiusKm);
 
        double ratingScore = (place.Rating ?? 3.5) / 5.0;
 
        double personalizationScore = ComputePersonalizationScore(place, profile);
 
        bool isColdStart = !profile.CategoryFrequency.Any();
 
        double wDist     = isColdStart ? 0.55 : WeightDistance;
        double wRating   = isColdStart ? 0.45 : WeightRating;
        double wPersonal = isColdStart ? 0.00 : (WeightCategory + WeightTag);
 
        double baseScore = wDist     * distanceScore
                          + wRating   * ratingScore
                          + wPersonal * personalizationScore;
        
        bool isFavorite = profile.FavoritePlaceIds.Contains(place.Id);
        return isFavorite ? baseScore + FavoriteBoost : baseScore;
    }
    
    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0;
        double dLat = ToRad(lat2 - lat1);
        double dLon = ToRad(lon2 - lon1);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                   + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2))
                                           * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return R * 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
    }
 
    private static double ToRad(double deg) => deg * Math.PI / 180.0;

    private static void NormalizeFrequency<TKey>(Dictionary<TKey, double> freq)
        where TKey : notnull
    {
        if (!freq.Any()) return;
        double max = freq.Values.Max();
        if (max == 0) return;
        foreach (var key in freq.Keys.ToList())
            freq[key] /= max;
    }
    
}

public class UserPreferenceProfile
{
    public Dictionary<RoutaCategory, double> CategoryFrequency { get; } = new();
    public Dictionary<string, double>        TagFrequency       { get; } = new();
    public List<double>                      PriceLevelSamples  { get; } = new();
    public double?                           AveragePriceLevel  { get; set; }
    public HashSet<string>                   FavoritePlaceIds   { get; } = new();
}