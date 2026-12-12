using FluentAssertions;
using SavePoint.BusinessLogic.Services.Psn;

namespace SavePoint.Tests.Services
{
    public class PsnStoreQueryTests
    {
        private static PsnStoreRow Row(long game, string title) => new(game, $"UP9000-{title}_00-X0000000000000");

        [Fact]
        public async Task FetchAll_FullFirstPage_RequestsSecondPage()
        {
            var offsets = new List<int>();
            var result = await PsnStoreQuery.FetchAllAsync(offset =>
            {
                offsets.Add(offset);
                IReadOnlyList<PsnStoreRow> page = offset == 0
                    ? new[] { Row(1, "CUSA00001"), Row(1, "PPSA00002") }
                    : new[] { Row(2, "CUSA00003") };
                return Task.FromResult(page);
            }, pageSize: 2);

            offsets.Should().Equal(0, 2);
            result.Rows.Should().Be(3);
            result.CapHit.Should().BeFalse();
            result.TitleIds[1].Should().BeEquivalentTo("CUSA00001", "PPSA00002");
            result.TitleIds[2].Should().BeEquivalentTo("CUSA00003");
        }

        [Fact]
        public async Task FetchAll_FullPageWithNullGameRow_StillRequestsSecondPage()
        {
            var offsets = new List<int>();
            var result = await PsnStoreQuery.FetchAllAsync(offset =>
            {
                offsets.Add(offset);
                IReadOnlyList<PsnStoreRow> page = offset == 0
                    ? new[] { new PsnStoreRow(null, "UP9000-CUSA00009_00-X"), Row(1, "CUSA00001") }
                    : new[] { Row(2, "CUSA00003") };
                return Task.FromResult(page);
            }, pageSize: 2);

            offsets.Should().Equal(0, 2);
            result.Rows.Should().Be(3);
            result.TitleIds.Keys.Should().BeEquivalentTo(new long[] { 1, 2 });
        }

        [Fact]
        public async Task FetchAll_ShortFirstPage_StopsAfterOneRequest()
        {
            var calls = 0;
            await PsnStoreQuery.FetchAllAsync(_ =>
            {
                calls++;
                return Task.FromResult<IReadOnlyList<PsnStoreRow>>(new[] { Row(1, "CUSA00001") });
            }, pageSize: 2);
            calls.Should().Be(1);
        }

        [Fact]
        public async Task FetchAll_ReportsWhenPageCapIsHit()
        {
            var result = await PsnStoreQuery.FetchAllAsync(
                _ => Task.FromResult<IReadOnlyList<PsnStoreRow>>(new[] { Row(1, "CUSA00001") }), pageSize: 1, maxPages: 3);
            result.Rows.Should().Be(3);
            result.CapHit.Should().BeTrue();
        }

        [Fact]
        public void UidCondition_DropsIdsThatAreNotTitleIds()
        {
            var condition = PsnStoreQuery.UidCondition(new[] { "CUSA00552", "CUSA1\"* | x", "PPSA01234 ", "bad" });
            condition.Should().Be("(uid ~ *\"CUSA00552\"*)");
        }

        [Fact]
        public void UidCondition_NoValidIds_ReturnsNull()
        {
            PsnStoreQuery.UidCondition(new[] { "a\"b" }).Should().BeNull();
        }
    }
}
