import { afterEach, describe, expect, it, vi } from 'vitest';
import { importIgdbGame, searchIgdb, shouldSearchIgdb, toGameCard } from './igdbFallback';

const json = (body: unknown, status = 200) =>
  Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }));

describe('shouldSearchIgdb', () => {
  it('needs 3 to 100 characters and fewer than 5 local games', () => {
    expect(shouldSearchIgdb('ab', 0)).toBe(false);
    expect(shouldSearchIgdb('  abc ', 4)).toBe(true);
    expect(shouldSearchIgdb('abc', 5)).toBe(false);
    expect(shouldSearchIgdb('a'.repeat(101), 0)).toBe(false);
  });
});

describe('igdbFallback API', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('searchIgdb() asks for the term and returns the games', async () => {
    const games = [{ igdbId: 1, name: 'Half-Life 2', coverUrl: null, releaseYear: 2004 }];
    const fetchMock = vi.fn(() => json(games));
    vi.stubGlobal('fetch', fetchMock);

    await expect(searchIgdb('Half-Life 2')).resolves.toEqual(games);
    expect(fetchMock).toHaveBeenCalledWith('/api/game/igdb-search?q=Half-Life%202', expect.anything());
  });

  it('searchIgdb() throws when IGDB is unavailable', async () => {
    vi.stubGlobal('fetch', vi.fn(() => json({ message: 'down' }, 503)));

    await expect(searchIgdb('zelda')).rejects.toThrow();
  });

  it('importIgdbGame() posts and returns the SavePoint id', async () => {
    const fetchMock = vi.fn(() => json({ id: 'abc' }));
    vi.stubGlobal('fetch', fetchMock);

    await expect(importIgdbGame(7)).resolves.toBe('abc');
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/game/igdb/7/import',
      expect.objectContaining({ method: 'POST', credentials: 'include' }),
    );
  });

  it('importIgdbGame() throws when refused', async () => {
    vi.stubGlobal('fetch', vi.fn(() => json({ message: 'busy' }, 429)));

    await expect(importIgdbGame(7)).rejects.toThrow();
  });

  it('toGameCard() keeps name, cover and year', () => {
    expect(toGameCard({ igdbId: 1, name: 'X', coverUrl: 'c.jpg', releaseYear: 1999 }, 'id1')).toEqual({
      id: 'id1', name: 'X', coverUrl: 'c.jpg', rating: 0, releaseDate: '1999-01-01',
    });
    expect(toGameCard({ igdbId: 1, name: 'X', coverUrl: null, releaseYear: null }, 'id1')).toEqual({
      id: 'id1', name: 'X', coverUrl: undefined, rating: 0, releaseDate: '',
    });
  });
});
