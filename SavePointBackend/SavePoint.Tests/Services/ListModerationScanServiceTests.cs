using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.BusinessLogic.Services.Moderation;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Lists;

namespace SavePoint.Tests.Services
{
    public class ListModerationScanServiceTests
    {
        private readonly Mock<IUserListRepository> _lists = new();
        private readonly Mock<IContentModerationService> _moderation = new();
        private readonly ListModerationScanService _scan;

        public ListModerationScanServiceTests()
        {
            _moderation.Setup(m => m.CheckAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(ModerationResult.Pass());
            _scan = new ListModerationScanService(_lists.Object, _moderation.Object, NullLogger<ListModerationScanService>.Instance)
            {
                PauseBetweenLists = TimeSpan.Zero,
            };
        }

        private void Awaiting(params UserList[] lists) =>
            _lists.Setup(r => r.GetListsAwaitingModerationAsync(ListModerationScanService.BatchSize)).ReturnsAsync(lists.ToList());

        private static UserList List(string name, string description = "", bool isDefault = false) =>
            new() { Id = Guid.NewGuid(), Name = name, Description = description, IsDefault = isDefault };

        [Fact]
        public async Task Flags_offending_lists_and_marks_clean_ones_checked()
        {
            var clean = List("Cozy games");
            var bad = List("bad name", "bad description");
            Awaiting(clean, bad);
            _moderation.Setup(m => m.CheckAsync("bad name", It.IsAny<CancellationToken>())).ReturnsAsync(ModerationResult.Reject("hate"));
            _moderation.Setup(m => m.CheckAsync("bad description", It.IsAny<CancellationToken>())).ReturnsAsync(ModerationResult.Reject("blocked word"));

            var flagged = await _scan.ScanAsync();

            flagged.Should().Be(1);
            _lists.Verify(r => r.SetModerationResultAsync(clean.Id, null, It.IsAny<DateTime>()), Times.Once);
            _lists.Verify(r => r.SetModerationResultAsync(bad.Id, "name: hate; description: blocked word", It.IsAny<DateTime>()), Times.Once);
        }

        [Fact]
        public async Task Built_in_list_names_are_not_checked()
        {
            var finished = List("Finished", isDefault: true);
            Awaiting(finished);

            await _scan.ScanAsync();

            _moderation.Verify(m => m.CheckAsync("Finished", It.IsAny<CancellationToken>()), Times.Never);
            _lists.Verify(r => r.SetModerationResultAsync(finished.Id, null, It.IsAny<DateTime>()), Times.Once);
        }

        [Fact]
        public async Task Stops_without_saving_when_the_api_is_down()
        {
            var first = List("Cozy games");
            Awaiting(first, List("Other"));
            _moderation.Setup(m => m.CheckAsync("Cozy games", It.IsAny<CancellationToken>())).ReturnsAsync(ModerationResult.Pass(fullyChecked: false));

            await _scan.ScanAsync();

            _lists.Verify(r => r.SetModerationResultAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTime>()), Times.Never);
        }
    }
}
