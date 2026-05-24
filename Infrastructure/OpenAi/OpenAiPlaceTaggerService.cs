using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Routa.Data;
using Routa.DTOs;
using Routa.Models;

namespace Routa.Infrastructure.OpenAi;

public class OpenAiOptions
{
    public string ApiKey { get; set; } = string.Empty;
}

public class OpenAiPlaceTaggerService : IOpenAiPlaceTaggerService
{
    private const string OpenAiApiUrl = "https://api.openai.com/v1/chat/completions";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };

    private static readonly IReadOnlyDictionary<RoutaCategory, HashSet<string>> TagPools = BuildTagPools();

    private readonly HttpClient _httpClient;
    private readonly ApplicationDbContext _db;
    private readonly ILogger<OpenAiPlaceTaggerService> _logger;
    private readonly string _apiKey;

    public OpenAiPlaceTaggerService(
        HttpClient httpClient,
        ApplicationDbContext db,
        IOptions<OpenAiOptions> options,
        ILogger<OpenAiPlaceTaggerService> logger)
    {
        _httpClient = httpClient;
        _db = db;
        _logger = logger;
        _apiKey = options.Value.ApiKey ?? string.Empty;
    }

    public async Task TagAndSavePlacesAsync(IReadOnlyList<PlaceDto> places, CancellationToken cancellationToken = default)
    {
        if (places.Count == 0) return;

        var localTagCache = new Dictionary<string, Tag>(StringComparer.OrdinalIgnoreCase);

        foreach (var dto in places)
        {
            try
            {
                var eval = await EvaluateLeisureSuitabilityAndTagsAsync(dto, cancellationToken);
                var excluded = !eval.Include;
                var place = await UpsertPlaceAsync(dto, excluded, cancellationToken);

                dto.ExcludedFromLeisureRouting = excluded;

                if (excluded)
                {
                    dto.Tags = new List<string>();
                    _logger.LogInformation(
                        "Mekan gezi önerileri için elendi. PlaceId: {PlaceId}, Name: {Name}",
                        dto.Id, dto.Name);
                    continue;
                }

                await AttachTagsToPlaceAsync(place, eval.Tags, localTagCache, cancellationToken);
                dto.Tags = eval.Tags.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Mekan etiketleme hatası. PlaceId: {PlaceId}, Name: {Name}", dto.Id, dto.Name);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Place> UpsertPlaceAsync(PlaceDto dto, bool excludedFromLeisureRouting, CancellationToken cancellationToken)
    {
        var place = await _db.Places
            .Include(p => p.Tags)
            .FirstOrDefaultAsync(p => p.Id == dto.Id, cancellationToken);

        if (place == null)
        {
            place = new Place
            {
                Id = dto.Id,
                Name = dto.Name,
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                Address = dto.Address ?? string.Empty,
                Rating = dto.Rating,
                Category = dto.Category,
                PriceLevel = dto.PriceLevel,
                HasOutdoorSeating = dto.HasOutdoorSeating,
                IsReservable = dto.IsReservable,
                HasLiveMusic = dto.HasLiveMusic,
                PhotoUrl = dto.PhotoUrl,
                ExcludedFromLeisureRouting = excludedFromLeisureRouting,
                CreatedAt = DateTime.UtcNow
            };
            _db.Places.Add(place);
        }
        else
        {
            place.Name = dto.Name;
            place.Latitude = dto.Latitude;
            place.Longitude = dto.Longitude;
            place.Address = dto.Address ?? place.Address;
            place.Rating = dto.Rating;
            place.Category = dto.Category;
            place.PriceLevel = dto.PriceLevel;
            place.HasOutdoorSeating = dto.HasOutdoorSeating;
            place.IsReservable = dto.IsReservable;
            place.HasLiveMusic = dto.HasLiveMusic;
            place.PhotoUrl = dto.PhotoUrl;
            place.ExcludedFromLeisureRouting = excludedFromLeisureRouting;
        }

        return place;
    }

    private async Task<(bool Include, List<string> Tags)> EvaluateLeisureSuitabilityAndTagsAsync(
        PlaceDto place,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            _logger.LogDebug("OpenAI ApiKey yapılandırılmamış; mekanlar elenmeden devam edilir (etiket yok).");
            return (true, new List<string>());
        }

        var typesStr = place.GoogleTypes is { Count: > 0 }
            ? string.Join(", ", place.GoogleTypes)
            : "(yok)";
        var primary = string.IsNullOrWhiteSpace(place.GooglePrimaryType) ? "(yok)" : place.GooglePrimaryType;

        var systemPrompt = $"""
Routa: kullanıcıların keyifli vakit geçirmesi için mekan öneren bir uygulama (yeme-içme, kültür, park, alışveriş, eğlence, gece hayatı vb.).

Görevin: Verilen kayıt gerçekten bu uygulama için “dışarıda zaman geçirilebilecek” bir mekan mı?

include=false ÖRNEKLERİ (özet): hastane, klinik, acil, eczane, veteriner, okul, üniversite, anaokulu, kreş, kütüphane sadece çalışma (Routa’da ziyaret amaçlı kütüphane hariç — burada tereddüt varsa isim/adresten karar ver), otobüs/metro/tramvay durağı, sadece transit istasyonu, cami/kilise/sinagog (ana işlevi ibadet ve turistik değilse), mezarlık, banka, ATM, noter, vergi dairesi, kolluk, postane, sade ofis, apartman, konut, oto tamir, benzin istasyonu (içinde ayrı kafe yoksa), fabrika, depo, park alanı olmayan düz otopark.

include=true: restoran, kafe, bar, müze, turistik nokta, park, AVM, sinema, bowling, spa (eğlence), otelin içindeki restoran/kafe gibi Google’da ayrı işletme olarak görünen yerler; isim veya tipler açıkça yeme-içme/kültür/eğlence ise dahil et.

ÖNEMLİ: Google bazen yanlış kategorize eder. primary ve types ile birlikte isim ve adresi kullan. Örneğin otel binası “otel/lodging” ise ve sadece konaklama ise include=false; ama isimde “Restaurant”, “Cafe”, “Roof” vb. ve uygun tipler varsa include=true olabilir.

Etiketler: SADECE aşağıdaki Routa kategorisine ait havuzdan 2–4 adet seç (havuz dışı kelime yok). Bu kayıt için Routa kategorisi: {place.Category}

Restaurant: Romantik, Aileye Uygun, Sokak Lezzeti, Şık Akşam Yemeği, Yöresel, Vegan Dostu, Manzaralı, Hızlı Atıştırmalık
Cafe: Çalışmaya Uygun, Nitelikli Kahve, Tatlı Cenneti, Kitap Okumalık, Nostaljik, Evcil Hayvan Dostu, Instagramlık, Sakin
PubBar: Canlı Müzik, Zengin Fıçı, Spor Yayını, Samimi, Kokteyl Uzmanı, Atıştırmalıklar, Teras, Uygun Fiyatlı
NightClub: DJ Performansı, Sabaha Kadar Dans, Kalabalık & Enerjik, Şık Giyim, VIP, Kokteyl Odaklı, Türkçe Pop, Elektronik
Activity: Adrenalin, Takım Oyunu, Yaratıcı Atölye, Çocuklu Aile, Eğlence Dolu, Rekabetçi, Sanatsal, Rahatlatıcı
Culture: Tarihi Doku, Rehberli Tur, Etkileyici Mimari, Sanat Eserleri, Sessiz & Derin, Fotoğraflık, İnteraktif, Kültürel Miras
Shopping: Yöresel Ürünler, Butik, Lüks Markalar, Hediyelik, Antika / Vintage, Pazarlık Yapılabilir, Geniş Yelpaze
Library: Tam Sessizlik, Araştırma Odaklı, Zengin Arşiv, Çalışma Odası, Rahat Koltuklar, Aydınlık Ferah, Tarihi Arşiv
Park: Piknik Alanı, Yürüyüş Parkuru, Doğa İçinde, Manzaralı, Spor Aletleri, Köpek Parkı, Çocuk Oyuncakları, Sakinlik

Yanıt SADECE geçerli JSON (başka metin yok). Alanlar: include (boolean), tags (string dizisi).
include false ise tags mutlaka boş dizi olmalı.
""";

        var userPrompt =
            $"İsim: \"{place.Name}\"\nAdres: {place.Address}\nRoutaCategory: {place.Category}\nGoogle primaryType: {primary}\nGoogle types: {typesStr}";

        var requestBody = new
        {
            model = "gpt-4o-mini",
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            },
            max_tokens = 400,
            response_format = new { type = "json_object" }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, OpenAiApiUrl)
        {
            Content = new StringContent(JsonSerializer.Serialize(requestBody, JsonOptions), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Authorization", $"Bearer {_apiKey}");

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning("OpenAI API hatası. Status: {Status}, Body: {Body}", response.StatusCode, err);
            return (true, new List<string>());
        }

        var json = await response.Content.ReadFromJsonAsync<OpenAiChatResponse>(cancellationToken);
        var content = json?.Choices?.FirstOrDefault()?.Message?.Content?.Trim();
        if (string.IsNullOrWhiteSpace(content))
            return (true, new List<string>());

        content = UnwrapJsonFence(content);

        LeisureEvalJson? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<LeisureEvalJson>(content, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OpenAI JSON ayrıştırılamadı. Ham: {Raw}", content);
            return (true, new List<string>());
        }

        if (parsed is null)
            return (true, new List<string>());

        if (!parsed.Include)
            return (false, new List<string>());

        var rawTags = parsed.Tags ?? new List<string>();
        var cleaned = rawTags
            .Select(CleanTag)
            .Where(s => s.Length > 0 && s.Length <= 100)
            .ToList();

        var filtered = FilterTagsToPool(place.Category, cleaned);
        if (filtered.Count == 0 && cleaned.Count > 0)
            _logger.LogDebug("GPT etiketleri havuzla eşleşmedi, boş bırakıldı. PlaceId: {PlaceId}", place.Id);

        return (true, filtered);
    }

    private static string UnwrapJsonFence(string raw)
    {
        var s = raw.Trim();
        if (!s.StartsWith("```", StringComparison.Ordinal))
            return s;
        var firstNl = s.IndexOf('\n');
        var last = s.LastIndexOf("```", StringComparison.Ordinal);
        if (firstNl < 0 || last <= firstNl)
            return s;
        return s[(firstNl + 1)..last].Trim();
    }

    private static List<string> FilterTagsToPool(RoutaCategory category, IReadOnlyList<string> tags)
    {
        if (tags.Count == 0 || !TagPools.TryGetValue(category, out var pool))
            return new List<string>();

        var list = new List<string>();
        foreach (var t in tags)
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            var x = t.Trim();
            if (!pool.Contains(x)) continue;
            if (list.Any(y => string.Equals(y, x, StringComparison.OrdinalIgnoreCase)))
                continue;
            list.Add(x);
            if (list.Count >= 4) break;
        }

        return list;
    }

    private static IReadOnlyDictionary<RoutaCategory, HashSet<string>> BuildTagPools()
    {
        static HashSet<string> H(params string[] items) =>
            new(items, StringComparer.OrdinalIgnoreCase);

        return new Dictionary<RoutaCategory, HashSet<string>>
        {
            [RoutaCategory.Restaurant] = H(
                "Romantik", "Aileye Uygun", "Sokak Lezzeti", "Şık Akşam Yemeği", "Yöresel", "Vegan Dostu", "Manzaralı", "Hızlı Atıştırmalık"),
            [RoutaCategory.Cafe] = H(
                "Çalışmaya Uygun", "Nitelikli Kahve", "Tatlı Cenneti", "Kitap Okumalık", "Nostaljik", "Evcil Hayvan Dostu", "Instagramlık", "Sakin"),
            [RoutaCategory.PubBar] = H(
                "Canlı Müzik", "Zengin Fıçı", "Spor Yayını", "Samimi", "Kokteyl Uzmanı", "Atıştırmalıklar", "Teras", "Uygun Fiyatlı"),
            [RoutaCategory.NightClub] = H(
                "DJ Performansı", "Sabaha Kadar Dans", "Kalabalık & Enerjik", "Şık Giyim", "VIP", "Kokteyl Odaklı", "Türkçe Pop", "Elektronik"),
            [RoutaCategory.Activity] = H(
                "Adrenalin", "Takım Oyunu", "Yaratıcı Atölye", "Çocuklu Aile", "Eğlence Dolu", "Rekabetçi", "Sanatsal", "Rahatlatıcı"),
            [RoutaCategory.Culture] = H(
                "Tarihi Doku", "Rehberli Tur", "Etkileyici Mimari", "Sanat Eserleri", "Sessiz & Derin", "Fotoğraflık", "İnteraktif", "Kültürel Miras"),
            [RoutaCategory.Shopping] = H(
                "Yöresel Ürünler", "Butik", "Lüks Markalar", "Hediyelik", "Antika / Vintage", "Pazarlık Yapılabilir", "Geniş Yelpaze"),
            [RoutaCategory.Library] = H(
                "Tam Sessizlik", "Araştırma Odaklı", "Zengin Arşiv", "Çalışma Odası", "Rahat Koltuklar", "Aydınlık Ferah", "Tarihi Arşiv"),
            [RoutaCategory.Park] = H(
                "Piknik Alanı", "Yürüyüş Parkuru", "Doğa İçinde", "Manzaralı", "Spor Aletleri", "Köpek Parkı", "Çocuk Oyuncakları", "Sakinlik")
        };
    }

    private static string CleanTag(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        return s.Trim().Trim('.', ';', '"', '\'').Trim();
    }

    private async Task AttachTagsToPlaceAsync(
        Place place,
        IReadOnlyList<string> tagNames,
        Dictionary<string, Tag> localTagCache,
        CancellationToken cancellationToken)
    {
        foreach (var name in tagNames)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;

            if (localTagCache.TryGetValue(name, out var cachedTag))
            {
                if (!place.Tags.Any(t => t.Id == cachedTag.Id))
                    place.Tags.Add(cachedTag);
                continue;
            }

            var tag = await _db.Tags.FirstOrDefaultAsync(t => t.Name == name, cancellationToken);
            if (tag == null)
            {
                tag = new Tag { Id = Guid.NewGuid(), Name = name };
                _db.Tags.Add(tag);
            }

            localTagCache[name] = tag;

            if (!place.Tags.Any(t => t.Id == tag.Id))
                place.Tags.Add(tag);
        }
    }

    private sealed class LeisureEvalJson
    {
        public bool Include { get; set; }
        public List<string>? Tags { get; set; }
    }

    private sealed class OpenAiChatResponse
    {
        public List<OpenAiChoice>? Choices { get; set; }
    }

    private sealed class OpenAiChoice
    {
        public OpenAiMessage? Message { get; set; }
    }

    private sealed class OpenAiMessage
    {
        public string? Content { get; set; }
    }
}
