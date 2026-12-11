import { render, screen } from '@testing-library/react';
import { describe, it, expect } from 'vitest';
import ListFormModal from '../../components/ListFormModal';

const values = { name: 'Finished', description: '', isPublic: false };
const noop = () => {};

describe('ListFormModal', () => {
  it('shows the server error inside the form', () => {
    render(
      <ListFormModal open mode="create" values={values} onChange={noop} onSubmit={noop} onClose={noop}
        error="The list name contains language that isn't allowed here. Please rephrase it." />
    );
    expect(screen.getByRole('alert')).toHaveTextContent("isn't allowed here");
  });

  it('shows no alert without an error', () => {
    render(<ListFormModal open mode="create" values={values} onChange={noop} onSubmit={noop} onClose={noop} />);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('locks the name of a built-in list but keeps visibility editable', () => {
    render(<ListFormModal open mode="edit" values={values} onChange={noop} onSubmit={noop} onClose={noop} nameLocked />);
    expect(screen.getByLabelText('Name')).toBeDisabled();
    expect(screen.getByText('Built-in lists keep their name.')).toBeInTheDocument();
    expect(screen.getByRole('checkbox')).toBeEnabled();
  });
});
