using IGDB;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Helpers;

namespace SavePoint.BusinessLogic.Services.Igdb
{
    public sealed class IgdbSearchClient : IIgdbSearchClient
    {
        private readonly IGDBClient _client;

        public IgdbSearchClient(IGDBClient client)
        {
            _client = client;
        }

        public async Task<IReadOnlyList<IgdbSearchHit>> SearchAsync(string term, int limit, CancellationToken ct)
        {
            // The term is already free of quotes and backslashes (IgdbFallbackService cleans it).
            var games = await _client.QueryAsync<IGDB.Models.Game>(
                IGDBClient.Endpoints.Games,
                $"search \"{term}\"; fields id,name,cover.url,first_release_date,{AdultContentRules.IgdbFields}; " +
                $"where {IgdbGameFilter.OnDemandCondition}; limit {limit};");

            return games
                .Where(g => g?.Id != null && !string.IsNullOrWhiteSpace(g.Name))
                .Select(g => new IgdbSearchHit(
                    g.Id!.Value,
                    g.Name!,
                    IgdbImageUrl.ToCoverUrl(g.Cover?.Value?.Url, IgdbImageUrl.SmallCoverSize),
                    g.FirstReleaseDate?.UtcDateTime.Year,
                    AdultContentRules.IsAdult(g)))
                .ToList();
        }
    }
}
