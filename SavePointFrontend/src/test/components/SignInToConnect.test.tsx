import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, it, expect, vi, afterEach } from 'vitest';
import SignInToConnect from '../../components/SignInToConnect';

describe('SignInToConnect', () => {
  afterEach(() => vi.restoreAllMocks());

  it('names the platform', () => {
    render(<SignInToConnect platform="Steam" />);
    expect(screen.getByText('Sign in to connect your Steam library')).toBeInTheDocument();
  });

  it('asks the navbar to open the sign-in window', async () => {
    const spy = vi.spyOn(window, 'dispatchEvent');
    render(<SignInToConnect platform="Steam" />);
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));
    expect(spy.mock.calls.some(([e]) => e.type === 'savepoint:open-sign-in')).toBe(true);
  });
});
