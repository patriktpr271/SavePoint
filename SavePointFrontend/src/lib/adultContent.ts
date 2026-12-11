import { GameDetailDto } from '../interfaces/types';

/** errorCode of the 403 the API returns for an adult game the viewer hasn't opted in to. */
export const ADULT_GAME_HIDDEN = 'ADULT_GAME_HIDDEN';

export type GameDetailsResult =
  | { kind: 'ok'; game: GameDetailDto }
  | { kind: 'adult'; signedIn: boolean }
  | { kind: 'error'; message: string };

/**
 * Loads a game's details. An adult game the viewer hasn't opted in to comes back as { kind: 'adult' };
 * showAdult asks for it anyway (signed-in users only).
 */
export async function loadGameDetails(gameId: string, showAdult = false): Promise<GameDetailsResult> {
  try {
    const response = await fetch(`/api/game/${gameId}${showAdult ? '?showAdult=true' : ''}`, { credentials: 'include' });
    if (response.ok) return { kind: 'ok', game: await response.json() };
    if (response.status === 403) {
      const body = await response.json().catch(() => ({}));
      if (body?.errorCode === ADULT_GAME_HIDDEN) return { kind: 'adult', signedIn: Boolean(body.signedIn) };
    }
    return { kind: 'error', message: `The server answered with status ${response.status}.` };
  } catch (err) {
    return { kind: 'error', message: err instanceof Error ? err.message : 'The request failed.' };
  }
}

/** Turns "Show adult games" on (needs the 18+ confirmation) or off. */
export async function saveShowAdultGames(show: boolean, confirmAdult: boolean): Promise<{ ok: boolean; message?: string }> {
  try {
    const response = await fetch('/api/auth/me/content-settings', {
      method: 'PUT',
      credentials: 'include',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ showAdultGames: show, confirmAdult }),
    });
    if (response.ok) return { ok: true };
    const body = await response.json().catch(() => ({}));
    return { ok: false, message: body?.message ?? 'Couldn’t save the setting. Try again.' };
  } catch {
    return { ok: false, message: 'Couldn’t reach SavePoint. Check your connection and try again.' };
  }
}
