import React, { useId, useState } from 'react';
import { GameCardDto } from '../interfaces/types';
import { IgdbSearchHit, importIgdbGame, toGameCard } from '../lib/igdbFallback';
import { coverSrc, handleCoverError } from '../lib/games';

interface IgdbResultsProps {
  games: IgdbSearchHit[];
  loading: boolean;
  /** Called with the game once it is in SavePoint. */
  onPicked: (game: GameCardDto) => void;
  /** Spacing above the section. */
  className?: string;
}

/**
 * IGDB games that aren't in SavePoint yet, shown under a search that found few games.
 * Picking one imports it first. Rows, not game cards, so they don't pass for catalogue games.
 */
const IgdbResults: React.FC<IgdbResultsProps> = ({ games, loading, onPicked, className = 'mt-10' }) => {
  const headingId = useId();
  const [importing, setImporting] = useState<number | null>(null);
  const [failed, setFailed] = useState<number | null>(null);

  if (games.length === 0) {
    return loading ? <p className={`${className} text-sm text-muted`} aria-live="polite">Searching IGDB…</p> : null;
  }

  const pick = async (game: IgdbSearchHit) => {
    setImporting(game.igdbId);
    setFailed(null);
    try {
      const id = await importIgdbGame(game.igdbId);
      onPicked(toGameCard(game, id));
    } catch {
      setFailed(game.igdbId);
    } finally {
      setImporting(null);
    }
  };

  return (
    <section aria-labelledby={headingId} className={className}>
      <h2 id={headingId} className="text-xl font-bold [font-stretch:75%]">Not in SavePoint yet</h2>
      <p className="mt-1 text-sm text-muted">From IGDB. Picking one adds it to SavePoint.</p>
      <ul className="mt-4 divide-y divide-base-300 border-y border-base-300">
        {games.map((game) => (
          <li key={game.igdbId}>
            <button
              type="button"
              className="flex w-full items-center gap-3 px-1 py-2.5 text-left transition-colors hover:bg-base-200 disabled:cursor-default disabled:opacity-60 disabled:hover:bg-transparent"
              disabled={importing !== null}
              onClick={() => pick(game)}
            >
              <img
                src={coverSrc(game.coverUrl)}
                alt=""
                onError={handleCoverError}
                className="h-16 w-12 shrink-0 rounded-[6px] bg-base-300 object-cover"
              />
              <span className="min-w-0 flex-1">
                <span className="block truncate font-medium">{game.name}</span>
                {failed === game.igdbId ? (
                  <span className="block text-sm text-error" role="alert">Couldn't add this game. Try again.</span>
                ) : importing === game.igdbId ? (
                  <span className="loading loading-spinner loading-xs mt-1 text-subtle" aria-label="Adding" />
                ) : (
                  <span className="block text-sm text-muted tabular-nums">{game.releaseYear ?? ''}</span>
                )}
              </span>
            </button>
          </li>
        ))}
      </ul>
    </section>
  );
};

export default IgdbResults;
