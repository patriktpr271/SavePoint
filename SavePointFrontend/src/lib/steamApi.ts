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
  playtime2WeeksMinutes: number;
  lastPlayedAt: string | null;
  achievementsUnlocked: number | null;
  achievementsTotal: number | null;
}

export interface SteamAchievement {
  name: string;
  /** Null for hidden achievements that aren't unlocked yet. */
  description: string | null;
  iconUrl: string | null;
  unlocked: boolean;
  unlockedAt: string | null;
  /** Share of all Steam players who have it (0–100). */
  globalPercent: number | null;
}

export interface SteamGameStats {
  inLibrary: boolean;
  steamAppId: number;
  playtimeMinutes: number;
  playtime2WeeksMinutes: number;
  lastPlayedAt: string | null;
  achievementsUnlocked: number | null;
  achievementsTotal: number | null;
  achievements: SteamAchievement[];
  /** Steam wouldn't share achievements (private profile or Steam unavailable). */
  achievementsUnavailable: boolean;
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

/** "45 min", "6.5 h", "87 h". */
export const formatHours = (minutes: number): string => {
  if (minutes < 60) return `${minutes} min`;
  const hours = minutes / 60;
  return `${hours < 10 ? hours.toFixed(1).replace(/\.0$/, '') : Math.round(hours).toLocaleString()} h`;
};

export const formatPlaytime = (minutes: number): string =>
  minutes <= 0 ? 'Not played yet' : `${formatHours(minutes)} played`;

/** Achievements completed, 0–100, or null when the game has none or they weren't read yet. */
export const achievementPercent = (unlocked: number | null, total: number | null): number | null =>
  total && total > 0 && unlocked != null ? Math.round((unlocked / total) * 100) : null;
