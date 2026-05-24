namespace Routa.Models;

/// GPT ile üretilen veya manuel eklenen etiket (örn. "Manzaralı", "Sessiz").
public class Tag
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// Bu etikete sahip mekanlar.
    public ICollection<Place> Places { get; set; } = new List<Place>();
}
