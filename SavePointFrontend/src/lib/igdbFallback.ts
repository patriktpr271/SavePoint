import { GameCardDto } from '../interfaces/types';

/** A game from IGDB that isn't in SavePoint yet. */
export interface IgdbSearchHit {
  igdbId: number;
  name: string;
  coverUrl: string | null;
  releaseYear: number | null;
}

/** Ask IGDB when a local search finds fewer games than this. */
export const IGDB_FALLBACK_BELOW = 5;

const MIN_TERM = 3;
const MAX_TERM = 100;

export const shouldSearchIgdb = (term: string, localTotal: number): boolean => {
  const length = term.trim().length;
  return length >= MIN_TERM && length <= MAX_TERM && localTotal < IGDB_FALLBACK_BELOW;
};

export const searchIgdb = async (term: string, signal?: AbortSignal): Promise<IgdbSearchHit[]> => {
  const response = await fetch(`/api/game/igdb-search?q=${encodeURIComponent(term.trim())}`, { signal });
  if (!response.ok) throw new Error(`IGDB search failed: ${response.status}`);
  return response.json();
};

/** Adds the IGDB game to SavePoint (or finds it) and returns its SavePoint id. */
export const importIgdbGame = async (igdbId: number): Promise<string> => {
  const response = await fetch(`/api/game/igdb/${igdbId}/import`, { method: 'POST', credentials: 'include' });
  if (!response.ok) throw new Error(`IGDB import failed: ${response.status}`);
  const body: { id: string } = await response.json();
  return body.id;
};

/** Card data for a just-imported game, so the dialog can show it before its details load. */
export const toGameCard = (hit: IgdbSearchHit, id: string): GameCardDto => ({
  id,
  name: hit.name,
  coverUrl: hit.coverUrl ?? undefined,
  rating: 0,
  releaseDate: hit.releaseYear ? `${hit.releaseYear}-01-01` : '',
});
