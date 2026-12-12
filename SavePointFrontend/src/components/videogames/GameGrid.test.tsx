import { render, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import GameGrid from './GameGrid';
import { GameFilters } from '../../interfaces/videogames/types';

const emptyPage = {
  items: [], totalCount: 0, pageNumber: 1, pageSize: 24, totalPages: 0, hasNextPage: false, hasPreviousPage: false,
};

const stubFetch = () => {
  const fetchMock = vi.fn((url: string) =>
    Promise.resolve(new Response(JSON.stringify(url.includes('igdb-search') ? [] : emptyPage), {
      status: 200, headers: { 'Content-Type': 'application/json' },
    })));
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
};

const renderGrid = (filters: GameFilters) =>
  render(<MemoryRouter><GameGrid filters={filters} /></MemoryRouter>);

const igdbCalls = (fetchMock: ReturnType<typeof stubFetch>) =>
  fetchMock.mock.calls.filter(([url]) => String(url).includes('igdb-search'));

describe('GameGrid IGDB fallback', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('asks IGDB when a search finds nothing', async () => {
    const fetchMock = stubFetch();

    renderGrid({ search: 'zelda' } as GameFilters);

    await waitFor(() => expect(igdbCalls(fetchMock)).toHaveLength(1));
    expect(String(igdbCalls(fetchMock)[0][0])).toContain('q=zelda');
  });

  it('does not ask IGDB when other filters are set', async () => {
    const fetchMock = stubFetch();

    renderGrid({ search: 'zelda', genres: ['g1'] } as GameFilters);

    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    await new Promise((r) => setTimeout(r, 50));
    expect(igdbCalls(fetchMock)).toHaveLength(0);
  });

  it('does not ask IGDB beyond page 1', async () => {
    const fetchMock = vi.fn((url: string) =>
      Promise.resolve(new Response(JSON.stringify(url.includes('igdb-search') ? [] : { ...emptyPage, pageNumber: 2, totalCount: 2 }), {
        status: 200, headers: { 'Content-Type': 'application/json' },
      })));
    vi.stubGlobal('fetch', fetchMock);

    renderGrid({ search: 'zelda' } as GameFilters);

    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    await new Promise((r) => setTimeout(r, 50));
    expect(igdbCalls(fetchMock)).toHaveLength(0);
  });

  it('waits for the new search before asking IGDB again', async () => {
    const fetchMock = vi.fn((url: string) => {
      if (url.includes('igdb-search')) return Promise.resolve(new Response('[]', { status: 200 }));
      if (url.includes('search=mario')) return new Promise<Response>(() => {});
      return Promise.resolve(new Response(JSON.stringify({ ...emptyPage, totalCount: 2 }), { status: 200 }));
    });
    vi.stubGlobal('fetch', fetchMock);

    const { rerender } = render(<MemoryRouter><GameGrid filters={{ search: 'zelda' } as GameFilters} /></MemoryRouter>);
    await waitFor(() => expect(igdbCalls(fetchMock)).toHaveLength(1));
    rerender(<MemoryRouter><GameGrid filters={{ search: 'mario' } as GameFilters} /></MemoryRouter>);
    await new Promise((r) => setTimeout(r, 50));

    expect(igdbCalls(fetchMock).map(([url]) => String(url))).not.toContainEqual(expect.stringContaining('q=mario'));
  });
});
