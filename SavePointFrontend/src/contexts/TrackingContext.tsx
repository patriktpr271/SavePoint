import React, { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import { GameCardDto } from '../interfaces/types';
import { useAuth } from './AuthContext';
import { requestSignIn } from '../lib/signInPrompt';

export type GameStatus = 'want' | 'finished' | null;

interface DefaultList {
  id: string;
  games: GameCardDto[];
}

export type SaveState =
  | { kind: 'idle' }
  | { kind: 'saving' }
  | { kind: 'saved'; message: string }
  | { kind: 'error'; message: string };

interface TrackingContextValue {
  ready: boolean;
  statusOf: (gameId: string) => GameStatus;
  /** Games in the user's Want to play list, most recently added last (API order). */
  wantToPlay: GameCardDto[];
  finished: GameCardDto[];
  setStatus: (game: GameCardDto, status: GameStatus) => Promise<void>;
  addToList: (listId: string, listName: string, game: GameCardDto) => Promise<boolean>;
  saveState: SaveState;
}

const TrackingContext = createContext<TrackingContextValue | null>(null);

const api = (path: string, init?: RequestInit) =>
  fetch(path, { credentials: 'include', ...init, headers: { 'Content-Type': 'application/json', ...init?.headers } });

const loadDefaultList = async (type: 'WantToPlay' | 'Finished'): Promise<DefaultList | null> => {
  const res = await api(`/api/List/default/${type}`);
  if (!res.ok) return null;
  const list = await res.json();
  const withGames = await api(`/api/List/${list.id}?includeGames=true`);
  if (!withGames.ok) return { id: list.id, games: [] };
  const data = await withGames.json();
  return { id: list.id, games: data.games ?? [] };
};

export const TrackingProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const { user } = useAuth();
  const [want, setWant] = useState<DefaultList | null>(null);
  const [done, setDone] = useState<DefaultList | null>(null);
  const [ready, setReady] = useState(false);
  const [saveState, setSaveState] = useState<SaveState>({ kind: 'idle' });
  const hideTimer = useRef<number | undefined>(undefined);

  useEffect(() => {
    let cancelled = false;
    setWant(null);
    setDone(null);
    setReady(false);
    if (!user) return;
    Promise.all([loadDefaultList('WantToPlay'), loadDefaultList('Finished')])
      .then(([w, f]) => {
        if (cancelled) return;
        setWant(w);
        setDone(f);
        setReady(true);
      })
      .catch(() => !cancelled && setReady(true));
    return () => {
      cancelled = true;
    };
    // Keyed on the id: reload only when a different user signs in or out.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [user?.id]);

  const flash = useCallback((state: SaveState) => {
    window.clearTimeout(hideTimer.current);
    setSaveState(state);
    if (state.kind === 'saved' || state.kind === 'error') {
      hideTimer.current = window.setTimeout(() => setSaveState({ kind: 'idle' }), state.kind === 'error' ? 5000 : 2400);
    }
  }, []);

  const statusOf = useCallback(
    (gameId: string): GameStatus => {
      if (done?.games.some((g) => g.id === gameId)) return 'finished';
      if (want?.games.some((g) => g.id === gameId)) return 'want';
      return null;
    },
    [want, done]
  );

  const setStatus = useCallback(
    async (game: GameCardDto, status: GameStatus) => {
      if (!user) {
        requestSignIn();
        return;
      }
      const current = statusOf(game.id);
      if (current === status) return;

      flash({ kind: 'saving' });
      try {
        let res: Response | null = null;
        if (status === 'want') {
          if (current === 'finished' && done) await api(`/api/List/${done.id}/games/${game.id}`, { method: 'DELETE' });
          res = await api(`/api/List/want-to-play/${game.id}`, { method: 'POST' });
        } else if (status === 'finished') {
          res = await api(
            current === 'want' ? `/api/List/move-to-finished/${game.id}` : `/api/List/finished/${game.id}`,
            { method: 'POST' }
          );
        } else {
          const list = current === 'want' ? want : done;
          if (list) res = await api(`/api/List/${list.id}/games/${game.id}`, { method: 'DELETE' });
        }
        if (res && !res.ok) throw new Error(String(res.status));

        // Update local state to match what the server now has.
        const without = (l: DefaultList | null) => (l ? { ...l, games: l.games.filter((g) => g.id !== game.id) } : l);
        const withGame = (l: DefaultList | null) => (l ? { ...l, games: [...l.games.filter((g) => g.id !== game.id), game] } : l);
        setWant((l) => (status === 'want' ? withGame(l) : without(l)));
        setDone((l) => (status === 'finished' ? withGame(l) : without(l)));

        flash({
          kind: 'saved',
          message:
            status === 'want'
              ? `${game.name} saved to Want to play`
              : status === 'finished'
              ? `${game.name} marked as finished`
              : `${game.name} removed from ${current === 'want' ? 'Want to play' : 'Finished'}`,
        });
      } catch {
        flash({ kind: 'error', message: `Couldn't save ${game.name}. Check your connection and try again.` });
      }
    },
    [user, statusOf, want, done, flash]
  );

  const addToList = useCallback(
    async (listId: string, listName: string, game: GameCardDto) => {
      if (!user) {
        requestSignIn();
        return false;
      }
      flash({ kind: 'saving' });
      try {
        const res = await api(`/api/List/${listId}/games`, { method: 'POST', body: JSON.stringify({ gameId: game.id }) });
        if (!res.ok) throw new Error(String(res.status));
        flash({ kind: 'saved', message: `${game.name} added to ${listName}` });
        return true;
      } catch {
        flash({ kind: 'error', message: `Couldn't add ${game.name} to ${listName}. It may already be there.` });
        return false;
      }
    },
    [user, flash]
  );

  const value = useMemo<TrackingContextValue>(
    () => ({
      ready,
      statusOf,
      wantToPlay: want?.games ?? [],
      finished: done?.games ?? [],
      setStatus,
      addToList,
      saveState,
    }),
    [ready, statusOf, want, done, setStatus, addToList, saveState]
  );

  return <TrackingContext.Provider value={value}>{children}</TrackingContext.Provider>;
};

const noop: TrackingContextValue = {
  ready: false,
  statusOf: () => null,
  wantToPlay: [],
  finished: [],
  setStatus: async () => {},
  addToList: async () => false,
  saveState: { kind: 'idle' },
};

/** Safe outside the provider (e.g. in isolated component tests): returns a no-op. */
export const useTracking = () => useContext(TrackingContext) ?? noop;
