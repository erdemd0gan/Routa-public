using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Routa.DTOs;

namespace Routa.Controllers;

/// <summary>
/// OSRM (Project OSRM) üzerinden yürüyüş rotası geometrisi — tarayıcı CORS yerine sunucu proxy.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class RoutingController : ControllerBase
{
    /// <summary>OSRM profili: yaya — <c>walking</c> genel sunucuda yok/yanlış davranabiliyor.</summary>
    private const string OsrmBase = "https://router.project-osrm.org/route/v1/foot/";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<RoutingController> _logger;

    public RoutingController(IHttpClientFactory httpClientFactory, ILogger<RoutingController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>
    /// Duraklar arası yürüme yolu. <c>points</c>: <c>lat,lng|lat,lng|...</c> sırasıyla.
    /// </summary>
    [HttpGet("walking")]
    [ProducesResponseType(typeof(WalkingRouteResponseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<WalkingRouteResponseDto>> GetWalkingPolyline(
        [FromQuery] string points,
        CancellationToken cancellationToken = default)
    {
        var waypoints = ParseWaypoints(points);
        if (waypoints.Count < 2)
            return Ok(new WalkingRouteResponseDto());

        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(20);
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Routa/1.0");

        var poly = await TryOsrmRouteAsync(client, waypoints, cancellationToken);
        if (poly.Count >= 2)
            return Ok(new WalkingRouteResponseDto { Polyline = poly });

        poly = await TryOsrmLegByLegAsync(client, waypoints, cancellationToken);
        return Ok(new WalkingRouteResponseDto { Polyline = poly });
    }

    private static List<(double Lat, double Lng)> ParseWaypoints(string raw)
    {
        var list = new List<(double Lat, double Lng)>();
        foreach (var seg in raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = seg.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != 2) continue;
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat))
                continue;
            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lng))
                continue;
            if (lat is < -90 or > 90 or double.NaN or double.PositiveInfinity or double.NegativeInfinity)
                continue;
            if (lng is < -180 or > 180 or double.NaN or double.PositiveInfinity or double.NegativeInfinity)
                continue;
            list.Add((lat, lng));
        }

        return list;
    }

    private async Task<List<WalkingRoutePointDto>> TryOsrmRouteAsync(
        HttpClient client,
        IReadOnlyList<(double Lat, double Lng)> waypoints,
        CancellationToken cancellationToken)
    {
        try
        {
            var coordPath = string.Join(";", waypoints.Select(w => $"{w.Lng.ToString(CultureInfo.InvariantCulture)},{w.Lat.ToString(CultureInfo.InvariantCulture)}"));
            // continue_straight=false: ara noktalarda zorunlu düz devam / gereksiz dolanımı azaltır (yaya).
            var url = $"{OsrmBase}{coordPath}?overview=full&geometries=geojson&continue_straight=false";
            using var response = await client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return new List<WalkingRoutePointDto>();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return ParseOsrmGeometry(stream);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "OSRM tek parça rota alınamadı.");
            return new List<WalkingRoutePointDto>();
        }
    }

    private async Task<List<WalkingRoutePointDto>> TryOsrmLegByLegAsync(
        HttpClient client,
        IReadOnlyList<(double Lat, double Lng)> waypoints,
        CancellationToken cancellationToken)
    {
        var combined = new List<WalkingRoutePointDto>();
        for (var i = 0; i < waypoints.Count - 1; i++)
        {
            var a = waypoints[i];
            var b = waypoints[i + 1];
            var leg = await TryOsrmRouteAsync(client, new[] { a, b }, cancellationToken);
            if (leg.Count < 2)
            {
                AppendStraightLeg(combined, a, b);
                continue;
            }

            if (combined.Count > 0 && leg.Count > 0)
            {
                var last = combined[^1];
                var first = leg[0];
                if (Math.Abs(last.Lat - first.Lat) < 1e-9 && Math.Abs(last.Lng - first.Lng) < 1e-9)
                    leg = leg.Skip(1).ToList();
            }

            combined.AddRange(leg);
        }

        return combined;
    }

    private static void AppendStraightLeg(
        List<WalkingRoutePointDto> combined,
        (double Lat, double Lng) a,
        (double Lat, double Lng) b)
    {
        if (combined.Count == 0)
            combined.Add(new WalkingRoutePointDto { Lat = a.Lat, Lng = a.Lng });
        else
        {
            var last = combined[^1];
            if (Math.Abs(last.Lat - a.Lat) > 1e-9 || Math.Abs(last.Lng - a.Lng) > 1e-9)
                combined.Add(new WalkingRoutePointDto { Lat = a.Lat, Lng = a.Lng });
        }

        combined.Add(new WalkingRoutePointDto { Lat = b.Lat, Lng = b.Lng });
    }

    private List<WalkingRoutePointDto> ParseOsrmGeometry(Stream stream)
    {
        try
        {
            using var doc = JsonDocument.Parse(stream);
            var routes = doc.RootElement.GetProperty("routes");
            if (routes.GetArrayLength() == 0)
                return new List<WalkingRoutePointDto>();

            var geometry = routes[0].GetProperty("geometry");
            if (geometry.TryGetProperty("coordinates", out var coordsEl) && coordsEl.ValueKind == JsonValueKind.Array)
            {
                var list = new List<WalkingRoutePointDto>();
                foreach (var c in coordsEl.EnumerateArray())
                {
                    if (c.ValueKind != JsonValueKind.Array || c.GetArrayLength() < 2)
                        continue;
                    var lon = c[0].GetDouble();
                    var lat = c[1].GetDouble();
                    list.Add(new WalkingRoutePointDto { Lat = lat, Lng = lon });
                }

                return list;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "OSRM yanıtı ayrıştırılamadı.");
        }

        return new List<WalkingRoutePointDto>();
    }
}
