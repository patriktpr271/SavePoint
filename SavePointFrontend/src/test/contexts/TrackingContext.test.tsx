import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { TrackingProvider, useTracking } from '../../contexts/TrackingContext';
import { GameCardDto } from '../../interfaces/types';

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { id: 'u1', displayName: 'Player' } }),
}));

const game: GameCardDto = { id: 'g1', name: 'Hades', rating: 9.2, releaseDate: '2020-09-17' };

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const Probe = () => {
  const { ready, statusOf, setStatus, saveState } = useTracking();
  return (
    <div>
      <span data-testid="ready">{String(ready)}</span>
      <span data-testid="status">{String(statusOf('g1'))}</span>
      <span data-testid="save">{saveState.kind === 'saved' ? saveState.message : saveState.kind}</span>
      <button onClick={() => setStatus(game, 'want')}>want</button>
      <button onClick={() => setStatus(game, 'finished')}>finished</button>
      <button onClick={() => setStatus(game, null)}>clear</button>
    </div>
  );
};

describe('TrackingContext', () => {
  let calls: { url: string; method: string }[];

  beforeEach(() => {
    calls = [];
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      const method = init?.method ?? 'GET';
      calls.push({ url, method });
      if (url === '/api/List/default/WantToPlay') return json({ id: 'want-list' });
      if (url === '/api/List/default/Finished') return json({ id: 'done-list' });
      if (url.includes('includeGames=true')) return json({ games: [] });
      return json({ message: 'ok' });
    }));
  });

  it('loads the default lists, then saves a game to Want to play', async () => {
    const user = userEvent.setup();
    render(<TrackingProvider><Probe /></TrackingProvider>);
    await waitFor(() => expect(screen.getByTestId('ready')).toHaveTextContent('true'));

    await user.click(screen.getByText('want'));

    await waitFor(() => expect(screen.getByTestId('status')).toHaveTextContent('want'));
    expect(calls).toContainEqual({ url: '/api/List/want-to-play/g1', method: 'POST' });
    expect(screen.getByTestId('save')).toHaveTextContent('Hades saved to Want to play');
  });

  it('moves a game from Want to play to Finished with one call', async () => {
    const user = userEvent.setup();
    render(<TrackingProvider><Probe /></TrackingProvider>);
    await waitFor(() => expect(screen.getByTestId('ready')).toHaveTextContent('true'));

    await user.click(screen.getByText('want'));
    await waitFor(() => expect(screen.getByTestId('status')).toHaveTextContent('want'));
    await user.click(screen.getByText('finished'));

    await waitFor(() => expect(screen.getByTestId('status')).toHaveTextContent('finished'));
    expect(calls).toContainEqual({ url: '/api/List/move-to-finished/g1', method: 'POST' });
  });

  it('removes a game from its list when cleared', async () => {
    const user = userEvent.setup();
    render(<TrackingProvider><Probe /></TrackingProvider>);
    await waitFor(() => expect(screen.getByTestId('ready')).toHaveTextContent('true'));

    await user.click(screen.getByText('want'));
    await waitFor(() => expect(screen.getByTestId('status')).toHaveTextContent('want'));
    await user.click(screen.getByText('clear'));

    await waitFor(() => expect(screen.getByTestId('status')).toHaveTextContent('null'));
    expect(calls).toContainEqual({ url: '/api/List/want-list/games/g1', method: 'DELETE' });
  });

  it('reports a failed save without changing the status', async () => {
    const user = userEvent.setup();
    (fetch as unknown as ReturnType<typeof vi.fn>).mockImplementation(async (url: string, init?: RequestInit) => {
      if (url === '/api/List/default/WantToPlay') return json({ id: 'want-list' });
      if (url === '/api/List/default/Finished') return json({ id: 'done-list' });
      if (url.includes('includeGames=true')) return json({ games: [] });
      return json({ message: 'nope' }, init?.method === 'POST' ? 400 : 200);
    });
    render(<TrackingProvider><Probe /></TrackingProvider>);
    await waitFor(() => expect(screen.getByTestId('ready')).toHaveTextContent('true'));

    await user.click(screen.getByText('want'));

    await waitFor(() => expect(screen.getByTestId('save')).toHaveTextContent('error'));
    expect(screen.getByTestId('status')).toHaveTextContent('null');
  });
});
