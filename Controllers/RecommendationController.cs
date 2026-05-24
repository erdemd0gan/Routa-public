using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Routa.DTOs;
using Routa.Services;
using System.Security.Claims;

namespace Routa.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RecommendationController : ControllerBase
{
    private const double DefaultAnchorLat = 41.0082;
    private const double DefaultAnchorLon = 28.9784;

    private readonly IPlaceService _placeService;
    private readonly IPlaceRecommendationService _recommendationService;

    public RecommendationController(
        IPlaceService placeService,
        IPlaceRecommendationService recommendationService)
    {
        _placeService = placeService;
        _recommendationService = recommendationService;
    }

    /// <summary>
    /// Zincir: etiket/kategori/metin varsa <c>ExplorePlacesAsync</c>; aksi halde yine Explore (varsayılan "mekan" keşfi) —
    /// tek Nearby yerine aynı yarıçapta daha yoğun aday havuzu.
    /// aday liste sonra <c>RankPlacesAsync</c> ile sıralanır (ikinci kez arama yapılmaz).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetRecommendations(
        [FromQuery] string? query,
        [FromQuery] string? category,
        [FromQuery] double? lat,
        [FromQuery] double? lng,
        [FromQuery] string? tagFilter,
        [FromQuery] int radius = 1000,
        [FromQuery] int topN = 20,
        CancellationToken cancellationToken = default)
    {
        if (radius <= 0) radius = 1000;
        if (topN <= 0) topN = 20;
        topN = Math.Clamp(topN, 1, 80);

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        // Etiket filtresi varken GPT sonucu gerekir; aksi halde yeni şehirlerde sıralı OpenAI
        // isteği HTTP zaman aşımına düşüp boş liste dönebiliyor — etiket yokken ertele.
        var deferOpenAi = string.IsNullOrWhiteSpace(tagFilter);

        IReadOnlyList<PlaceDto> candidates;
        if (ShouldUseExplore(query, category, tagFilter))
        {
            candidates = await _placeService.ExplorePlacesAsync(
                query,
                category,
                lat,
                lng,
                radius,
                tagFilter,
                deferOpenAiForNewPlaces: deferOpenAi,
                cancellationToken);
        }
        else
        {
            if (!lat.HasValue || !lng.HasValue)
                return BadRequest("Konum (lat, lng) zorunludur.");

            // Tek Nearby çağrısı Google’da ~20 sonuçla sınırlı; etiket/kategori yokken Explore
            // ("mekan" metin araması + aynı yarıçap içinde birleştirme) aynı 1 km içinde daha çok aday üretir.
            candidates = await _placeService.ExplorePlacesAsync(
                query: null,
                category: null,
                lat,
                lng,
                radius,
                tagFilter: null,
                deferOpenAiForNewPlaces: deferOpenAi,
                cancellationToken);
        }

        var anchorLat = lat ?? DefaultAnchorLat;
        var anchorLon = lng ?? DefaultAnchorLon;

        var results = await _recommendationService.RankPlacesAsync(
            userId,
            candidates,
            anchorLat,
            anchorLon,
            radius,
            topN,
            cancellationToken);

        return Ok(results);
    }

    /// <summary>
    /// Metin araması, kategori veya etiket filtresi varsa keşif (explore) yolu; aksi halde yakın (nearby) yolu.
    /// </summary>
    private static bool ShouldUseExplore(string? query, string? category, string? tagFilter)
    {
        if (!string.IsNullOrWhiteSpace(tagFilter))
            return true;
        if (!string.IsNullOrWhiteSpace(category))
            return true;
        if (!string.IsNullOrWhiteSpace(query))
            return true;
        return false;
    }
}
