using Routa.Models;

namespace Routa.DTOs;

public class PlaceDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double? Rating { get; set; }
    public string? Address { get; set; }
    public RoutaCategory Category { get; set; }
    public int? PriceLevel { get; set; }
    public bool? HasOutdoorSeating { get; set; }
    public bool? IsReservable { get; set; }
    public bool? HasLiveMusic { get; set; }
    public string? PhotoUrl { get; set; }
    public List<string> Tags { get; set; } = new();

    /// <summary>Google Places primaryType (yeni API); GPT uygunluk ve hata ayıklama için.</summary>
    public string? GooglePrimaryType { get; set; }

    /// <summary>Google types listesi (kısaltılmış).</summary>
    public List<string> GoogleTypes { get; set; } = new();

    /// <summary>Veritabanından: öneri listelerinde gösterilmez.</summary>
    public bool ExcludedFromLeisureRouting { get; set; }
}

