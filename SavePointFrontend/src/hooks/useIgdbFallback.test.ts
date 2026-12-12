import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { useIgdbFallback } from './useIgdbFallback';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
const game = (name: string) => ({ igdbId: name.length, name, coverUrl: null, releaseYear: null });

describe('useIgdbFallback', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('does not search while disabled or while local results are loading', () => {
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);

    renderHook(() => useIgdbFallback('zelda', 0, false));
    renderHook(() => useIgdbFallback('zelda', null, true));

    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('searches once when enabled with few local results', async () => {
    const fetchMock = vi.fn(() => Promise.resolve(json([game('Zelda')])));
    vi.stubGlobal('fetch', fetchMock);

    const { result } = renderHook(() => useIgdbFallback('zelda', 0, true));

    await waitFor(() => expect(result.current.games).toEqual([game('Zelda')]));
    expect(result.current.loading).toBe(false);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('drops a late answer for an older term', async () => {
    let answerFirst: (r: Response) => void = () => {};
    const signals: AbortSignal[] = [];
    const fetchMock = vi.fn((url: string, init?: RequestInit) => {
      signals.push(init!.signal!);
      return url.includes('zelda')
        ? new Promise<Response>((resolve) => { answerFirst = resolve; })
        : Promise.resolve(json([game('Zeldb game')]));
    });
    vi.stubGlobal('fetch', fetchMock);

    const { result, rerender } = renderHook(({ term }) => useIgdbFallback(term, 0, true), { initialProps: { term: 'zelda' } });
    rerender({ term: 'zeldb' });
    await waitFor(() => expect(result.current.games).toEqual([game('Zeldb game')]));
    expect(signals[0].aborted).toBe(true);

    await act(async () => answerFirst(json([game('Old')])));
    expect(result.current.games).toEqual([game('Zeldb game')]);
  });

  it('shows nothing when the search fails', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(json({ message: 'down' }, 503))));

    const { result } = renderHook(() => useIgdbFallback('zelda', 0, true));

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.games).toEqual([]);
  });
});
