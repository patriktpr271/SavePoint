using Microsoft.AspNetCore.Identity;
using SavePoint.Common.Dtos.Admin;
using SavePoint.DAL.Repositories;
using SavePoint.Entities.Lists;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Database
{
    /// <summary>
    /// The fixture's database is shared with other tests, so every assertion looks only at the
    /// lists this test created.
    /// </summary>
    public class AdminListQueriesTests : IClassFixture<WebApplicationFixture>
    {
        private readonly WebApplicationFixture _factory;

        public AdminListQueriesTests(WebApplicationFixture factory) => _factory = factory;

        private (IServiceScope Scope, ApplicationDbContext Context, AdminRepository Repo) Open()
        {
            var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return (scope, context, new AdminRepository(context));
        }

        private async Task<ApplicationUser> UserAsync(string prefix = "adm")
        {
            var (scope, context, _) = Open();
            using (scope)
            {
                var name = prefix + Guid.NewGuid().ToString("N")[..12];
                var user = new ApplicationUser { UserName = name, NormalizedUserName = name.ToUpperInvariant(), Email = name + "@example.com" };
                context.Users.Add(user);
                await context.SaveChangesAsync();
                return user;
            }
        }

        private async Task<Guid> ListAsync(string ownerId, string name = "List", bool isPublic = true, bool isDefault = false)
        {
            var (scope, context, _) = Open();
            using (scope)
            {
                var list = new UserList { Id = Guid.NewGuid(), Name = name, UserId = ownerId, IsPublic = isPublic, IsDefault = isDefault };
                context.UserLists.Add(list);
                await context.SaveChangesAsync();
                return list.Id;
            }
        }

        private async Task ReportAsync(Guid listId, string reason = ListReportReasons.Offensive, bool resolved = false, string? reporterId = null)
        {
            reporterId ??= (await UserAsync("rpt")).Id;
            var (scope, context, _) = Open();
            using (scope)
            {
                context.ListReports.Add(new ListReport
                {
                    Id = Guid.NewGuid(), UserListId = listId, ReporterUserId = reporterId, Reason = reason,
                    ResolvedAt = resolved ? DateTime.UtcNow : null,
                });
                await context.SaveChangesAsync();
            }
        }

        private async Task<List<AdminListDto>> ReportedAsync(params Guid[] mine)
        {
            var (scope, _, repo) = Open();
            using (scope)
            {
                var page = await repo.GetReportedListsAsync(1, 100);
                return page.Items.Where(i => mine.Contains(i.Id)).ToList();
            }
        }

        [Fact]
        public async Task Reported_OrdersByOpenCount_AndExcludesDismissed()
        {
            var owner = await UserAsync();
            var a = await ListAsync(owner.Id, "A");
            var b = await ListAsync(owner.Id, "B");
            var c = await ListAsync(owner.Id, "C");
            await ReportAsync(a); await ReportAsync(a); await ReportAsync(a, ListReportReasons.Spam);
            await ReportAsync(b);
            await ReportAsync(c, resolved: true);

            var rows = await ReportedAsync(a, b, c);

            rows.Select(r => r.Id).Should().Equal(a, b);
            rows[0].OpenReportCount.Should().Be(3);
            rows[0].OpenReportsByReason.Should().BeEquivalentTo(new Dictionary<string, int> { ["Offensive"] = 2, ["Spam"] = 1 });
            rows[0].OwnerUserName.Should().Be(owner.UserName);
            rows[0].LatestReportAt.Should().NotBeNull();
        }

        [Fact]
        public async Task Reported_AfterDismissThenNewReport_CountsOnlyNew()
        {
            var owner = await UserAsync();
            var list = await ListAsync(owner.Id);
            await ReportAsync(list);
            await ReportAsync(list);
            var (scope, _, repo) = Open();
            using (scope)
                (await repo.ResolveOpenReportsAsync(list)).Should().Be(2);
            (await ReportedAsync(list)).Should().BeEmpty();

            await ReportAsync(list);

            (await ReportedAsync(list)).Single().OpenReportCount.Should().Be(1);
        }

        [Fact]
        public async Task OpenReports_ForList_ReturnsOnlyOpen_NewestFirst()
        {
            var owner = await UserAsync();
            var list = await ListAsync(owner.Id);
            await ReportAsync(list, resolved: true);
            await ReportAsync(list, ListReportReasons.Spam);
            await ReportAsync(list, ListReportReasons.Other);

            var (scope, _, repo) = Open();
            using (scope)
            {
                var reports = await repo.GetOpenReportsAsync(list);
                reports.Select(r => r.Reason).Should().Equal("Other", "Spam");
                reports.Should().OnlyContain(r => r.ReporterUserName.StartsWith("rpt"));
            }
        }

        [Fact]
        public async Task Lists_VisibilityPrivate_ReturnsOnlyPrivate_AndIncludesDefaults()
        {
            var owner = await UserAsync();
            var pub = await ListAsync(owner.Id, isPublic: true);
            var priv = await ListAsync(owner.Id, isPublic: false);
            var builtIn = await ListAsync(owner.Id, "Want to Play", isPublic: false, isDefault: true);

            var (scope, _, repo) = Open();
            using (scope)
            {
                var page = await repo.GetListsAsync(new AdminListQuery { Search = owner.UserName, Visibility = "private", PageSize = 100 });
                page.Items.Select(i => i.Id).Should().BeEquivalentTo(new[] { priv, builtIn });
                page.Items.Single(i => i.Id == builtIn).IsDefault.Should().BeTrue();
                page.Items.Should().NotContain(i => i.Id == pub);
            }
        }

        [Fact]
        public async Task Lists_Search_MatchesOwnerUserName_NameAndDescription()
        {
            var owner = await UserAsync();
            var list = await ListAsync(owner.Id, "Zyxw unique title " + Guid.NewGuid().ToString("N")[..6]);

            var (scope, _, repo) = Open();
            using (scope)
            {
                (await repo.GetListsAsync(new AdminListQuery { Search = owner.UserName!.ToUpperInvariant() })).Items
                    .Should().ContainSingle(i => i.Id == list);
                (await repo.GetListsAsync(new AdminListQuery { Search = "zyxw UNIQUE", PageSize = 100 })).Items
                    .Should().Contain(i => i.Id == list);
            }
        }

        [Fact]
        public async Task DeleteList_RemovesListAndReports()
        {
            var owner = await UserAsync();
            var list = await ListAsync(owner.Id);
            await ReportAsync(list);

            var (scope, context, repo) = Open();
            using (scope)
            {
                await repo.DeleteListAsync(list);
                (await context.UserLists.AnyAsync(l => l.Id == list)).Should().BeFalse();
                (await context.ListReports.AnyAsync(r => r.UserListId == list)).Should().BeFalse();
                (await repo.GetListWithOwnerAsync(list)).Should().BeNull();
            }
        }

        [Fact]
        public async Task Flagged_ReturnsOnlyFlagged_WithReason_AndClearRemovesIt()
        {
            var owner = await UserAsync();
            var flagged = await ListAsync(owner.Id, "Flagged");
            var clean = await ListAsync(owner.Id, "Clean");

            var (scope, context, repo) = Open();
            using (scope)
            {
                var lists = new UserListRepository(context);
                await lists.SetModerationResultAsync(flagged, "name: hate", DateTime.UtcNow);
                await lists.SetModerationResultAsync(clean, null, DateTime.UtcNow);

                var page = await repo.GetFlaggedListsAsync(1, 100);
                page.Items.Should().Contain(i => i.Id == flagged && i.ModerationFlag == "name: hate");
                page.Items.Should().NotContain(i => i.Id == clean);

                (await repo.ClearModerationFlagAsync(flagged)).Should().BeTrue();
                (await repo.ClearModerationFlagAsync(flagged)).Should().BeFalse();
                (await repo.GetFlaggedListsAsync(1, 100)).Items.Should().NotContain(i => i.Id == flagged);
                (await context.UserLists.AsNoTracking().SingleAsync(l => l.Id == flagged)).ModerationCheckedAt.Should().NotBeNull();
            }
        }

        [Fact]
        public async Task AwaitingModeration_ReturnsOnlyUncheckedLists()
        {
            var owner = await UserAsync();
            var waiting = await ListAsync(owner.Id, "Unchecked");
            var done = await ListAsync(owner.Id, "Checked");

            var (scope, context, _) = Open();
            using (scope)
            {
                var lists = new UserListRepository(context);
                await lists.SetModerationResultAsync(done, null, DateTime.UtcNow);

                var awaiting = await lists.GetListsAwaitingModerationAsync(10_000);
                awaiting.Should().Contain(l => l.Id == waiting);
                awaiting.Should().NotContain(l => l.Id == done);
            }
        }

        [Fact]
        public async Task DeletingReporterAfterRemoveReports_Succeeds()
        {
            var owner = await UserAsync();
            var reporter = await UserAsync("rpt");
            var list = await ListAsync(owner.Id);
            await ReportAsync(list, reporterId: reporter.Id);

            var (scope, _, repo) = Open();
            using (scope)
            {
                await repo.RemoveReportsByUserAsync(reporter.Id);
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var result = await users.DeleteAsync((await users.FindByIdAsync(reporter.Id))!);
                result.Succeeded.Should().BeTrue();
            }
        }

        [Fact]
        public async Task OpenReportCount_CountsLists_NotReports()
        {
            // GetOverviewAsync uses this count; the overview itself can't run on SQLite (DateTimeOffset compare).
            int before;
            var (s1, _, r1) = Open();
            using (s1) before = await r1.CountListsWithOpenReportsAsync();

            var owner = await UserAsync();
            var list = await ListAsync(owner.Id);
            await ReportAsync(list);
            await ReportAsync(list);

            var (s2, _, r2) = Open();
            using (s2) (await r2.CountListsWithOpenReportsAsync()).Should().Be(before + 1);
        }
    }
}
