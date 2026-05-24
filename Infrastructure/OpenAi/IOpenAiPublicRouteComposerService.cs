namespace Routa.Infrastructure.OpenAi;

/// <summary>
/// Aday mekan listesinden üç ayrı rota (her biri 3 durak) + başlıklar üretir; id'ler yalnızca listeden ve rotalar arası tekrarsız.
/// </summary>
public interface IOpenAiPublicRouteComposerService
{
    /// <returns>Tam 3 rota yoksa null.</returns>
    Task<IReadOnlyList<OpenAiPublicRouteComposeResult>?> TryComposeThreeRoutesAsync(
        IReadOnlyList<PublicRoutePlaceBrief> candidates,
        CancellationToken cancellationToken = default);
}

/// <summary>AI prompt'una giden özet alanlar.</summary>
public sealed class PublicRoutePlaceBrief
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public IReadOnlyList<string> Tags { get; set; } = Array.Empty<string>();
    public double DistanceKm { get; set; }
    public double? Rating { get; set; }
}

public sealed class OpenAiPublicRouteComposeResult
{
    public string Title { get; set; } = string.Empty;
    public IReadOnlyList<string> OrderedPlaceIds { get; set; } = Array.Empty<string>();
}
