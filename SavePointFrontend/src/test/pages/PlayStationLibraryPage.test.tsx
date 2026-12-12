import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { MemoryRouter } from 'react-router-dom';
import PlayStationLibraryPage from '../../pages/PlayStationLibraryPage';

const auth = { user: { id: 1, username: 'player' }, loading: false };
vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => auth,
}));

const unlinked = { linked: false, importAvailable: true };

describe('PlayStationLibraryPage status load', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it('shows an error with a retry when the status request fails, then recovers', async () => {
    let statusCalls = 0;
    const fetchMock = vi.fn(async (url: string) => {
      if (url.endsWith('/api/psn')) {
        statusCalls += 1;
        return statusCalls === 1
          ? { ok: false, status: 500, json: async () => ({}) }
          : { ok: true, status: 200, json: async () => unlinked };
      }
      return { ok: true, status: 200, json: async () => ({ items: [] }) };
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <MemoryRouter>
        <PlayStationLibraryPage />
      </MemoryRouter>,
    );

    expect(await screen.findByText("PlayStation isn't available right now.")).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    await waitFor(() => expect(screen.queryByText("PlayStation isn't available right now.")).not.toBeInTheDocument());
    expect(statusCalls).toBe(2);
  });

  it('shows the same error when the request rejects', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('network')));
    render(
      <MemoryRouter>
        <PlayStationLibraryPage />
      </MemoryRouter>,
    );
    expect(await screen.findByText("PlayStation isn't available right now.")).toBeInTheDocument();
  });
});
