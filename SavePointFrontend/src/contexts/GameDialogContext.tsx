import React, { createContext, useCallback, useContext, useMemo, useRef } from 'react';
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { GameCardDto } from '../interfaces/types';
import GameDetailsModal from '../components/GameDetailsModal';

interface GameDialogContextValue {
  openGame: (game: GameCardDto) => void;
}

const GameDialogContext = createContext<GameDialogContextValue | null>(null);

/**
 * One game dialog for the whole app, driven by the URL (?game=<id>):
 * a game can be linked to and shared, and the browser's Back button closes it.
 */
export const GameDialogProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const location = useLocation();
  // Card data we already have, so the dialog can show the cover and title before details load.
  const known = useRef(new Map<string, GameCardDto>());

  const openGame = useCallback(
    (game: GameCardDto) => {
      known.current.set(game.id, game);
      const next = new URLSearchParams(params);
      next.set('game', game.id);
      navigate({ pathname: location.pathname, search: `?${next}` }, { state: { openedGameDialog: true } });
    },
    [params, navigate, location.pathname]
  );

  const gameId = params.get('game');

  const close = useCallback(() => {
    if ((location.state as { openedGameDialog?: boolean } | null)?.openedGameDialog) {
      navigate(-1);
    } else {
      // Arrived from a shared link: drop the parameter instead of leaving the site.
      const next = new URLSearchParams(params);
      next.delete('game');
      setParams(next, { replace: true });
    }
  }, [location.state, navigate, params, setParams]);

  const value = useMemo(() => ({ openGame }), [openGame]);

  const game: GameCardDto | null = gameId
    ? known.current.get(gameId) ?? { id: gameId, name: '', rating: 0, releaseDate: '' }
    : null;

  return (
    <GameDialogContext.Provider value={value}>
      {children}
      {game && <GameDetailsModal key={game.id} game={game} isOpen onClose={close} />}
    </GameDialogContext.Provider>
  );
};

/** null outside the provider; GameCard then falls back to its own dialog. */
export const useGameDialog = () => useContext(GameDialogContext);
