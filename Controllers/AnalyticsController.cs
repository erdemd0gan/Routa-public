using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Routa.Services;
using System.Security.Claims;
 
namespace Routa.Controllers;
 
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AnalyticsController : ControllerBase
{
    private readonly IAnalyticsService _analyticsService;
    private readonly IReportService _reportService;
 
    public AnalyticsController(IAnalyticsService analyticsService, IReportService reportService)
    {
        _analyticsService = analyticsService;
        _reportService = reportService;
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard([FromQuery] int days = 30, [FromQuery] bool allUsers = false, CancellationToken cancellationToken = default)
    {
        if (days <= 0 || days > 365) days = 30;
 
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
 
        var result = await _analyticsService.GetDashboardAsync(userId, days, allUsers, cancellationToken);
 
        return Ok(result);
    }
    
    [HttpGet("dashboard/export")]
    public async Task<IActionResult> ExportDashboardPdf([FromQuery] int days = 30, [FromQuery] bool allUsers = false, CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        var dashboardData = await _analyticsService.GetDashboardAsync(userId, days, allUsers, cancellationToken);

        var pdfBytes = _reportService.GenerateDashboardPdf(dashboardData, allUsers);

        string fileName = allUsers 
            ? $"Genel_Analiz_Raporu_{DateTime.UtcNow:yyyyMMdd}.pdf" 
            : $"Kisisel_Analiz_Raporu_{DateTime.UtcNow:yyyyMMdd}.pdf";

        return File(pdfBytes, "application/pdf", fileName);
    }
}