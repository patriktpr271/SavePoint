import React, { useEffect, useState } from 'react';
import { GameCardDto, TopGamesSnapshotDto } from '../interfaces/types';
import { topGamesService } from '../services/topGamesService';
import GameCard from './GameCard';

const formatRelative = (iso: string): string => {
  const diffMs = Date.now() - new Date(iso).getTime();
  const diffMin = Math.floor(diffMs / 60000);
  if (diffMin < 1) return 'just now';
  if (diffMin < 60) return `${diffMin} min ago`;
  const diffH = Math.floor(diffMin / 60);
  if (diffH < 24) return `${diffH} hr ago`;
  return `${Math.floor(diffH / 24)} d ago`;
};

/**
 * The top-5 ranking written on a schedule by the top-games-snapshot Lambda.
 * Renders nothing when the snapshot endpoint isn't configured for this build.
 */
const TopGamesSnapshot: React.FC = () => {
  const [snapshot, setSnapshot] = useState<TopGamesSnapshotDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    if (!topGamesService.isConfigured()) {
      setLoading(false);
      return;
    }

    let cancelled = false;
    topGamesService
      .getLatest()
      .then((data) => {
        if (!cancelled) {
          setSnapshot(data);
          setLoading(false);
        }
      })
      .catch((e: Error) => {
        if (!cancelled) {
          setError(e.message);
          setLoading(false);
        }
      });
    return () => {
      cancelled = true;
    };
  }, []);

  if (!topGamesService.isConfigured()) return null;

  const items: GameCardDto[] = snapshot?.data.items ?? [];

  return (
    <section aria-labelledby="top-five-title">
      <div className="mb-5 flex items-end justify-between gap-4">
        <div>
          <h2 id="top-five-title" className="text-[28px]">Top 5 this week</h2>
          <p className="mt-1 text-sm text-muted">Ranked by popularity across SavePoint.</p>
        </div>
        {snapshot && (
          <span className="shrink-0 text-xs text-muted" title={`Source: ${snapshot.source}`}>
            Updated {formatRelative(snapshot.generatedAt)}
          </span>
        )}
      </div>

      {loading ? (
        <div className="h-64 animate-pulse rounded-[var(--radius-box)] bg-base-100" aria-busy="true" aria-label="Loading the top 5" />
      ) : error || !snapshot ? (
        <p className="text-sm text-muted">The ranking couldn't be loaded{error ? `: ${error}` : '.'}</p>
      ) : items.length === 0 ? (
        <p className="text-sm text-muted">No ranking yet. It's generated automatically once games start getting visits.</p>
      ) : (
        <ol className="shelf -mx-4 flex snap-x scroll-px-4 gap-3 overflow-x-auto px-4 pb-3 sm:-mx-6 sm:scroll-px-6 sm:px-6 lg:mx-0 lg:grid lg:grid-cols-5 lg:gap-5 lg:overflow-visible lg:px-0">
          {items.slice(0, 5).map((game, idx) => (
            <li key={game.id} className="flex w-60 shrink-0 snap-start items-start gap-2 lg:w-auto">
              <span className="score w-9 shrink-0 text-right text-5xl leading-[0.85] text-subtle" aria-label={`Number ${idx + 1}`}>
                {idx + 1}
              </span>
              <div className="min-w-0 flex-1">
                <GameCard game={game} />
              </div>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
};

export default TopGamesSnapshot;
