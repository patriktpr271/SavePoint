import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { MemoryRouter } from 'react-router-dom';
import AdultContentSection from '../../components/AdultContentSection';
import AdultGameNotice from '../../components/AdultGameNotice';
import GameCard from '../../components/GameCard';

const auth = { user: { id: 'u1', username: 'player', showAdultGames: false } as Record<string, unknown> | null, checkAuth: vi.fn() };
vi.mock('../../contexts/AuthContext', () => ({ useAuth: () => auth }));
vi.mock('../../components/GameDetailsModal', () => ({ default: () => null }));

describe('AdultContentSection', () => {
  beforeEach(() => {
    auth.user = { id: 'u1', username: 'player', showAdultGames: false };
    auth.checkAuth = vi.fn();
  });
  afterEach(() => vi.unstubAllGlobals());

  it('needs the 18+ confirmation before turning adult games on', async () => {
    const fetchMock = vi.fn(async () => ({ ok: true, status: 200, json: async () => ({}) }));
    vi.stubGlobal('fetch', fetchMock);
    render(<MemoryRouter><AdultContentSection /></MemoryRouter>);

    expect(screen.getByText('Adult games are hidden')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Show adult games' }));
    const confirm = screen.getByRole('button', { name: 'Show adult games' });
    expect(confirm).toBeDisabled();

    await userEvent.click(screen.getByRole('checkbox', { name: /18 or older/ }));
    await userEvent.click(confirm);

    await waitFor(() => expect(auth.checkAuth).toHaveBeenCalled());
    const [, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(JSON.parse(init.body as string)).toEqual({ showAdultGames: true, confirmAdult: true });
  });

  it('turns adult games off without a confirmation', async () => {
    auth.user = { id: 'u1', username: 'player', showAdultGames: true };
    const fetchMock = vi.fn(async () => ({ ok: true, status: 200, json: async () => ({}) }));
    vi.stubGlobal('fetch', fetchMock);
    render(<MemoryRouter><AdultContentSection /></MemoryRouter>);

    await userEvent.click(screen.getByRole('button', { name: 'Hide adult games' }));

    const [, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(JSON.parse(init.body as string)).toEqual({ showAdultGames: false, confirmAdult: false });
  });

  it('is not shown to anonymous visitors', () => {
    auth.user = null;
    const { container } = render(<MemoryRouter><AdultContentSection /></MemoryRouter>);
    expect(container).toBeEmptyDOMElement();
  });
});

describe('AdultGameNotice', () => {
  it('offers signed-in users to show the game anyway', async () => {
    const onShow = vi.fn();
    render(<MemoryRouter><AdultGameNotice titleId="t" signedIn onShowAnyway={onShow} /></MemoryRouter>);

    await userEvent.click(screen.getByRole('button', { name: 'Show this game' }));

    expect(onShow).toHaveBeenCalled();
    expect(screen.getByRole('link', { name: 'Turn on adult games' })).toHaveAttribute('href', '/profile#adult-content');
  });

  it('asks anonymous visitors to sign in, without a way around it', () => {
    render(<MemoryRouter><AdultGameNotice titleId="t" signedIn={false} onShowAnyway={vi.fn()} /></MemoryRouter>);

    expect(screen.getByRole('button', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Show this game' })).not.toBeInTheDocument();
  });
});

describe('GameCard adult badge', () => {
  it('marks adult games', () => {
    render(<MemoryRouter><GameCard game={{ id: 'g', name: 'Adult', rating: 0, releaseDate: '2020-01-01', isAdult: true }} /></MemoryRouter>);
    expect(screen.getByText('18+')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /adult content/ })).toBeInTheDocument();
  });
});
