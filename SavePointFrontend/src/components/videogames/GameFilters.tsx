import React, { useState, useEffect, useRef } from 'react';
import { X, Search, ArrowDownWideNarrow, ArrowUpNarrowWide } from 'lucide-react';
import { GameFilters as GameFiltersType, Genre, Platform, Company, FilterOptions } from '../../interfaces/videogames/types';

interface GameFiltersProps {
  filters: GameFiltersType;
  onFiltersChange: (filters: GameFiltersType) => void;
  onClearFilters: () => void;
}

const GameFiltersComponent: React.FC<GameFiltersProps> = ({ filters, onFiltersChange, onClearFilters }) => {
  const [filterOptions, setFilterOptions] = useState<FilterOptions | null>(null);
  const [loading, setLoading] = useState(true);
  const [platformSearch, setPlatformSearch] = useState('');
  const [showPlatformDropdown, setShowPlatformDropdown] = useState(false);
  const [filteredPlatforms, setFilteredPlatforms] = useState<Platform[]>([]);
  const [companySearch, setCompanySearch] = useState('');
  const [showCompanyDropdown, setShowCompanyDropdown] = useState(false);
  const [filteredCompanies, setFilteredCompanies] = useState<Company[]>([]);

  useEffect(() => {
    // Fetch filter options from backend
    const fetchFilterOptions = async () => {
      try {
        setLoading(true);
        // You'll need to implement these endpoints in your backend
        const [genresRes, platformsRes, companiesRes] = await Promise.all([
          fetch('/api/Lookup/genres'),
          fetch('/api/Lookup/platforms'),
          fetch('/api/Lookup/companies')
        ]);

        const genres: Genre[] = await genresRes.json();
        const platforms: Platform[] = await platformsRes.json();
        const companies: Company[] = await companiesRes.json();

        setFilterOptions({
          genres,
          platforms,
          companies,
          minYear: 1980,
          maxYear: new Date().getFullYear()
        });
      } catch (error) {
        console.error('Failed to load filter options:', error);
        // Set default empty options
        setFilterOptions({
          genres: [],
          platforms: [],
          companies: [],
          minYear: 1980,
          maxYear: new Date().getFullYear()
        });
      } finally {
        setLoading(false);
      }
    };

    fetchFilterOptions();
  }, []);

  // Filter platforms based on search
  useEffect(() => {
    if (filterOptions?.platforms && platformSearch) {
      const filtered = filterOptions.platforms.filter(platform => 
        platform.name.toLowerCase().includes(platformSearch.toLowerCase())
      );
      setFilteredPlatforms(filtered);
    } else {
      setFilteredPlatforms([]);
    }
  }, [platformSearch, filterOptions?.platforms]);

  // Filter companies based on search
  useEffect(() => {
    if (filterOptions?.companies && companySearch) {
      const filtered = filterOptions.companies.filter(company => 
        company.name.toLowerCase().includes(companySearch.toLowerCase())
      );
      setFilteredCompanies(filtered);
    } else {
      setFilteredCompanies([]);
    }
  }, [companySearch, filterOptions?.companies]);

  const handleFilterChange = (key: keyof GameFiltersType, value: any) => {
    onFiltersChange({
      ...filters,
      [key]: value
    });
  };

  const toggleGenre = (genreId: string) => {
    const currentGenres = filters.genres || [];
    const newGenres = currentGenres.includes(genreId)
      ? currentGenres.filter(id => id !== genreId)
      : [...currentGenres, genreId];
    handleFilterChange('genres', newGenres);
  };

  const togglePlatform = (platformId: string) => {
    const currentPlatforms = filters.platforms || [];
    const newPlatforms = currentPlatforms.includes(platformId)
      ? currentPlatforms.filter(id => id !== platformId)
      : [...currentPlatforms, platformId];
    handleFilterChange('platforms', newPlatforms);
  };

  const toggleCompany = (companyId: string) => {
    const currentCompanies = filters.companies || [];
    const newCompanies = currentCompanies.includes(companyId)
      ? currentCompanies.filter(id => id !== companyId)
      : [...currentCompanies, companyId];
    handleFilterChange('companies', newCompanies);
  };

  const addPlatform = (platform: Platform) => {
    const currentPlatforms = filters.platforms || [];
    if (!currentPlatforms.includes(platform.id)) {
      handleFilterChange('platforms', [...currentPlatforms, platform.id]);
    }
    setPlatformSearch('');
    setShowPlatformDropdown(false);
  };

  const removePlatform = (platformId: string) => {
    const currentPlatforms = filters.platforms || [];
    handleFilterChange('platforms', currentPlatforms.filter(id => id !== platformId));
  };

  const addCompany = (company: Company) => {
    const currentCompanies = filters.companies || [];
    if (!currentCompanies.includes(company.id)) {
      handleFilterChange('companies', [...currentCompanies, company.id]);
    }
    setCompanySearch('');
    setShowCompanyDropdown(false);
  };

  const removeCompany = (companyId: string) => {
    const currentCompanies = filters.companies || [];
    handleFilterChange('companies', currentCompanies.filter(id => id !== companyId));
  };

  // Debounce the free-text search so the grid doesn't refetch on every keystroke.
  const [searchDraft, setSearchDraft] = useState(filters.search || '');
  const latestFilters = useRef(filters);
  latestFilters.current = filters;

  useEffect(() => {
    setSearchDraft(filters.search || '');
  }, [filters.search]);

  useEffect(() => {
    if (searchDraft === (latestFilters.current.search || '')) return;
    const t = setTimeout(() => onFiltersChange({ ...latestFilters.current, search: searchDraft }), 350);
    return () => clearTimeout(t);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [searchDraft]);

  const sectionTitle = 'mb-2.5 text-sm font-medium text-base-content';

  const Chip: React.FC<{ label: string; tone: string; onRemove: () => void }> = ({ label, tone, onRemove }) => (
    <button
      type="button"
      onClick={onRemove}
      className={`inline-flex items-center gap-1 rounded-[var(--radius-selector)] py-1 pl-2 pr-1.5 text-xs font-medium ${tone}`}
      aria-label={`Remove ${label}`}
    >
      {label}
      <X size={12} aria-hidden="true" />
    </button>
  );

  const renderPicker = <T extends { id: string; name: string }>(opts: {
    id: string;
    title: string;
    all: T[];
    selected: string[];
    query: string;
    setQuery: (v: string) => void;
    open: boolean;
    setOpen: (v: boolean) => void;
    matches: T[];
    add: (item: T) => void;
    remove: (id: string) => void;
    tone: string;
  }) => (
    <fieldset className="border-t border-base-300 pt-5 [&>legend+*]:clear-both">
      <legend className={`${sectionTitle} float-left w-full`}>{opts.title}</legend>
      {opts.selected.length > 0 && (
        <div className="mb-3 flex flex-wrap gap-1.5">
          {opts.selected.map((id) => {
            const item = opts.all.find((x) => x.id === id);
            return item ? <Chip key={id} label={item.name} tone={opts.tone} onRemove={() => opts.remove(id)} /> : null;
          })}
        </div>
      )}
      <div className="relative">
        <label htmlFor={opts.id} className="sr-only">Find {opts.title.toLowerCase()}</label>
        <input
          id={opts.id}
          type="text"
          role="combobox"
          aria-expanded={opts.open && !!opts.query && opts.matches.length > 0}
          aria-controls={`${opts.id}-list`}
          autoComplete="off"
          placeholder={`Find ${opts.title.toLowerCase()}`}
          className="input input-sm w-full"
          value={opts.query}
          onChange={(e) => {
            opts.setQuery(e.target.value);
            opts.setOpen(true);
          }}
          onFocus={() => opts.setOpen(true)}
          onBlur={() => setTimeout(() => opts.setOpen(false), 150)}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && opts.matches[0]) {
              e.preventDefault();
              opts.add(opts.matches[0]);
            }
            if (e.key === 'Escape') opts.setOpen(false);
          }}
        />
        {opts.open && opts.query && opts.matches.length > 0 && (
          <ul
            id={`${opts.id}-list`}
            role="listbox"
            className="absolute z-50 mt-1 max-h-52 w-full overflow-y-auto rounded-field border border-base-300 bg-base-100 p-1 shadow-xl"
          >
            {opts.matches.slice(0, 10).map((item) => (
              <li key={item.id} role="option" aria-selected={false}>
                <button
                  type="button"
                  className="w-full rounded-[calc(var(--radius-field)-2px)] px-2.5 py-1.5 text-left text-sm hover:bg-base-300 focus-visible:bg-base-300"
                  onMouseDown={(e) => e.preventDefault()}
                  onClick={() => opts.add(item)}
                >
                  {item.name}
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
    </fieldset>
  );

  return (
    <aside
      aria-label="Filters"
      className="flex h-full min-h-full w-80 max-w-[85vw] flex-col border-r border-base-300 bg-base-200 lg:w-72 lg:max-w-none"
    >
      <div className="flex items-center justify-between border-b border-base-300 px-5 py-4">
        <h2 className="text-base font-bold">Filters</h2>
        <div className="flex items-center gap-1">
          <button type="button" className="btn btn-ghost btn-xs" onClick={onClearFilters}>
            Clear all
          </button>
          <label htmlFor="filters-drawer" className="btn btn-ghost btn-square btn-xs lg:hidden" aria-label="Close filters">
            <X size={16} />
          </label>
        </div>
      </div>

      <div className="flex-1 space-y-5 overflow-y-auto px-5 py-5">
        <div>
          <label htmlFor="filter-search" className={`${sectionTitle} block`}>Title</label>
          <label className="input input-sm w-full">
            <Search size={14} className="text-subtle" aria-hidden="true" />
            <input
              id="filter-search"
              type="search"
              placeholder="Search by name"
              value={searchDraft}
              onChange={(e) => setSearchDraft(e.target.value)}
            />
          </label>
        </div>

        <div>
          <label htmlFor="filter-sort" className={`${sectionTitle} block`}>Sort by</label>
          <div className="flex gap-2">
            <select
              id="filter-sort"
              className="select select-sm flex-1"
              value={filters.sortBy || 'popularity'}
              onChange={(e) =>
                // Name reads naturally A to Z; everything else is most useful highest first.
                onFiltersChange({
                  ...filters,
                  sortBy: e.target.value as GameFiltersType['sortBy'],
                  sortOrder: e.target.value === 'name' ? 'asc' : 'desc',
                })
              }
            >
              <option value="popularity">Popularity</option>
              <option value="rating">Rating</option>
              <option value="releaseDate">Release date</option>
              <option value="name">Name</option>
            </select>
            <button
              type="button"
              className="btn btn-sm btn-square border-base-300 bg-base-100"
              onClick={() => handleFilterChange('sortOrder', filters.sortOrder === 'desc' ? 'asc' : 'desc')}
              aria-label={filters.sortOrder === 'desc' ? 'Sorted descending, switch to ascending' : 'Sorted ascending, switch to descending'}
              title={filters.sortOrder === 'desc' ? 'Descending' : 'Ascending'}
            >
              {filters.sortOrder === 'desc' ? <ArrowDownWideNarrow size={16} /> : <ArrowUpNarrowWide size={16} />}
            </button>
          </div>
        </div>

        <fieldset className="border-t border-base-300 pt-5 [&>legend+*]:clear-both">
          <legend className={`${sectionTitle} float-left w-full`}>Rating (0–10)</legend>
          <div className="flex items-center gap-2">
            <input
              type="number"
              aria-label="Minimum rating"
              placeholder="Min"
              min="0"
              max="10"
              step="0.1"
              className="input input-sm flex-1"
              value={filters.minRating ?? ''}
              onChange={(e) => handleFilterChange('minRating', e.target.value ? parseFloat(e.target.value) : undefined)}
            />
            <span className="text-base-content/40" aria-hidden="true">to</span>
            <input
              type="number"
              aria-label="Maximum rating"
              placeholder="Max"
              min="0"
              max="10"
              step="0.1"
              className="input input-sm flex-1"
              value={filters.maxRating ?? ''}
              onChange={(e) => handleFilterChange('maxRating', e.target.value ? parseFloat(e.target.value) : undefined)}
            />
          </div>
        </fieldset>

        <fieldset className="border-t border-base-300 pt-5 [&>legend+*]:clear-both">
          <legend className={`${sectionTitle} float-left w-full`}>Release year</legend>
          <div className="flex items-center gap-2">
            <input
              type="number"
              aria-label="Released from year"
              placeholder={String(filterOptions?.minYear ?? 1980)}
              min={filterOptions?.minYear}
              max={filterOptions?.maxYear}
              className="input input-sm flex-1"
              value={filters.fromYear ?? ''}
              onChange={(e) => handleFilterChange('fromYear', e.target.value ? parseInt(e.target.value) : undefined)}
            />
            <span className="text-base-content/40" aria-hidden="true">to</span>
            <input
              type="number"
              aria-label="Released up to year"
              placeholder={String(filterOptions?.maxYear ?? new Date().getFullYear())}
              min={filterOptions?.minYear}
              max={filterOptions?.maxYear}
              className="input input-sm flex-1"
              value={filters.toYear ?? ''}
              onChange={(e) => handleFilterChange('toYear', e.target.value ? parseInt(e.target.value) : undefined)}
            />
          </div>
        </fieldset>

        {loading ? (
          <div className="flex justify-center py-6">
            <span className="loading loading-spinner loading-sm text-subtle" aria-label="Loading filter options" />
          </div>
        ) : (
          <>
            {filterOptions && filterOptions.genres.length > 0 && (
              <fieldset className="border-t border-base-300 pt-5 [&>legend+*]:clear-both">
                <legend className={`${sectionTitle} float-left w-full`}>Genres</legend>
                <div className="flex flex-wrap gap-1.5">
                  {filterOptions.genres.map((genre) => {
                    const on = filters.genres?.includes(genre.id) ?? false;
                    return (
                      <button
                        key={genre.id}
                        type="button"
                        aria-pressed={on}
                        onClick={() => toggleGenre(genre.id)}
                        className={`rounded-[var(--radius-selector)] border px-2 py-1 text-xs font-medium transition-colors ${
                          on
                            ? 'border-primary bg-primary text-primary-content'
                            : 'border-base-300 text-base-content/75 hover:border-base-content/40 hover:text-base-content'
                        }`}
                      >
                        {genre.name}
                      </button>
                    );
                  })}
                </div>
              </fieldset>
            )}

            {filterOptions && filterOptions.platforms.length > 0 &&
              renderPicker({
                id: 'filter-platforms',
                title: 'Platforms',
                all: filterOptions.platforms,
                selected: filters.platforms || [],
                query: platformSearch,
                setQuery: setPlatformSearch,
                open: showPlatformDropdown,
                setOpen: setShowPlatformDropdown,
                matches: filteredPlatforms.filter((p) => !(filters.platforms || []).includes(p.id)),
                add: addPlatform,
                remove: removePlatform,
                tone: 'bg-secondary/15 text-secondary',
              })}

            {filterOptions && filterOptions.companies.length > 0 &&
              renderPicker({
                id: 'filter-companies',
                title: 'Companies',
                all: filterOptions.companies,
                selected: filters.companies || [],
                query: companySearch,
                setQuery: setCompanySearch,
                open: showCompanyDropdown,
                setOpen: setShowCompanyDropdown,
                matches: filteredCompanies.filter((c) => !(filters.companies || []).includes(c.id)),
                add: addCompany,
                remove: removeCompany,
                tone: 'bg-accent/15 text-accent',
              })}
          </>
        )}
      </div>
    </aside>
  );
};

export default GameFiltersComponent;
