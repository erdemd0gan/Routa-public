using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Routa.DTOs;
using Routa.Models;
using Routa.Services;

namespace Routa.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RoutesController : ControllerBase
{
    private readonly IRouteService _routeService;

    public RoutesController(IRouteService routeService)
    {
        _routeService = routeService;
    }
    
    /// Yeni rota oluşturur. Kullanıcının mevcut Active rotası varsa Expired yapılır.
    /// Yanıtta durakların koordinatları ve etiketleri dahil tam <see cref="RouteDetailDto"/> döner.
    [HttpPost]
    [ProducesResponseType(typeof(RouteDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RouteDetailDto>> Create([FromBody] CreateRouteDto request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        try
        {
            var route = await _routeService.CreateRouteAsync(userId, request);
            return StatusCode(StatusCodes.Status201Created, route);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }
    /// Kullanıcının aktif rotasını getirir.
    [HttpGet("active")]
    [ProducesResponseType(typeof(RouteDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RouteDetailDto>> GetActive()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var route = await _routeService.GetActiveRouteAsync(userId);
        if (route == null)
            return NotFound();

        return Ok(route);
    }
    /// Rotanın durumunu günceller (Completed, Cancelled vb.).
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ChangeStatus(Guid id, [FromQuery] RouteStatus status)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var updated = await _routeService.ChangeRouteStatusAsync(id, userId, status);
        if (!updated)
            return NotFound();

        return Ok();
    }

    /// Kullanıcının tüm geçmiş rotalarını getirir.
    [HttpGet("history")]
    [ProducesResponseType(typeof(List<RouteDetailDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<RouteDetailDto>>> GetHistory()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        try
        {
            var history = await _routeService.GetRouteHistoryAsync(userId);
            return Ok(history);
        }
        catch (Exception ex)
        {
            return StatusCode(500, ex.Message);
        }
    }
}
