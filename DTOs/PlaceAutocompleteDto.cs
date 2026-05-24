namespace Routa.DTOs;

/// <summary>
/// Hızlı mekan önerisi: isim, adres ve koordinat (Places Text Search / otomatik tamamlama akışı).
/// </summary>
public class PlaceAutocompleteDto
{
    public string PlaceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}
