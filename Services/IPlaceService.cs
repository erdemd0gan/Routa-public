using Routa.DTOs;
using Routa.Models;

namespace Routa.Services;

/// <summary>
/// Mekan keşfi ve arama işlemleri (Google + DB + GPT entegrasyonu).
/// </summary>
public interface IPlaceService
{
    /// <summary>
    /// Yakındaki mekanlar: Google Nearby + yeni kayıtlar için etiketleme + DB etiket zenginleştirme.
    /// Filtre yokken öneri zincirinin ilk adımı.
    /// </summary>
    /// <param name="deferOpenAiForNewPlaces">
    /// true ise yeni mekanlar önce DB'ye hızlıca yazılır, OpenAI etiketleme arka planda yapılır;
    /// öneri listesi gibi uçlarda istek zaman aşımı / boş yanıt riskini azaltır.
    /// </param>
    Task<IReadOnlyList<PlaceDto>> NearbyPlacesAsync(
        double latitude,
        double longitude,
        double radiusInMeters,
        RoutaCategory? category = null,
        bool deferOpenAiForNewPlaces = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Keşfet endpoint'i: Metin/kategori/etiket filtreleriyle arama; yeni mekanları etiketler,
    /// sonuçları DB etiketleriyle zenginleştirir ve isteğe bağlı etiket filtresi uygular.
    /// </summary>
    /// <param name="deferOpenAiForNewPlaces">Yeni mekanlar için OpenAI etiketlemesini arka plana erteler.</param>
    Task<IReadOnlyList<PlaceDto>> ExplorePlacesAsync(
        string? query,
        string? category,
        double? lat,
        double? lng,
        int radius,
        string? tagFilter,
        bool deferOpenAiForNewPlaces = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Mekan adı otomatik tamamlama: önce DB, sonra Google Autocomplete; Redis ile ucuzlatılır.
    /// </summary>
    Task<IReadOnlyList<PlaceAutocompleteDto>> AutocompletePlacesAsync(
        string query,
        double? latitude,
        double? longitude,
        string? sessionToken = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Google Places tek mekan (harita/konum çözümü); oturum token'ı ile seçim sonrası çağrıda fatura optimizasyonu.
    /// </summary>
    Task<PlaceDto?> GetPlaceByIdAsync(string placeId, string? sessionToken = null, CancellationToken cancellationToken = default);
}
