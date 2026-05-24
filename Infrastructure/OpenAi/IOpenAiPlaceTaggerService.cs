using Routa.DTOs;

namespace Routa.Infrastructure.OpenAi;

/// Mekanları GPT ile etiketleyip veritabanına kaydeden servis. Aşırı istek göndermeyin fatura şişer
public interface IOpenAiPlaceTaggerService
{
    /// Mekan listesini GPT'ye gönderir, etiketler üretir ve veritabanına kaydeder.
    Task TagAndSavePlacesAsync(IReadOnlyList<PlaceDto> places, CancellationToken cancellationToken = default);
}
