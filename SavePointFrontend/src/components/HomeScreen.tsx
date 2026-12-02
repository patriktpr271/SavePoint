import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import PopularGamesSection from './PopularGamesSection';
import TopGamesSnapshot from './TopGamesSnapshot';
import GameCard from './GameCard';
import { GameCardDto, PagedResult, POPULARITY_TYPES } from '../interfaces/types';
import { useAuth } from '../contexts/AuthContext';
import { useTracking } from '../contexts/TrackingContext';
import { coverSrc, handleCoverError } from '../lib/games';
import { requestRegister } from '../lib/signInPrompt';

const container = 'mx-auto w-full max-w-[1320px] px-4 sm:px-6 lg:px-8';

/** Signed-out intro: what SavePoint is for, beside a shelf of the games people want most. */
const Intro: React.FC<{ onRegister: () => void }> = ({ onRegister }) => {
  const [covers, setCovers] = useState<GameCardDto[]>([]);

  useEffect(() => {
    fetch('/api/game/popular/2?pageNumber=1&pageSize=12')
      .then((r) => (r.ok ? r.json() : null))
      .then((page: PagedResult<GameCardDto> | null) => setCovers((page?.items ?? []).filter((g) => g.coverUrl).slice(0, 4)))
      .catch(() => setCovers([]));
  }, []);

  return (
    <section className="grid items-end gap-10 border-b border-base-300 pb-12 pt-10 sm:pt-14 lg:grid-cols-[minmax(0,0.85fr)_minmax(0,1.15fr)] lg:gap-14">
      <div className="max-w-xl">
        <h1 className="text-5xl sm:text-6xl">Remember every game you play.</h1>
        <p className="mt-5 max-w-[46ch] text-lg leading-relaxed text-base-content/75">
          Mark what you want to play and what you've finished, rate it, and keep lists you can share with friends.
        </p>
        <div className="mt-8 flex flex-wrap gap-3">
          <button type="button" className="btn btn-primary" onClick={onRegister}>
            Create a free account
          </button>
          <Link to="/videogames" className="btn btn-ghost">
            Browse games
          </Link>
        </div>
      </div>

      {covers.length > 0 && (
        <div aria-hidden="true" className="relative hidden sm:block">
          <div className="flex items-end gap-4 px-2">
            {covers.map((g, i) => (
              <img
                key={g.id}
                src={coverSrc(g.coverUrl)}
                alt=""
                onError={handleCoverError}
                className={`aspect-[3/4] min-w-0 flex-1 rounded-[3px] object-cover shadow-[0_6px_14px_-6px_rgb(0_0_0/0.6)] ring-1 ring-black/10 ${
                  i === 2 ? "origin-bottom-left rotate-[-5deg]" : ""
                }`}
              />
            ))}
          </div>
          <div className="-mx-3 h-[9px] bg-ledge shadow-[0_14px_16px_-10px_var(--ledge-shadow)]" />
        </div>
      )}
    </section>
  );
};

/** Signed-in: the user's Want to play list, so the next game is one click away. */
const UpNext: React.FC<{ name: string }> = ({ name }) => {
  const { wantToPlay, finished, ready } = useTracking();
  const games = [...wantToPlay].reverse();

  return (
    <section aria-labelledby="up-next" className="border-b border-base-300 pb-12 pt-10 sm:pt-12">
      <p className="text-base-content/65">Welcome back, {name}.</p>
      <div className="mt-1 flex flex-wrap items-end justify-between gap-x-6 gap-y-2">
        <h1 id="up-next" className="text-4xl sm:text-5xl">Up next</h1>
        {ready && (
          <p className="text-sm text-muted">
            {wantToPlay.length} want to play, {finished.length} finished
          </p>
        )}
      </div>

      {!ready ? (
        <div className="mt-6 h-64 animate-pulse rounded-[var(--radius-box)] bg-base-100" aria-busy="true" aria-label="Loading your games" />
      ) : games.length === 0 ? (
        <div className="mt-6 max-w-xl">
          <p className="text-base-content/75">
            Nothing saved yet. Use the bookmark on any cover, or the Want to play button on a game, and it shows up here.
          </p>
          <Link to="/videogames" className="btn btn-primary mt-5">
            Find something to play
          </Link>
        </div>
      ) : (
        <ul className="shelf -mx-4 mt-6 flex snap-x scroll-px-4 gap-4 overflow-x-auto px-4 pb-3 pt-1 sm:-mx-6 sm:scroll-px-6 sm:px-6 lg:-mx-8 lg:scroll-px-8 lg:px-8">
          {games.map((game) => (
            <li key={game.id} className="w-[9.5rem] shrink-0 snap-start sm:w-40 lg:w-44">
              <GameCard game={game} onShelf />
            </li>
          ))}
        </ul>
      )}
    </section>
  );
};

const HomeScreen: React.FC = () => {
  const { user, loading } = useAuth();

  return (
    <div className={container}>
      {loading ? (
        <div className="h-72" />
      ) : user ? (
        <UpNext name={user.displayName} />
      ) : (
        <Intro onRegister={requestRegister} />
      )}

      <div className="mt-12">
        <TopGamesSnapshot />
      </div>

      <div className="mt-14 space-y-16">
        {POPULARITY_TYPES.map((popularityType) => (
          <PopularGamesSection key={popularityType.id} popularityType={popularityType} />
        ))}
      </div>
    </div>
  );
};

export default HomeScreen;
