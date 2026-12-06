using SavePoint.Common.Exceptions;
using SavePoint.DAL.Repositories;
using SavePoint.Entities.Lists;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Database
{
    public class ListReportRepositoryTests : IClassFixture<WebApplicationFixture>
    {
        private readonly WebApplicationFixture _factory;

        public ListReportRepositoryTests(WebApplicationFixture factory) => _factory = factory;

        private async Task<(Guid ListId, string ReporterId)> SeedAsync()
        {
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var owner = NewUser();
            var reporter = NewUser();
            context.Users.AddRange(owner, reporter);
            var list = new UserList { Id = Guid.NewGuid(), Name = "Some list", UserId = owner.Id };
            context.UserLists.Add(list);
            await context.SaveChangesAsync();
            return (list.Id, reporter.Id);
        }

        private static ApplicationUser NewUser()
        {
            var name = "rep" + Guid.NewGuid().ToString("N")[..12];
            return new ApplicationUser { UserName = name, NormalizedUserName = name.ToUpperInvariant(), Email = name + "@example.com" };
        }

        private static ListReport Report(Guid listId, string reporterId) => new()
        {
            Id = Guid.NewGuid(), UserListId = listId, ReporterUserId = reporterId, Reason = ListReportReasons.Offensive,
        };

        [Fact]
        public async Task Add_ThenExists_IsTrue()
        {
            var (listId, reporterId) = await SeedAsync();
            using var scope = _factory.Services.CreateScope();
            var repo = new ListReportRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());

            await repo.AddAsync(Report(listId, reporterId));

            (await repo.ExistsAsync(listId, reporterId)).Should().BeTrue();
            (await repo.ExistsAsync(listId, "someone-else")).Should().BeFalse();
        }

        [Fact]
        public async Task Add_SameReporterTwice_ThrowsConflict()
        {
            var (listId, reporterId) = await SeedAsync();
            using (var first = _factory.Services.CreateScope())
                await new ListReportRepository(first.ServiceProvider.GetRequiredService<ApplicationDbContext>()).AddAsync(Report(listId, reporterId));

            using var scope = _factory.Services.CreateScope();
            var repo = new ListReportRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
            var act = () => repo.AddAsync(Report(listId, reporterId));

            await act.Should().ThrowAsync<ConflictException>();
        }

        [Fact]
        public async Task DeletingList_RemovesItsReports()
        {
            var (listId, reporterId) = await SeedAsync();
            using (var first = _factory.Services.CreateScope())
                await new ListReportRepository(first.ServiceProvider.GetRequiredService<ApplicationDbContext>()).AddAsync(Report(listId, reporterId));

            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.UserLists.Remove(await context.UserLists.SingleAsync(l => l.Id == listId));
            await context.SaveChangesAsync();

            (await context.ListReports.CountAsync(r => r.UserListId == listId)).Should().Be(0);
        }
    }
}
