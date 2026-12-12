namespace SavePoint.BusinessLogic.Services.Interfaces
{
    /// <summary>
    /// A game from an IGDB name search. CoverUrl is a small https cover, or null.
    /// IsAdult follows AdultContentRules, like the catalogue's Game.IsAdult.
    /// </summary>
    public sealed record IgdbSearchHit(long IgdbId, string Name, string? CoverUrl, int? ReleaseYear, bool IsAdult = false);

    /// <summary>IGDB's name search, limited to games visitors may import (IgdbGameFilter.OnDemandCondition).</summary>
    public interface IIgdbSearchClient
    {
        /// <summary>Searches IGDB once (no retries). Throws on IGDB or network errors.</summary>
        Task<IReadOnlyList<IgdbSearchHit>> SearchAsync(string term, int limit, CancellationToken ct);
    }
}
