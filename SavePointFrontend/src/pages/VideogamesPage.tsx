import React, { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { SlidersHorizontal } from 'lucide-react';
import GameFiltersComponent from '../components/videogames/GameFilters';
import GameGrid from '../components/videogames/GameGrid';
import { GameFilters as GameFiltersType } from '../interfaces/videogames/types';

const emptyFilters = (search = ''): GameFiltersType => ({
  search,
  genres: [],
  platforms: [],
  sortBy: 'popularity',
  sortOrder: 'desc',
});

const countActive = (f: GameFiltersType) =>
  (f.search ? 1 : 0) +
  (f.genres?.length ?? 0) +
  (f.platforms?.length ?? 0) +
  (f.companies?.length ?? 0) +
  (f.minRating !== undefined ? 1 : 0) +
  (f.maxRating !== undefined ? 1 : 0) +
  (f.fromYear !== undefined ? 1 : 0) +
  (f.toYear !== undefined ? 1 : 0);

const VideogamesPage: React.FC = () => {
  const [searchParams, setSearchParams] = useSearchParams();
  const urlSearch = searchParams.get('search') ?? '';
  const [filters, setFilters] = useState<GameFiltersType>(() => emptyFilters(urlSearch));

  // A search submitted from the header updates the URL; reflect it in the filters.
  useEffect(() => {
    setFilters((prev) => (prev.search === urlSearch ? prev : { ...prev, search: urlSearch }));
  }, [urlSearch]);

  const handleFiltersChange = (next: GameFiltersType) => {
    setFilters(next);
    if ((next.search ?? '') !== urlSearch) {
      setSearchParams(next.search ? { search: next.search } : {}, { replace: true });
    }
  };

  const handleClearFilters = () => {
    setFilters(emptyFilters());
    setSearchParams({}, { replace: true });
  };

  const active = countActive(filters);

  return (
    <div className="drawer mx-auto max-w-[1440px] lg:drawer-open">
      <input id="filters-drawer" type="checkbox" className="drawer-toggle" aria-label="Show filters" />

      <div className="drawer-content min-w-0 px-4 py-6 sm:px-6 sm:py-8 lg:px-8">
        <label htmlFor="filters-drawer" className="btn btn-sm mb-5 gap-2 border-base-300 bg-base-100 lg:hidden">
          <SlidersHorizontal size={16} aria-hidden="true" />
          Filters
          {active > 0 && <span className="badge badge-primary badge-sm">{active}</span>}
        </label>
        <GameGrid filters={filters} onClearFilters={active > 0 ? handleClearFilters : undefined} />
      </div>

      <div className="drawer-side z-[60] lg:sticky lg:top-16 lg:z-auto lg:h-[calc(100dvh-4rem)]">
        <label htmlFor="filters-drawer" aria-label="Close filters" className="drawer-overlay" />
        <GameFiltersComponent
          filters={filters}
          onFiltersChange={handleFiltersChange}
          onClearFilters={handleClearFilters}
        />
      </div>
    </div>
  );
};

export default VideogamesPage;
