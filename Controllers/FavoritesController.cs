using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Routa.DTOs;
using Routa.Services;

namespace Routa.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class FavoritesController : ControllerBase
{
    private readonly IFavoriteService _favoriteService;

    public FavoritesController(IFavoriteService favoriteService)
    {
        _favoriteService = favoriteService;
    }
    
    /// Mekanı favorilere ekler veya favorilerden çıkarır (Toggle).
    [HttpPost("{placeId}")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    public async Task<ActionResult<bool>> Toggle(string placeId, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var result = await _favoriteService.ToggleFavoriteAsync(userId, placeId, cancellationToken);
        return Ok(result);
    }
    
    /// Kullanıcının favori mekanlarını getirir.
    [HttpGet]
    [ProducesResponseType(typeof(List<PlaceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<PlaceDto>>> GetFavorites(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var favorites = await _favoriteService.GetUserFavoritesAsync(userId, cancellationToken);
        return Ok(favorites);
    }
}
