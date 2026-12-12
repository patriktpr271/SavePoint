import React, { useState, useEffect } from 'react';
import { ChevronLeft, ChevronRight } from 'lucide-react';
import GameCard from '../GameCard';
import IgdbResults from '../IgdbResults';
import { useIgdbFallback } from '../../hooks/useIgdbFallback';
import { useGameDialog } from '../../contexts/GameDialogContext';
import { GameCardDto } from '../../interfaces/types';
import { GameFilters, GameSearchResponse } from '../../interfaces/videogames/types';

interface GameGridProps {
  onClearFilters?: () => void;
  filters: GameFilters;
}

const GameGrid: React.FC<GameGridProps> = ({ filters, onClearFilters }) => {
  const [games, setGames] = useState<GameCardDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [paginationLoading, setPaginationLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // The search term the shown results (and totalCount) belong to.
  const [resultsSearch, setResultsSearch] = useState<string | undefined>(undefined);
  const [pagination, setPagination] = useState({
    pageNumber: 1,
    pageSize: 24, // More games per page since we have full screen
    totalPages: 1,
    hasNextPage: false,
    hasPreviousPage: false,
    totalCount: 0
  });

  const buildQueryString = (currentFilters: GameFilters, page: number = 1) => {
    const params = new URLSearchParams();
    params.append('pageNumber', page.toString());
    params.append('pageSize', pagination.pageSize.toString());

    if (currentFilters.search) params.append('search', currentFilters.search);
    if (currentFilters.genres && currentFilters.genres.length > 0) {
      currentFilters.genres.forEach(genreId => params.append('genres', genreId));
    }
    if (currentFilters.platforms && currentFilters.platforms.length > 0) {
      currentFilters.platforms.forEach(platformId => params.append('platforms', platformId));
    }
    if (currentFilters.companies && currentFilters.companies.length > 0) {
      currentFilters.companies.forEach(companyId => params.append('companies', companyId));
    }
    if (currentFilters.minRating !== undefined) params.append('minRating', currentFilters.minRating.toString());
    if (currentFilters.maxRating !== undefined) params.append('maxRating', currentFilters.maxRating.toString());
    if (currentFilters.fromYear !== undefined) params.append('fromYear', currentFilters.fromYear.toString());
    if (currentFilters.toYear !== undefined) params.append('toYear', currentFilters.toYear.toString());
    if (currentFilters.sortBy) params.append('sortBy', currentFilters.sortBy);
    if (currentFilters.sortOrder) params.append('sortOrder', currentFilters.sortOrder);

    return params.toString();
  };

  const fetchGames = async (page: number = 1, isInitialLoad: boolean = false) => {
    if (isInitialLoad) {
      setLoading(true);
    } else {
      setPaginationLoading(true);
    }
    setError(null);

    try {
      const queryString = buildQueryString(filters, page);
      const response = await fetch(`/api/game?${queryString}`, {
        method: 'GET',
        headers: {
          'Content-Type': 'application/json',
        },
      });

      if (!response.ok) {
        throw new Error(`HTTP error! status: ${response.status}`);
      }

      const data: GameSearchResponse = await response.json();
      setGames(data.items);
      setResultsSearch(filters.search);
      setPagination({
        pageNumber: data.pageNumber,
        pageSize: data.pageSize,
        totalPages: data.totalPages,
        hasNextPage: data.hasNextPage,
        hasPreviousPage: data.hasPreviousPage,
        totalCount: data.totalCount
      });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to fetch games');
      console.error('Error fetching games:', err);
    } finally {
      if (isInitialLoad) {
        setLoading(false);
      } else {
        setPaginationLoading(false);
      }
    }
  };

  // Refetch when filters change. Keep the current results on screen (dimmed) after the first load.
  useEffect(() => {
    fetchGames(1, games.length === 0);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [filters]);

  const handlePageChange = (page: number) => {
    if (page !== pagination.pageNumber && page >= 1 && page <= pagination.totalPages && !paginationLoading) {
      fetchGames(page, false);
      window.scrollTo({ top: 0, behavior: 'smooth' });
    }
  };

  const pageWindow = (): (number | 'gap')[] => {
    const { pageNumber: current, totalPages: total } = pagination;
    const pages: (number | 'gap')[] = [];
    const start = Math.max(1, current - 1);
    const end = Math.min(total, current + 1);
    if (start > 1) pages.push(1);
    if (start > 2) pages.push('gap');
    for (let i = start; i <= end; i++) pages.push(i);
    if (end < total - 1) pages.push('gap');
    if (end < total) pages.push(total);
    return pages;
  };

  // IGDB results can't honour genre, platform, company, rating or year filters: only plain searches ask.
  const onlySearch =
    !!filters.search &&
    !filters.genres?.length &&
    !filters.platforms?.length &&
    !filters.companies?.length &&
    filters.minRating === undefined &&
    filters.maxRating === undefined &&
    filters.fromYear === undefined &&
    filters.toYear === undefined;
  const igdb = useIgdbFallback(
    filters.search ?? '',
    loading || paginationLoading || error || resultsSearch !== filters.search ? null : pagination.totalCount,
    onlySearch && pagination.pageNumber === 1,
  );
  const dialog = useGameDialog();

  const heading = filters.search ? `Results for “${filters.search}”` : 'All games';

  return (
    <section aria-labelledby="games-heading">
      <div className="mb-6 flex flex-wrap items-end justify-between gap-x-6 gap-y-2">
        <h1 id="games-heading" className="text-2xl font-bold sm:text-3xl">{heading}</h1>
        {!loading && !error && (
          <p className="text-sm text-muted" aria-live="polite">
            {pagination.totalCount.toLocaleString()} {pagination.totalCount === 1 ? 'game' : 'games'}
          </p>
        )}
      </div>

      {loading ? (
        <div className="grid grid-cols-2 gap-x-4 gap-y-8 sm:grid-cols-3 md:grid-cols-4 xl:grid-cols-5 2xl:grid-cols-6" aria-busy="true" aria-label="Loading games">
          {Array.from({ length: 12 }).map((_, i) => (
            <div key={i}>
              <div className="aspect-[3/4] animate-pulse rounded-box bg-base-100" />
              <div className="mt-3 h-3 w-3/4 animate-pulse rounded bg-base-100" />
            </div>
          ))}
        </div>
      ) : error ? (
        <div className="flex flex-col items-start gap-3 border-l-2 border-base-300 py-2 pl-5">
          <p className="font-medium">Games couldn't be loaded.</p>
          <p className="text-sm text-muted">{error}</p>
          <button type="button" className="btn btn-sm" onClick={() => fetchGames(pagination.pageNumber, true)}>
            Try again
          </button>
        </div>
      ) : games.length === 0 ? (
        <div className="flex flex-col items-start gap-3 border-l-2 border-base-300 py-2 pl-5">
          <p className="text-xl font-bold [font-stretch:75%]">No games match these filters</p>
          <p className="text-sm text-muted">Try a shorter search, or loosen the rating and year ranges.</p>
          {onClearFilters && (
            <button type="button" className="btn btn-sm btn-primary" onClick={onClearFilters}>
              Clear all filters
            </button>
          )}
        </div>
      ) : null}

      {!loading && !error && games.length > 0 && (
        <>
          <ul
            className={`grid grid-cols-2 gap-x-4 gap-y-8 transition-opacity sm:grid-cols-3 md:grid-cols-4 xl:grid-cols-5 2xl:grid-cols-6 ${
              paginationLoading ? 'pointer-events-none opacity-50' : ''
            }`}
            aria-busy={paginationLoading}
          >
            {games.map((game) => (
              <li key={game.id}>
                <GameCard game={game} />
              </li>
            ))}
          </ul>

          {pagination.totalPages > 1 && (
            <nav aria-label="Pagination" className="mt-12 flex justify-center">
              <div className="join">
                <button
                  type="button"
                  className="join-item btn btn-sm border-base-300 bg-base-100"
                  onClick={() => handlePageChange(pagination.pageNumber - 1)}
                  disabled={!pagination.hasPreviousPage || paginationLoading}
                  aria-label="Previous page"
                >
                  <ChevronLeft size={16} />
                </button>
                {pageWindow().map((p, i) =>
                  p === 'gap' ? (
                    <span key={`gap-${i}`} className="join-item btn btn-sm btn-disabled border-base-300 bg-base-100" aria-hidden="true">
                      …
                    </span>
                  ) : (
                    <button
                      key={p}
                      type="button"
                      className={`join-item btn btn-sm border-base-300 tabular-nums ${
                        p === pagination.pageNumber ? 'btn-primary' : 'bg-base-100'
                      }`}
                      onClick={() => handlePageChange(p)}
                      aria-current={p === pagination.pageNumber ? 'page' : undefined}
                      aria-label={`Page ${p}`}
                    >
                      {p}
                    </button>
                  )
                )}
                <button
                  type="button"
                  className="join-item btn btn-sm border-base-300 bg-base-100"
                  onClick={() => handlePageChange(pagination.pageNumber + 1)}
                  disabled={!pagination.hasNextPage || paginationLoading}
                  aria-label="Next page"
                >
                  <ChevronRight size={16} />
                </button>
              </div>
            </nav>
          )}
        </>
      )}

      {!loading && !error && (
        <IgdbResults games={igdb.games} loading={igdb.loading} onPicked={(game) => dialog?.openGame(game)} />
      )}
    </section>
  );
};

export default GameGrid;
