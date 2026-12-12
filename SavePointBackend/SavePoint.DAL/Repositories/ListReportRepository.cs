using Microsoft.EntityFrameworkCore;
using SavePoint.Common.Exceptions;
using SavePoint.DAL.Contexts;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Lists;

namespace SavePoint.DAL.Repositories
{
    public class ListReportRepository : IListReportRepository
    {
        private readonly ApplicationDbContext _context;

        public ListReportRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public Task<bool> ExistsAsync(Guid listId, string reporterUserId) =>
            _context.ListReports.AnyAsync(r => r.UserListId == listId && r.ReporterUserId == reporterUserId);

        public async Task AddAsync(ListReport report)
        {
            _context.ListReports.Add(report);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Two quick submissions race past the service's ExistsAsync check;
                // the unique index on (UserListId, ReporterUserId) is the real guard.
                _context.Entry(report).State = EntityState.Detached;
                if (await ExistsAsync(report.UserListId, report.ReporterUserId))
                    throw new ConflictException("You've already reported this list.");
                throw;
            }
        }
    }
}
