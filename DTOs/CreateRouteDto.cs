namespace Routa.DTOs;
/// Yeni rota oluşturma isteği için koydum
public class CreateRouteDto
{

    /// Kullanıcının seçtiği mekan IDleri (sırayla)
    public List<string> PlaceIds { get; set; } = new();
}
