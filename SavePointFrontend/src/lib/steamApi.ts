import { GameCardDto } from '../interfaces/types';

export interface SteamStatus {
  linked: boolean;
  steamId: string | null;
  profileUrl: string | null;
  lastImportAt: string | null;
  /** False when the server has no Steam Web API key: linking works, importing doesn't. */
  importAvailable: boolean;
}

export interface SteamLibraryEntry {
  game: GameCardDto;
  /** The app id the user owns: Play starts this one. */
  steamAppId: number;
  playtimeMinutes: number;
  lastPlayedAt: string | null;
}

export interface SteamImportResult {
  owned: number;
  matched: number;
  added: number;
  lookingUp: number;
}

/** What the server's ?steam=... after "Sign in through Steam" means. */
export const LINK_OUTCOMES: Record<string, { ok: boolean; text: string }> = {
  linked: { ok: true, text: 'Steam account linked. Import your library to fill this page.' },
  cancelled: { ok: false, text: 'Steam sign-in was cancelled. Nothing changed.' },
  expired: { ok: false, text: 'That Steam sign-in took too long or came from another session. Try again.' },
  failed: { ok: false, text: 'Steam didn’t confirm the sign-in. Try again.' },
  taken: { ok: false, text: 'That Steam account is already linked to another SavePoint account.' },
  unavailable: { ok: false, text: 'Couldn’t reach Steam. Try again in a moment.' },
  'signed-out': { ok: false, text: 'You were signed out of SavePoint. Sign in and try again.' },
};

/** Server times come without a zone but are UTC. */
export const parseUtc = (iso: string) => new Date(/[zZ]|[+-]\d\d:\d\d$/.test(iso) ? iso : `${iso}Z`);

export const formatPlaytime = (minutes: number): string => {
  if (minutes <= 0) return 'Not played yet';
  if (minutes < 60) return `${minutes} min played`;
  const hours = minutes / 60;
  return `${hours < 10 ? hours.toFixed(1).replace(/\.0$/, '') : Math.round(hours).toLocaleString()} h played`;
};
