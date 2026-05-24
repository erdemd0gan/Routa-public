using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Routa.DTOs;
using Routa.Services;

namespace Routa.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SuggestedRoutesController : ControllerBase
{
    private readonly ISuggestedRouteService _suggestedRouteService;

    public SuggestedRoutesController(ISuggestedRouteService suggestedRouteService)
    {
        _suggestedRouteService = suggestedRouteService;
    }

    /// <summary>
    /// Kişisel skor kullanmadan, konum çevresinde üç adet genel rota (her biri üç durak) önerir.
    /// </summary>
    [HttpGet("public")]
    [ProducesResponseType(typeof(PublicSuggestedRoutesResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PublicSuggestedRoutesResponseDto>> GetPublicSuggested(
        [FromQuery] double lat,
        [FromQuery] double lng,
        [FromQuery] int radius = 2000,
        CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lng))
            return BadRequest("lat ve lng geçerli sayılar olmalıdır.");

        if (radius is < 200 or > 8000)
            radius = Math.Clamp(radius, 200, 8000);

        var dto = await _suggestedRouteService.GetPublicSuggestedRoutesAsync(lat, lng, radius, cancellationToken);
        return Ok(dto);
    }
}
