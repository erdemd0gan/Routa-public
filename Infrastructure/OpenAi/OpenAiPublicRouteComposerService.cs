using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Routa.Infrastructure.OpenAi;

public class OpenAiPublicRouteComposerService : IOpenAiPublicRouteComposerService
{
    private const string OpenAiApiUrl = "https://api.openai.com/v1/chat/completions";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<OpenAiPublicRouteComposerService> _logger;
    private readonly string _apiKey;

    public OpenAiPublicRouteComposerService(
        HttpClient httpClient,
        IOptions<OpenAiOptions> options,
        ILogger<OpenAiPublicRouteComposerService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _apiKey = options.Value.ApiKey ?? string.Empty;
    }

    public async Task<IReadOnlyList<OpenAiPublicRouteComposeResult>?> TryComposeThreeRoutesAsync(
        IReadOnlyList<PublicRoutePlaceBrief> candidates,
        CancellationToken cancellationToken = default)
    {
        if (candidates.Count < 9 || string.IsNullOrWhiteSpace(_apiKey))
            return null;

        var payload = candidates.Select(c => new
        {
            id = c.Id,
            name = c.Name,
            category = c.Category,
            tags = c.Tags.Take(8).ToList(),
            distanceKm = Math.Round(c.DistanceKm, 2),
            rating = c.Rating
        }).ToList();

        var systemPrompt =
            "Sen Routa uygulaması için şehir rotaları seçiyorsun. Verilen JSON listedeki mekan id'lerinden tam 9 farklı id kullan: " +
            "3 ayrı rota, her rotada tam 3 id ve ziyaret sırası mantıklı olsun (ör. gezi/kültür veya park → kahve/ara → yemek benzeri). " +
            "Listede olmayan id kullanma; aynı id iki rotada veya aynı rotada iki kez olmasın. " +
            "Her rota için yalnızca kısa bir Türkçe title ver (özet/summary yazma). " +
            "Yanıt tek JSON nesnesi: {\"routes\":[{\"title\":\"...\",\"orderedPlaceIds\":[\"id1\",\"id2\",\"id3\"]},{\"title\":\"...\",\"orderedPlaceIds\":[\"id4\",\"id5\",\"id6\"]},{\"title\":\"...\",\"orderedPlaceIds\":[\"id7\",\"id8\",\"id9\"]}]}";

        var userPrompt = "Aday mekanlar (JSON):\n" + JsonSerializer.Serialize(payload, JsonOptions);

        var requestBody = new
        {
            model = "gpt-4o-mini",
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            },
            max_tokens = 700,
            temperature = 0.35
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, OpenAiApiUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(requestBody, JsonOptions), Encoding.UTF8,
                    "application/json")
            };
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {_apiKey}");

            var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("OpenAI çoklu rota hatası: {Status} {Body}", response.StatusCode, err);
                return null;
            }

            var json = await response.Content.ReadFromJsonAsync<OpenAiChatEnvelope>(cancellationToken);
            var content = json?.Choices?.FirstOrDefault()?.Message?.Content;
            if (string.IsNullOrWhiteSpace(content))
                return null;

            var parsed = JsonSerializer.Deserialize<OpenAiThreeRoutesJson>(content, JsonOptions);
            var routes = parsed?.Routes;
            if (routes is null || routes.Count != 3)
                return null;

            var allowed = new HashSet<string>(candidates.Select(c => c.Id), StringComparer.Ordinal);
            var usedGlobally = new HashSet<string>(StringComparer.Ordinal);
            var results = new List<OpenAiPublicRouteComposeResult>();

            foreach (var r in routes)
            {
                var ids = r.OrderedPlaceIds;
                if (ids is null || ids.Count != 3)
                    return null;
                if (ids.Any(id => string.IsNullOrWhiteSpace(id) || !allowed.Contains(id)))
                    return null;
                if (ids.Any(id => !usedGlobally.Add(id)))
                    return null;
                results.Add(new OpenAiPublicRouteComposeResult
                {
                    Title = string.IsNullOrWhiteSpace(r.Title) ? "Önerilen rota" : r.Title.Trim(),
                    OrderedPlaceIds = ids.ToList()
                });
            }

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OpenAI çoklu rota istisnası");
            return null;
        }
    }

    private sealed class OpenAiChatEnvelope
    {
        public List<OpenAiChoiceDto>? Choices { get; set; }
    }

    private sealed class OpenAiChoiceDto
    {
        public OpenAiMessageDto? Message { get; set; }
    }

    private sealed class OpenAiMessageDto
    {
        public string? Content { get; set; }
    }

    private sealed class OpenAiThreeRoutesJson
    {
        public List<OpenAiOneRouteJson>? Routes { get; set; }
    }

    private sealed class OpenAiOneRouteJson
    {
        public string? Title { get; set; }
        public List<string>? OrderedPlaceIds { get; set; }
    }
}
