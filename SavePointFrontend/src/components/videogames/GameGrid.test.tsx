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
});
