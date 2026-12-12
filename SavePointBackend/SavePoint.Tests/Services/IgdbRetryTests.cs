using System.Diagnostics;
using System.Net;
using FluentAssertions;
using RestEase;
using SavePoint.BusinessLogic.Services;
using Xunit;

namespace SavePoint.Tests.Services
{
    public class IgdbRetryTests
    {
        private static ApiException TooManyRequests() =>
            new(new HttpRequestMessage(HttpMethod.Post, "https://api.igdb.com/v4/games"),
                new HttpResponseMessage(HttpStatusCode.TooManyRequests), "");

        [Fact]
        public async Task WithRetry_NoRetries_FailsAtOnceOn429()
        {
            var calls = 0;
            var watch = Stopwatch.StartNew();

            Func<Task<int>> act = () => IGDBImportService.WithRetry<int>(() => { calls++; throw TooManyRequests(); }, maxRetries: 0);

            await act.Should().ThrowAsync<ApiException>();
            calls.Should().Be(1);
            watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
        }
    }
}
