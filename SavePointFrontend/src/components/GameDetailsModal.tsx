import React, { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { Bookmark, BookmarkCheck, Check, ListPlus, Link2 } from 'lucide-react';
import { GameCardDto, GameDetailDto, UserListDto } from '../interfaces/types';
import ReviewList from './ReviewList';
import Modal from './ui/Modal';
import { coverSrc, formatLongDate, formatRating, handleCoverError, ratingText, releaseYear } from '../lib/games';
import { useTracking } from '../contexts/TrackingContext';
import { useAuth } from '../contexts/AuthContext';
import { requestSignIn } from '../lib/signInPrompt';
import PlayOnSteamButton from './PlayOnSteamButton';
import SteamStatsSection from './SteamStatsSection';
import PsnTrophiesSection from './PsnTrophiesSection';
import AdultGameNotice from './AdultGameNotice';
import { loadGameDetails } from '../lib/adultContent';

interface GameDetailsModalProps {
  game: GameCardDto;
  isOpen: boolean;
  onClose: () => void;
}

/** "Add to list" menu: the user's own (non-default) lists. */
const AddToList: React.FC<{ game: GameCardDto }> = ({ game }) => {
  const { user } = useAuth();
  const { addToList } = useTracking();
  const [open, setOpen] = useState(false);
  const [lists, setLists] = useState<UserListDto[] | null>(null);
  const [added, setAdded] = useState<Set<string>>(new Set());
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return;
    const onDown = (e: MouseEvent) => {
      if (!ref.current?.contains(e.target as Node)) setOpen(false);
    };
    document.addEventListener('mousedown', onDown);
    return () => document.removeEventListener('mousedown', onDown);
  }, [open]);

  const toggle = async () => {
    if (!user) {
      requestSignIn();
      return;
    }
    const next = !open;
    setOpen(next);
    if (next && lists === null) {
      try {
        const res = await fetch('/api/List/my', { credentials: 'include' });
        const all: UserListDto[] = res.ok ? await res.json() : [];
        setLists(all.filter((l) => !l.isDefault));
      } catch {
        setLists([]);
      }
    }
  };

  return (
    <div ref={ref} className="relative">
      <button type="button" className="btn btn-sm h-9" onClick={toggle} aria-expanded={open} aria-haspopup="true">
        <ListPlus size={16} aria-hidden="true" /> Add to list
      </button>
      {open && (
        <div
          className="absolute left-0 top-full z-20 mt-1.5 w-64 rounded-[var(--radius-box)] border border-base-300 bg-base-100 p-1.5 shadow-xl"
          onKeyDown={(e) => e.key === 'Escape' && (e.stopPropagation(), setOpen(false))}
        >
          {lists === null ? (
            <p className="px-2.5 py-2 text-sm text-muted">Loading your lists…</p>
          ) : lists.length === 0 ? (
            <div className="px-2.5 py-2 text-sm">
              <p className="text-base-content/70">You don't have any lists of your own yet.</p>
              <Link to="/lists" className="mt-2 inline-block font-medium underline underline-offset-2">
                Create a list
              </Link>
            </div>
          ) : (
            <ul className="max-h-64 overflow-y-auto">
              {lists.map((list) => (
                <li key={list.id}>
                  <button
                    type="button"
                    disabled={added.has(list.id)}
                    className="flex w-full items-center justify-between gap-2 rounded-[var(--radius-field)] px-2.5 py-2 text-left text-sm hover:bg-base-200 focus-visible:bg-base-200 disabled:text-muted"
                    onClick={async () => {
                      if (await addToList(list.id, list.name, game)) setAdded((s) => new Set(s).add(list.id));
                    }}
                  >
                    <span className="truncate">{list.name}</span>
                    {added.has(list.id) && <Check size={14} aria-label="Added" />}
                  </button>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </div>
  );
};

const GameDetailsModal: React.FC<GameDetailsModalProps> = ({ game, isOpen, onClose }) => {
  const { user } = useAuth();
  const [gameDetails, setGameDetails] = useState<GameDetailDto | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);
  // Set when the game is adult and the viewer hasn't turned adult games on: the dialog shows a notice instead.
  const [adultHidden, setAdultHidden] = useState<{ signedIn: boolean } | null>(null);
  const { statusOf, setStatus } = useTracking();

  const fetchGameDetails = async (gameId: string, showAdult = false) => {
    setLoading(true);
    setError(null);
    const result = await loadGameDetails(gameId, showAdult);
    if (result.kind === 'ok') {
      setGameDetails(result.game);
      setAdultHidden(null);
    } else if (result.kind === 'adult') {
      setGameDetails(null);
      setAdultHidden({ signedIn: result.signedIn });
    } else {
      setError(result.message);
    }
    setLoading(false);
  };

  // Loads again after signing in or changing the adult games setting.
  useEffect(() => {
    if (isOpen && game.id) fetchGameDetails(game.id);
  }, [isOpen, game.id, user?.id, user?.showAdultGames]);

  const details: GameDetailDto = gameDetails ?? ({
    ...game,
    reviewCount: 0,
    averageUserRating: 0,
    genres: [],
    platforms: [],
    companies: [],
  } as GameDetailDto);

  const status = statusOf(game.id);
  const titleId = `game-title-${game.id}`;
  const developers = details.companies?.filter((c) => /develop/i.test(c.role)) ?? [];
  const publishers = details.companies?.filter((c) => /publish/i.test(c.role)) ?? [];
  const nameKnown = Boolean(details.name);

  const copyLink = async () => {
    const url = new URL(window.location.href);
    url.searchParams.set('game', game.id);
    try {
      await navigator.clipboard.writeText(url.toString());
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch {
      /* clipboard blocked: nothing to do */
    }
  };

  if (adultHidden) {
    return (
      <Modal open={isOpen} onClose={onClose} labelledBy={titleId} className="max-w-xl" testId="game-details-modal">
        <AdultGameNotice titleId={titleId} signedIn={adultHidden.signedIn} onShowAnyway={() => fetchGameDetails(game.id, true)} />
      </Modal>
    );
  }

  return (
    <Modal open={isOpen} onClose={onClose} labelledBy={titleId} className="max-w-4xl" testId="game-details-modal">
      <div className="grid gap-6 p-5 pt-12 sm:grid-cols-[180px_1fr] sm:gap-8 sm:p-8">
        <img
          src={coverSrc(details.coverUrl)}
          alt={details.name}
          onError={handleCoverError}
          className="aspect-[3/4] w-32 rounded-[3px] bg-base-300 object-cover shadow-[0_10px_24px_-10px_rgb(0_0_0/0.6)] ring-1 ring-black/10 sm:w-full"
        />

        <div className="min-w-0">
          {nameKnown ? (
            <h2 id={titleId} className="pr-8 text-4xl sm:text-5xl">{details.name}</h2>
          ) : (
            <h2 id={titleId} className="h-10 w-2/3 animate-pulse rounded bg-base-300">
              <span className="sr-only">Loading game</span>
            </h2>
          )}
          <p className={`mt-2 text-base-content/65 ${nameKnown ? "" : "invisible"}`}>
            {details.isAdult && (
              <span className="mr-2 rounded-[3px] bg-error px-1.5 py-0.5 text-xs font-semibold text-error-content">18+</span>
            )}
            {releaseYear(details.releaseDate)}
            {developers.length > 0 && <>, by {developers.map((c) => c.name).join(' and ')}</>}
          </p>

          {/* Tracking: the main thing people come here to do */}
          <div className="mt-6 flex flex-wrap items-center gap-2">
            {details.steamAppId ? <PlayOnSteamButton appId={details.steamAppId} gameName={details.name} /> : null}
            <button
              type="button"
              aria-pressed={status === 'want'}
              className={`btn btn-sm h-9 ${status === 'want' ? 'btn-secondary' : ''}`}
              onClick={() => setStatus(details, status === 'want' ? null : 'want')}
            >
              {status === 'want' ? <BookmarkCheck size={16} aria-hidden="true" /> : <Bookmark size={16} aria-hidden="true" />}
              {status === 'want' ? 'In Want to play' : 'Want to play'}
            </button>
            <button
              type="button"
              aria-pressed={status === 'finished'}
              className={`btn btn-sm h-9 ${status === 'finished' ? 'btn-accent' : ''}`}
              onClick={() => setStatus(details, status === 'finished' ? null : 'finished')}
            >
              <Check size={16} aria-hidden="true" />
              {status === 'finished' ? 'Finished' : 'Mark as finished'}
            </button>
            <AddToList game={details} />
            <button type="button" className="btn btn-ghost btn-sm h-9" onClick={copyLink} aria-live="polite">
              <Link2 size={16} aria-hidden="true" /> {copied ? 'Link copied' : 'Copy link'}
            </button>
          </div>

          {/* Scores */}
          <dl className={`mt-7 flex flex-wrap gap-x-10 gap-y-4 ${gameDetails || game.name ? "" : "invisible"}`} aria-hidden={!(gameDetails || game.name)}>
            <div>
              <dt className="text-sm text-muted">IGDB rating</dt>
              <dd className={`score text-5xl leading-none ${ratingText(details.rating)}`}>
                {formatRating(details.rating)}
                {details.rating ? <span className="ml-1 text-lg font-semibold text-subtle">/10</span> : null}
              </dd>
            </div>
            <div>
              <dt className="text-sm text-muted">SavePoint players</dt>
              <dd className="score text-5xl leading-none">
                {details.reviewCount > 0 ? details.averageUserRating.toFixed(1) : '–'}
                <span className="ml-2 text-sm font-medium text-muted [font-stretch:100%]">
                  {details.reviewCount > 0
                    ? `${details.reviewCount} ${details.reviewCount === 1 ? 'review' : 'reviews'}`
                    : 'No reviews yet'}
                </span>
              </dd>
            </div>
          </dl>
        </div>
      </div>

      <div className="border-t border-base-300 px-5 pb-8 pt-7 sm:px-8">
        {loading && !gameDetails ? (
          <div className="flex justify-center py-8">
            <span className="loading loading-spinner loading-md" aria-label="Loading game details" />
          </div>
        ) : error ? (
          <div className="flex flex-col items-start gap-3 border-l-2 border-error/70 py-1 pl-4">
            <p className="font-medium">The full details for this game couldn't be loaded.</p>
            <p className="text-sm text-muted">{error}</p>
            <button type="button" className="btn btn-sm" onClick={() => fetchGameDetails(game.id)}>
              Try again
            </button>
          </div>
        ) : (
          <div className="grid gap-8 md:grid-cols-[1fr_240px] md:gap-12">
            <div>
              <h3 className="sr-only">About this game</h3>
              {details.summary ? (
                <p className="max-w-[65ch] text-[15px] leading-relaxed text-base-content/85">{details.summary}</p>
              ) : (
                <p className="text-muted">No summary available for this game yet.</p>
              )}
            </div>

            <dl className="space-y-4 text-sm">
              <div>
                <dt className="text-muted">Released</dt>
                <dd className="mt-0.5 font-medium">{formatLongDate(details.releaseDate)}</dd>
              </div>
              {details.genres?.length > 0 && (
                <div>
                  <dt className="text-muted">Genres</dt>
                  <dd className="mt-0.5 font-medium">{details.genres.map((g) => g.name).join(', ')}</dd>
                </div>
              )}
              {details.platforms?.length > 0 && (
                <div>
                  <dt className="text-muted">Platforms</dt>
                  <dd className="mt-0.5 font-medium">{details.platforms.map((p) => p.name).join(', ')}</dd>
                </div>
              )}
              {developers.length > 0 && (
                <div>
                  <dt className="text-muted">Developer</dt>
                  <dd className="mt-0.5 font-medium">{developers.map((c) => c.name).join(', ')}</dd>
                </div>
              )}
              {publishers.length > 0 && (
                <div>
                  <dt className="text-muted">Publisher</dt>
                  <dd className="mt-0.5 font-medium">{publishers.map((c) => c.name).join(', ')}</dd>
                </div>
              )}
            </dl>
          </div>
        )}

        {nameKnown && user && <SteamStatsSection key={`steam-${game.id}`} gameId={game.id} />}
        {nameKnown && user && <PsnTrophiesSection key={`psn-${game.id}`} gameId={game.id} />}

        {nameKnown && (
          <div className="mt-10 border-t border-base-300 pt-8">
            <ReviewList key={`reviews-${game.id}`} gameId={game.id} gameName={details.name} />
          </div>
        )}
      </div>
    </Modal>
  );
};

export default GameDetailsModal;
