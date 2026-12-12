using SavePoint.Entities.Lists;

namespace SavePoint.DAL.Repositories.Interfaces
{
    public interface IListReportRepository
    {
        Task<bool> ExistsAsync(Guid listId, string reporterUserId);

        /// <summary>Throws ConflictException when this user already reported this list.</summary>
        Task AddAsync(ListReport report);
    }
}
