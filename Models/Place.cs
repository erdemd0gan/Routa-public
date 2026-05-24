namespace Routa.Models;


/// Google Places API'den gelen mekan bilgisi
public class Place
{
    /// Google Place Id (Primary Key).
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Address { get; set; } = string.Empty;
    public double? Rating { get; set; }
    public DateTime CreatedAt { get; set; }

   
    /// Mekanın ana kategorisi
    public RoutaCategory Category { get; set; }


    /// Google'dan gelen fiyat skalası (0-4 arası)
    public int? PriceLevel { get; set; }
    /// Açık alanı var mı?
    public bool? HasOutdoorSeating { get; set; }
    /// Rezervasyon alıyor mu?
    public bool? IsReservable { get; set; }
    /// Canlı müzik var mı?
    public bool? HasLiveMusic { get; set; }
    /// Google Places API'den gelen fotoğraf URL'i
    public string? PhotoUrl { get; set; }

    /// GPT / iş kuralları: gezi-eğlence rotasına uygun değil (hastane, okul, durak vb.).
    public bool ExcludedFromLeisureRouting { get; set; }

    /// Bu mekana atanmış etiketler (GPT ile üretilen vb.).
    public ICollection<Tag> Tags { get; set; } = new List<Tag>();
}
