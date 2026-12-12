import React, { useState } from 'react';
import { Bookmark, BookmarkCheck, Check, Play } from 'lucide-react';
import GameDetailsModal from './GameDetailsModal';
import { GameCardDto } from '../interfaces/types';
import { coverSrc, formatRating, handleCoverError, ratingTone, releaseYear } from '../lib/games';
import { useGameDialog } from '../contexts/GameDialogContext';
import { useTracking } from '../contexts/TrackingContext';

interface GameCardProps {
  game: GameCardDto;
  /** Draw the shelf ledge under the cover (home page rows). */
  onShelf?: boolean;
  /** Steam app id to start with a Play button on the cover (Steam library page). */
  playAppId?: number;
  /** Replaces the release year under the title (e.g. playtime). */
  detail?: string;
}

const GameCard: React.FC<GameCardProps> = ({ game, onShelf = false, playAppId, detail }) => {
  const dialog = useGameDialog();
  const { statusOf, setStatus } = useTracking();
  // Fallback for when the card is used outside the app's dialog provider.
  const [localOpen, setLocalOpen] = useState(false);

  const rating = formatRating(game.rating);
  const year = releaseYear(game.releaseDate);
  const status = statusOf(game.id);

  const open = () => (dialog ? dialog.openGame(game) : setLocalOpen(true));

  return (
    <div className="group relative">
      <button
        type="button"
        className="block w-full cursor-pointer text-left focus-visible:outline-none"
        onClick={open}
        aria-label={`${game.name}, ${year}, ${rating === 'N/A' ? 'not rated' : `rated ${rating} out of 10`}${
          status === 'want' ? ', in your Want to play list' : status === 'finished' ? ', finished' : ''
        }${game.isAdult ? ', adult content' : ''}`}
      >
        <div className="relative">
          <div className="relative aspect-[3/4] overflow-hidden rounded-[3px] bg-base-300 ring-1 ring-black/10 transition-transform duration-150 group-hover:-translate-y-0.5 group-focus-visible:outline-2 group-focus-visible:outline-offset-2 group-focus-visible:outline-info">
            <img
              src={coverSrc(game.coverUrl)}
              alt={game.name}
              loading="lazy"
              className="h-full w-full object-cover"
              onError={handleCoverError}
            />
            {game.isAdult && (
              <span className="absolute right-0 top-0 bg-error px-1.5 py-0.5 text-[11px] font-semibold text-error-content" title="Adult content">
                18+
              </span>
            )}
            {status === 'finished' && (
              <span className="absolute bottom-0 left-0 flex items-center gap-1 bg-accent px-1.5 py-0.5 text-[11px] font-semibold text-accent-content" aria-hidden="true">
                <Check size={12} strokeWidth={3} /> Finished
              </span>
            )}
          </div>
          {onShelf && (
            <span
              aria-hidden="true"
              className="pointer-events-none absolute -inset-x-2 -bottom-[7px] h-[7px] bg-ledge shadow-[0_10px_12px_-8px_var(--ledge-shadow)]"
            />
          )}
        </div>

        <div className={`flex items-start justify-between gap-2 ${onShelf ? 'mt-4' : 'mt-2.5'}`}>
          <span className="line-clamp-2 text-sm font-semibold leading-snug" title={game.name}>
            {game.name}
          </span>
          <span className={`score shrink-0 rounded-[3px] px-1.5 py-px text-[13px] leading-5 ${ratingTone(game.rating)}`}>
            {rating}
          </span>
        </div>
        <span className="mt-0.5 block text-xs text-muted">{detail ?? year}</span>
      </button>

      {playAppId ? (
        // Starts the game in the Steam app on this computer; the browser asks once whether to open Steam.
        <a
          href={`steam://rungameid/${playAppId}`}
          className="btn btn-primary btn-xs absolute left-1.5 top-1.5 h-8 gap-1 px-2.5 shadow-md"
          aria-label={`Play ${game.name} on Steam`}
          title="Opens the Steam app on this computer"
        >
          <Play size={13} fill="currentColor" aria-hidden="true" /> Play
        </a>
      ) : null}

      {status !== 'finished' && (
        <button
          type="button"
          onClick={() => setStatus(game, status === 'want' ? null : 'want')}
          className={`absolute right-1.5 top-1.5 grid size-8 place-items-center rounded-[var(--radius-field)] shadow-md transition-opacity focus-visible:opacity-100 ${
            status === 'want'
              ? 'bg-secondary text-secondary-content opacity-100'
              : 'bg-base-100/95 text-base-content opacity-0 group-hover:opacity-100 [@media(hover:none)]:opacity-100'
          }`}
          aria-label={status === 'want' ? `Remove ${game.name} from Want to play` : `Add ${game.name} to Want to play`}
          aria-pressed={status === 'want'}
          title={status === 'want' ? 'In Want to play' : 'Want to play'}
        >
          {status === 'want' ? <BookmarkCheck size={16} /> : <Bookmark size={16} />}
        </button>
      )}

      {!dialog && <GameDetailsModal game={game} isOpen={localOpen} onClose={() => setLocalOpen(false)} />}
    </div>
  );
};

export default GameCard;
