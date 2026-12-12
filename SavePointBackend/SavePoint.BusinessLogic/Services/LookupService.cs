using SavePoint.BusinessLogic.Mappings;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Lookups;
using SavePoint.DAL.Repositories.Interfaces;

namespace SavePoint.BusinessLogic.Services
{
    public class LookupService : ILookupService
    {
        private readonly IGenreRepository _genreRepository;
        private readonly IPlatfromRepository _platformRepository;
        private readonly ICompanyRepository _companyRepository;

        public LookupService(
            IGenreRepository genreRepository,
            IPlatfromRepository platformRepository,
            ICompanyRepository companyRepository)
        {
            _genreRepository = genreRepository;
            _platformRepository = platformRepository;
            _companyRepository = companyRepository;
        }

        public async Task<List<GenreDto>> GetGenresAsync()
        {
            var genres = await _genreRepository.GetAllAsync();
            return genres.OrderBy(g => g.Name).Select(x => x.ToDto()).ToList();
        }

        public async Task<List<PlatformDto>> GetPlatformsAsync()
        {
            var platforms = await _platformRepository.GetAllAsync();
            return platforms.OrderBy(p => p.Name).Select(x => x.ToDto()).ToList();
        }

        public async Task<List<CompanyDto>> GetCompaniesAsync()
        {
            var companies = await _companyRepository.GetAllAsync();
            return companies.OrderBy(c => c.Name).Select(x => x.ToDto()).ToList();
        }
    }
}