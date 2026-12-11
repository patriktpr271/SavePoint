using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.BusinessLogic.Services.Moderation;

namespace SavePoint.Tests.Services
{
    public class ContentModerationServiceTests
    {
        private readonly Mock<IModerationApiClient> _api = new();

        private ContentModerationService Service(bool apiEnabled)
        {
            _api.SetupGet(a => a.Enabled).Returns(apiEnabled);
            return new ContentModerationService(_api.Object, NullLogger<ContentModerationService>.Instance);
        }

        [Fact]
        public async Task Blocked_word_is_rejected_without_calling_the_api()
        {
            var result = await Service(apiEnabled: true).CheckAsync("kurva lista");

            result.Allowed.Should().BeFalse();
            result.Reason.Should().Be(ContentModerationService.BlockedWordReason);
            _api.Verify(a => a.CheckAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Without_api_key_clean_text_passes_as_fully_checked()
        {
            var result = await Service(apiEnabled: false).CheckAsync("Cozy games");

            result.Should().Be(ModerationResult.Pass());
            _api.Verify(a => a.CheckAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Api_categories_reject_the_text()
        {
            _api.Setup(a => a.CheckAsync("some text", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { "hate", "harassment" });

            var result = await Service(apiEnabled: true).CheckAsync("some text");

            result.Allowed.Should().BeFalse();
            result.Reason.Should().Be("hate, harassment");
        }

        [Fact]
        public async Task Api_with_no_categories_passes()
        {
            _api.Setup(a => a.CheckAsync("Cozy games", It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<string>());

            var result = await Service(apiEnabled: true).CheckAsync("Cozy games");

            result.Should().Be(ModerationResult.Pass());
        }

        [Fact]
        public async Task Api_down_allows_the_text_but_marks_it_not_fully_checked()
        {
            _api.Setup(a => a.CheckAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyList<string>?)null);

            var result = await Service(apiEnabled: true).CheckAsync("Cozy games");

            result.Allowed.Should().BeTrue();
            result.FullyChecked.Should().BeFalse();
        }

        [Fact]
        public async Task Empty_text_passes_without_any_check()
        {
            var result = await Service(apiEnabled: true).CheckAsync("  ");

            result.Should().Be(ModerationResult.Pass());
            _api.Verify(a => a.CheckAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
