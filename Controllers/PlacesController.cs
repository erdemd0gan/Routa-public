using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Routa.DTOs;
using Routa.Models;
using Routa.Services;

namespace Routa.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PlacesController : ControllerBase
{
    private readonly IPlaceService _placeService;

    public PlacesController(IPlaceService placeService)
    {
        _placeService = placeService;
    }

    /// Verilen konuma ve yarıçapa göre Google Places (New) üzerinden mekanları getirir.
    [HttpGet("nearby")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<PlaceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PlaceDto>>> GetNearby(
        [FromQuery] double latitude,
        [FromQuery] double longitude,
        [FromQuery] double radiusInMeters,
        [FromQuery] RoutaCategory? category)
    {
        if (radiusInMeters <= 0)
            return BadRequest("radiusInMeters 0'dan büyük olmalıdır.");

        var places = await _placeService.NearbyPlacesAsync(
            latitude,
            longitude,
            radiusInMeters,
            category,
            cancellationToken: HttpContext.RequestAborted);

        return Ok(places);
    }

    /// Keşfet: Arama çubuğu ve filtrelerle mekan listesi döner. Rota oluşturmaz.
    [HttpGet("explore")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<PlaceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PlaceDto>>> Explore(
        [FromQuery] string? query,
        [FromQuery] string? category,
        [FromQuery] double? lat,
        [FromQuery] double? lng,
        [FromQuery] string? tagFilter,
        [FromQuery] int radius = 1000)
    {
        if (radius <= 0) radius = 1000;

        var places = await _placeService.ExplorePlacesAsync(
            query,
            category,
            lat,
            lng,
            radius,
            tagFilter,
            cancellationToken: HttpContext.RequestAborted);

        return Ok(places);
    }

    /// Mekan otomatik tamamlama: önce DB, sonra Google Autocomplete (New); Redis önbellek.
    [HttpGet("autocomplete")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<PlaceAutocompleteDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PlaceAutocompleteDto>>> Autocomplete(
        [FromQuery] string query,
        [FromQuery] double? lat = null,
        [FromQuery] double? lng = null,
        [FromQuery] string? sessionToken = null)
    {
        if (string.IsNullOrWhiteSpace(query))
            return BadRequest("query parametresi gerekli.");

        var trimmed = query.Trim();
        if (trimmed.Length < 4)
            return Ok(Array.Empty<PlaceAutocompleteDto>());

        var results = await _placeService.AutocompletePlacesAsync(trimmed, lat, lng, sessionToken, HttpContext.RequestAborted);
        return Ok(results);
    }

    /// Tek mekan detayı (koordinat çözümü); autocomplete oturumu ile aynı sessionToken gönderilirse fatura oturumu kapanır.
    [HttpGet("details")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PlaceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceDto>> PlaceDetails(
        [FromQuery] string placeId,
        [FromQuery] string? sessionToken = null)
    {
        if (string.IsNullOrWhiteSpace(placeId))
            return BadRequest("placeId gerekli.");

        var dto = await _placeService.GetPlaceByIdAsync(placeId.Trim(), sessionToken, HttpContext.RequestAborted);
        return dto is null ? NotFound() : Ok(dto);
    }
}
