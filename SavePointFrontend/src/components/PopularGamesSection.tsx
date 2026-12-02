import React, { useCallback, useEffect, useState } from 'react';
import { ChevronLeft, ChevronRight } from 'lucide-react';
import GameCard from './GameCard';
import { GameCardDto, PagedResult, PopularityType } from '../interfaces/types';

interface PopularGamesSectionProps {
  popularityType: PopularityType;
}

const PAGE_SIZE = 12;
const itemWidth = 'w-[9.5rem] shrink-0 snap-start sm:w-40 lg:w-44';

/** One home-page shelf: a titled, horizontally scrolling row of covers standing on a ledge. */
const PopularGamesSection: React.FC<PopularGamesSectionProps> = ({ popularityType }) => {
  const [games, setGames] = useState<GameCardDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [paging, setPaging] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [page, setPage] = useState({ number: 1, total: 1, count: 0, hasNext: false, hasPrev: false });

  const fetchGames = useCallback(
    async (pageNumber: number, initial: boolean) => {
      if (initial) setLoading(true);
      else setPaging(true);
      setError(null);

      try {
        const response = await fetch(
          `/api/game/popular/${popularityType.id}?pageNumber=${pageNumber}&pageSize=${PAGE_SIZE}`
        );
        if (!response.ok) throw new Error(`The server answered with status ${response.status}.`);

        const data: PagedResult<GameCardDto> = await response.json();
        setGames(data.items);
        setPage({
          number: data.pageNumber,
          total: data.totalPages,
          count: data.totalCount,
          hasNext: data.hasNextPage,
          hasPrev: data.hasPreviousPage,
        });
      } catch (err) {
        setError(err instanceof Error ? err.message : 'The request failed.');
      } finally {
        setLoading(false);
        setPaging(false);
      }
    },
    [popularityType.id]
  );

  useEffect(() => {
    fetchGames(1, true);
  }, [fetchGames]);

  const go = (target: number) => {
    if (target >= 1 && target <= page.total && !paging) fetchGames(target, false);
  };

  const headingId = `shelf-${popularityType.id}`;
  const label = popularityType.name.toLowerCase();

  return (
    <section aria-labelledby={headingId}>
      <div className="mb-5 flex items-end justify-between gap-4">
        <div>
          <h2 id={headingId} className="text-[28px]">{popularityType.name}</h2>
          <p className="mt-1 text-sm text-muted">{popularityType.description}</p>
        </div>

        {!loading && !error && page.total > 1 && (
          <div className="flex shrink-0 items-center gap-1.5">
            <span className="mr-1 hidden text-xs tabular-nums text-muted sm:inline">
              Page {page.number} of {page.total}
            </span>
            <button
              type="button"
              className="btn btn-square btn-sm"
              onClick={() => go(page.number - 1)}
              disabled={!page.hasPrev || paging}
              aria-label={`Previous page of ${label} games`}
            >
              <ChevronLeft size={16} />
            </button>
            <button
              type="button"
              className="btn btn-square btn-sm"
              onClick={() => go(page.number + 1)}
              disabled={!page.hasNext || paging}
              aria-label={`Next page of ${label} games`}
            >
              <ChevronRight size={16} />
            </button>
          </div>
        )}
      </div>

      {loading ? (
        <div className="shelf -mx-4 flex gap-4 overflow-hidden px-4 sm:-mx-6 sm:px-6 lg:-mx-8 lg:px-8" aria-busy="true" aria-label={`Loading ${label} games`}>
          {Array.from({ length: 8 }).map((_, i) => (
            <div key={i} className={itemWidth}>
              <div className="aspect-[3/4] animate-pulse rounded-[3px] bg-base-100" />
              <div className="mt-4 h-3 w-3/4 animate-pulse rounded bg-base-100" />
            </div>
          ))}
        </div>
      ) : error ? (
        <div className="flex flex-col items-start gap-3 border-l-2 border-error/70 py-1 pl-4 sm:flex-row sm:items-center sm:gap-6">
          <p className="text-sm">
            <span className="font-semibold">These games couldn't be loaded.</span>{' '}
            <span className="text-base-content/65">{error} Check that the API is running.</span>
          </p>
          <button type="button" className="btn btn-sm" onClick={() => fetchGames(page.number, true)}>
            Try again
          </button>
        </div>
      ) : games.length === 0 ? (
        <p className="text-sm text-muted">
          Nothing here yet. Games appear once players start visiting and saving them.
        </p>
      ) : (
        <ul
          className={`shelf -mx-4 flex snap-x snap-mandatory scroll-px-4 gap-4 overflow-x-auto px-4 pb-3 pt-1 transition-opacity sm:-mx-6 sm:scroll-px-6 sm:px-6 lg:-mx-8 lg:scroll-px-8 lg:px-8 ${
            paging ? 'opacity-50' : ''
          }`}
          aria-busy={paging}
        >
          {games.map((game) => (
            <li key={game.id} className={itemWidth}>
              <GameCard game={game} onShelf />
            </li>
          ))}
        </ul>
      )}
    </section>
  );
};

export default PopularGamesSection;
