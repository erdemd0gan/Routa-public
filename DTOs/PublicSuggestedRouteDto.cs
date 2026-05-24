namespace Routa.DTOs;

/// <summary>
/// Kişisel skor kullanılmayan, konuma göre genel üç duraklı rota önerisi.
/// </summary>
public class PublicSuggestedRouteDto
{
    public string Title { get; set; } = string.Empty;

    /// <summary>Sıralı duraklar (en fazla 3).</summary>
    public List<PlaceDto> Stops { get; set; } = new();

    /// <summary>Kaba tahmini süre (dakika): ziyaret + kısa yürüyüş.</summary>
    public int ApproxDurationMinutes { get; set; }

    /// <summary>Üretim yolu: ai veya heuristic (hata/anahtar yoksa).</summary>
    public string Source { get; set; } = "heuristic";
}
