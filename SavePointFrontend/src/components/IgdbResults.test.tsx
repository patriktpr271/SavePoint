import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import IgdbResults from './IgdbResults';
import * as api from '../lib/igdbFallback';

const games: api.IgdbSearchHit[] = [
  { igdbId: 1, name: 'Clockwork Aquario', coverUrl: null, releaseYear: 2021 },
  { igdbId: 2, name: 'Pulstar', coverUrl: null, releaseYear: 1995 },
];

describe('IgdbResults', () => {
  afterEach(() => vi.restoreAllMocks());

  it('shows a quiet line while searching', () => {
    render(<IgdbResults games={[]} loading onPicked={vi.fn()} />);

    expect(screen.getByText('Searching IGDB…')).toBeInTheDocument();
  });

  it('renders nothing with no games and no search running', () => {
    const { container } = render(<IgdbResults games={[]} loading={false} onPicked={vi.fn()} />);

    expect(container).toBeEmptyDOMElement();
  });

  it('lists the games under its heading', () => {
    render(<IgdbResults games={games} loading={false} onPicked={vi.fn()} />);

    expect(screen.getByRole('heading', { name: 'Not in SavePoint yet' })).toBeInTheDocument();
    expect(screen.getByText('From IGDB. Picking one adds it to SavePoint.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Clockwork Aquario/ })).toHaveTextContent('2021');
    expect(screen.getAllByRole('button')).toHaveLength(2);
  });

  it('imports the picked game, then hands it on', async () => {
    let finish: (id: string) => void = () => {};
    vi.spyOn(api, 'importIgdbGame').mockImplementation(() => new Promise((resolve) => { finish = resolve; }));
    const onPicked = vi.fn();
    render(<IgdbResults games={games} loading={false} onPicked={onPicked} />);

    await userEvent.click(screen.getByRole('button', { name: /Clockwork Aquario/ }));
    expect(api.importIgdbGame).toHaveBeenCalledWith(1);
    expect(screen.getByRole('button', { name: /Pulstar/ })).toBeDisabled();

    finish('new-id');
    await waitFor(() => expect(onPicked).toHaveBeenCalledWith(api.toGameCard(games[0], 'new-id')));
  });

  it('shows an error on the row when the import fails', async () => {
    vi.spyOn(api, 'importIgdbGame').mockRejectedValue(new Error('429'));
    const onPicked = vi.fn();
    render(<IgdbResults games={games} loading={false} onPicked={onPicked} />);

    await userEvent.click(screen.getByRole('button', { name: /Pulstar/ }));

    expect(await screen.findByText("Couldn't add this game. Try again.")).toBeInTheDocument();
    expect(screen.getAllByText("Couldn't add this game. Try again.")).toHaveLength(1);
    expect(screen.getByRole('button', { name: /Clockwork Aquario/ })).toBeEnabled();
    expect(onPicked).not.toHaveBeenCalled();
  });
});
