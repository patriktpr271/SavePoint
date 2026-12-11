import { describe, it, expect, vi, afterEach } from 'vitest';
import { loadGameDetails, saveShowAdultGames } from '../../lib/adultContent';

const respond = (status: number, body: unknown) =>
  vi.fn(async () => ({ ok: status >= 200 && status < 300, status, json: async () => body }));

describe('loadGameDetails', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('returns the game', async () => {
    vi.stubGlobal('fetch', respond(200, { id: 'g1', name: 'Game' }));
    expect(await loadGameDetails('g1')).toEqual({ kind: 'ok', game: { id: 'g1', name: 'Game' } });
  });

  it('recognises a hidden adult game', async () => {
    vi.stubGlobal('fetch', respond(403, { errorCode: 'ADULT_GAME_HIDDEN', signedIn: true }));
    expect(await loadGameDetails('g1')).toEqual({ kind: 'adult', signedIn: true });
  });

  it('asks for the game anyway with showAdult', async () => {
    const fetchMock = respond(200, { id: 'g1' });
    vi.stubGlobal('fetch', fetchMock);
    await loadGameDetails('g1', true);
    expect(fetchMock).toHaveBeenCalledWith('/api/game/g1?showAdult=true', expect.anything());
  });

  it('treats other errors as errors', async () => {
    vi.stubGlobal('fetch', respond(403, { errorCode: 'ACCESS_DENIED' }));
    expect((await loadGameDetails('g1')).kind).toBe('error');
  });
});

describe('saveShowAdultGames', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('sends the setting and the confirmation', async () => {
    const fetchMock = respond(200, { showAdultGames: true });
    vi.stubGlobal('fetch', fetchMock);
    expect(await saveShowAdultGames(true, true)).toEqual({ ok: true });
    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe('/api/auth/me/content-settings');
    expect(init.method).toBe('PUT');
    expect(JSON.parse(init.body as string)).toEqual({ showAdultGames: true, confirmAdult: true });
  });

  it('passes the server message on failure', async () => {
    vi.stubGlobal('fetch', respond(400, { message: 'Confirm that you are 18 or older to show adult games.' }));
    expect(await saveShowAdultGames(true, false)).toEqual({ ok: false, message: 'Confirm that you are 18 or older to show adult games.' });
  });
});
