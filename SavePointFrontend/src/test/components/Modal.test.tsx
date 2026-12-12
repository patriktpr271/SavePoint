import { render, screen, fireEvent } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, it, expect, vi } from 'vitest';
import Modal from '../../components/ui/Modal';

describe('Modal', () => {
  it('renders nothing when closed', () => {
    render(
      <Modal open={false} onClose={() => {}}>
        <p>Body</p>
      </Modal>
    );
    expect(screen.queryByText('Body')).not.toBeInTheDocument();
  });

  it('is named by its heading', () => {
    render(
      <Modal open onClose={() => {}} labelledBy="t">
        <h2 id="t">Edit list</h2>
      </Modal>
    );
    expect(screen.getByRole('dialog', { name: 'Edit list' })).toBeInTheDocument();
  });

  it('closes from the close button', async () => {
    const onClose = vi.fn();
    render(
      <Modal open onClose={onClose}>
        <p>Body</p>
      </Modal>
    );
    await userEvent.setup().click(screen.getByRole('button', { name: 'Close' }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('closes on Escape (the dialog cancel event)', () => {
    const onClose = vi.fn();
    render(
      <Modal open onClose={onClose} testId="m">
        <p>Body</p>
      </Modal>
    );
    fireEvent(screen.getByTestId('m'), new Event('cancel', { cancelable: true }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
