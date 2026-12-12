using Moq;
using SavePoint.BusinessLogic.Services.Interfaces;

namespace SavePoint.Tests.Services
{
    /// <summary>Content-check stand-ins for service tests that aren't about moderation.</summary>
    internal static class TestModeration
    {
        public static IContentModerationService AllowAll
        {
            get
            {
                var mock = new Mock<IContentModerationService>();
                mock.Setup(m => m.CheckAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(ModerationResult.Pass());
                return mock.Object;
            }
        }
    }
}
