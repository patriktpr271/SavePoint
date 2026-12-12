using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using SavePoint.BusinessLogic.Services.Igdb;
using Xunit;

namespace SavePoint.Tests.Services.Igdb
{
    public class IgdbOnDemandGateTests
    {
        private static IgdbOnDemandGate Gate(FakeTimeProvider? time = null, int perDay = 500) =>
            new(new IgdbOnDemandOptions { Concurrency = 2, SlotWait = TimeSpan.FromSeconds(5), ImportsPerDay = perDay },
                time ?? new FakeTimeProvider(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero)));

        [Fact]
        public async Task TryEnterAsync_ThirdCallerWaitsUntilASlotFrees()
        {
            var gate = Gate();
            var first = await gate.TryEnterAsync(CancellationToken.None);
            var second = await gate.TryEnterAsync(CancellationToken.None);

            var third = gate.TryEnterAsync(CancellationToken.None);
            await Task.Delay(100);
            third.IsCompleted.Should().BeFalse();

            first!.Dispose();
            (await third).Should().NotBeNull();
            second.Should().NotBeNull();
        }

        [Fact]
        public async Task TryEnterAsync_NoSlotWithinTheWait_ReturnsNull()
        {
            var gate = new IgdbOnDemandGate(
                new IgdbOnDemandOptions { Concurrency = 1, SlotWait = TimeSpan.FromMilliseconds(50), ImportsPerDay = 500 },
                TimeProvider.System);
            using var held = await gate.TryEnterAsync(CancellationToken.None);

            (await gate.TryEnterAsync(CancellationToken.None)).Should().BeNull();
        }

        [Fact]
        public void TryTakeDailyImport_StopsAt500AndResetsNextUtcDay()
        {
            var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 12, 23, 0, 0, TimeSpan.Zero));
            var gate = Gate(time);

            Enumerable.Range(0, 500).Select(_ => gate.TryTakeDailyImport()).ToList().Should().AllBeEquivalentTo(true);
            gate.TryTakeDailyImport().Should().BeFalse();

            time.Advance(TimeSpan.FromHours(1));
            gate.TryTakeDailyImport().Should().BeTrue();
        }
    }
}
