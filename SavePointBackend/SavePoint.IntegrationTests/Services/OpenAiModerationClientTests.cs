using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SavePoint.Host.Services.Moderation;

namespace SavePoint.IntegrationTests.Services
{
    public class OpenAiModerationClientTests
    {
        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
            public HttpRequestMessage? Request { get; private set; }
            public string? Body { get; private set; }

            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Request = request;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                return _respond(request);
            }
        }

        private const string FlaggedResponse = """
            {
              "id": "modr-1",
              "model": "omni-moderation-latest",
              "results": [{
                "flagged": true,
                "categories": {
                  "harassment": true, "harassment/threatening": false, "hate": true, "hate/threatening": false,
                  "sexual": false, "sexual/minors": false, "self-harm": false, "self-harm/intent": false,
                  "self-harm/instructions": false, "violence": true, "violence/graphic": false,
                  "illicit": false, "illicit/violent": false
                },
                "category_scores": { "harassment": 0.9, "hate": 0.8, "violence": 0.7 }
              }]
            }
            """;

        private static (OpenAiModerationClient Client, StubHandler Handler) Create(string key, Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            var handler = new StubHandler(respond);
            var client = new OpenAiModerationClient(new HttpClient(handler), new ModerationOptions { OpenAiApiKey = key },
                NullLogger<OpenAiModerationClient>.Instance);
            return (client, handler);
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

        [Fact]
        public void Parse_returns_only_blocked_categories_violence_is_ignored()
        {
            using var doc = JsonDocument.Parse(FlaggedResponse);

            OpenAiModerationClient.ParseBlockedCategories(doc.RootElement).Should().BeEquivalentTo("harassment", "hate");
        }

        [Fact]
        public async Task Sends_the_text_with_the_key_and_model()
        {
            var (client, handler) = Create("test-key", _ => Json(FlaggedResponse));

            var result = await client.CheckAsync("some list name");

            result.Should().BeEquivalentTo("harassment", "hate");
            handler.Request!.RequestUri!.ToString().Should().Be(OpenAiModerationClient.Endpoint);
            handler.Request.Headers.Authorization!.Parameter.Should().Be("test-key");
            handler.Body.Should().Contain("\"input\":\"some list name\"").And.Contain(OpenAiModerationClient.Model);
        }

        [Fact]
        public async Task Without_key_it_is_disabled_and_calls_nothing()
        {
            var (client, handler) = Create("", _ => throw new InvalidOperationException("should not be called"));

            client.Enabled.Should().BeFalse();
            (await client.CheckAsync("text")).Should().BeEmpty();
            handler.Request.Should().BeNull();
        }

        [Theory]
        [InlineData(HttpStatusCode.Unauthorized)]
        [InlineData(HttpStatusCode.TooManyRequests)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public async Task Error_status_means_unavailable(HttpStatusCode status)
        {
            var (client, _) = Create("test-key", _ => Json("{}", status));

            (await client.CheckAsync("text")).Should().BeNull();
        }

        [Fact]
        public async Task Unexpected_body_means_unavailable()
        {
            var (client, _) = Create("test-key", _ => Json("""{"results":[]}"""));

            (await client.CheckAsync("text")).Should().BeNull();
        }

        [Fact]
        public async Task Network_failure_means_unavailable()
        {
            var (client, _) = Create("test-key", _ => throw new HttpRequestException("down"));

            (await client.CheckAsync("text")).Should().BeNull();
        }
    }
}
