import { GameCardDto } from '../interfaces/types';
import { formatHours } from './format';
import { parseUtc } from './steamApi';

export interface PsnTrophyCounts {
  platinum: number;
  gold: number;
  silver: number;
  bronze: number;
}

export interface PsnTrophySummary {
  trophyLevel: number;
  progress: number;
  tier: number;
  earned: PsnTrophyCounts;
}

export interface PsnStatus {
  linked: boolean;
  onlineId: string | null;
  avatarUrl: string | null;
  trophies: PsnTrophySummary | null;
  trophiesVisible: boolean;
  historyVisible: boolean;
  lastImportAt: string | null;
  /** False when PlayStation isn't configured on this server: linking and importing are off. */
  importAvailable: boolean;
  games: number;
  inCatalogue: number;
}

export interface PsnLibraryCard {
  /** Null when the title isn't in the SavePoint catalogue. */
  gameId: string | null;
  game: GameCardDto | null;
  name: string;
  /** PSN's square title icon. */
  iconUrl: string | null;
  platforms: string[];
  trophyProgress: number | null;
  platinum: boolean;
  playtimeMinutes: number | null;
  lastPlayedAt: string | null;
}

export interface PsnTrophy {
  id: number;
  name: string;
  /** Null for hidden trophies that aren't earned yet. */
  description: string | null;
  iconUrl: string | null;
  grade: string;
  hidden: boolean;
  earned: boolean;
  earnedAt: string | null;
  /** Share of players who have it (0–100). */
  earnedRate: number | null;
}

export interface PsnTrophyList {
  platform: string;
  progress: number | null;
  /** PlayStation wouldn't share this list. */
  unavailable: boolean;
  trophies: PsnTrophy[];
}

export interface PsnGameTrophies {
  inLibrary: boolean;
  lists: PsnTrophyList[];
}

export type PsnSort = 'recent' | 'playtime' | 'trophies' | 'name';

export const SORT_LABELS: Record<PsnSort, string> = {
  recent: 'Recently played',
  playtime: 'Most played',
  trophies: 'Trophy progress',
  name: 'Name (A–Z)',
};

const byName = (a: PsnLibraryCard, b: PsnLibraryCard) => a.name.localeCompare(b.name, undefined, { sensitivity: 'base' });
const lastPlayed = (c: PsnLibraryCard) => (c.lastPlayedAt ? parseUtc(c.lastPlayedAt).getTime() : -1);

/** Sorts a copy; unknown values (no trophies, no playtime, never played) go last. */
export const sortPsnCards = (cards: PsnLibraryCard[], sort: PsnSort): PsnLibraryCard[] => {
  const list = [...cards];
  switch (sort) {
    case 'name':
      return list.sort(byName);
    case 'playtime':
      return list.sort((a, b) => (b.playtimeMinutes ?? -1) - (a.playtimeMinutes ?? -1) || byName(a, b));
    case 'trophies':
      return list.sort((a, b) => (b.trophyProgress ?? -1) - (a.trophyProgress ?? -1) || byName(a, b));
    default:
      return list.sort((a, b) => lastPlayed(b) - lastPlayed(a) || byName(a, b));
  }
};

/**
 * The "Recently played" row: PS4/PS5 play history only. Last-played dates of PS3/Vita cards come from trophy
 * updates, so a card counts only with playtime or a PS4/PS5 platform.
 */
export const recentlyPlayed = (cards: PsnLibraryCard[], limit: number): PsnLibraryCard[] =>
  sortPsnCards(
    cards.filter(
      (c) => c.lastPlayedAt && (c.playtimeMinutes != null || c.platforms.some((p) => p === 'PS4' || p === 'PS5')),
    ),
    'recent',
  ).slice(0, limit);

/** Sorts that mean something for this account: no trophy sort when trophies are hidden, no playtime sort without history. */
export const availableSorts = (status: Pick<PsnStatus, 'trophiesVisible' | 'historyVisible'>): PsnSort[] =>
  (['recent', 'playtime', 'trophies', 'name'] as PsnSort[]).filter(
    (s) => !(s === 'trophies' && !status.trophiesVisible) && !(s === 'playtime' && !status.historyVisible),
  );

/** Card line under the title, e.g. "41 h played · 72% trophies · Platinum". */
export const cardDetail = (card: PsnLibraryCard): string =>
  [
    card.playtimeMinutes ? `${formatHours(card.playtimeMinutes)} played` : null,
    card.trophyProgress != null ? `${card.trophyProgress}% trophies` : null,
    card.platinum ? 'Platinum' : null,
  ]
    .filter(Boolean)
    .join(' · ');

const PLATFORM_LABELS: Record<string, string> = { PSVITA: 'PS Vita', PSPC: 'PC' };

/** "PS5", "PS4", "PS Vita". */
export const platformLabel = (platform: string): string => PLATFORM_LABELS[platform.toUpperCase()] ?? platform;
