import React from 'react';
import Modal from './ui/Modal';

export interface ListFormValues {
  name: string;
  description?: string;
  isPublic: boolean;
}

interface ListFormModalProps {
  open: boolean;
  mode: 'create' | 'edit';
  values: ListFormValues;
  onChange: (values: ListFormValues) => void;
  onSubmit: () => void;
  onClose: () => void;
  /** The server's answer when saving failed (e.g. the content check rejected the name). */
  error?: string | null;
  /** Built-in lists keep their name: only the description and visibility can change. */
  nameLocked?: boolean;
}

/** Create or edit a list's name, description and visibility. */
const ListFormModal: React.FC<ListFormModalProps> = ({ open, mode, values, onChange, onSubmit, onClose, error, nameLocked }) => {
  const titleId = `list-form-${mode}`;
  const canSubmit = values.name.trim().length > 0;

  return (
    <Modal open={open} onClose={onClose} labelledBy={titleId} className="max-w-md">
      <form
        className="p-6 sm:p-8"
        onSubmit={(e) => {
          e.preventDefault();
          if (canSubmit) onSubmit();
        }}
      >
        <h2 id={titleId} className="text-xl font-bold">
          {mode === 'create' ? 'New list' : 'Edit list'}
        </h2>

        <div className="mt-6 space-y-4">
          <div>
            <label htmlFor={`${titleId}-name`} className="mb-1.5 block text-sm font-medium">Name</label>
            <input
              id={`${titleId}-name`}
              data-autofocus
              type="text"
              className="input w-full"
              value={values.name}
              maxLength={100}
              onChange={(e) => onChange({ ...values, name: e.target.value })}
              placeholder="e.g. Co-op games for the weekend"
              required
              disabled={nameLocked}
              aria-describedby={nameLocked ? `${titleId}-name-hint` : undefined}
            />
            {nameLocked && (
              <p id={`${titleId}-name-hint`} className="mt-1 text-xs text-muted">Built-in lists keep their name.</p>
            )}
          </div>

          <div>
            <label htmlFor={`${titleId}-desc`} className="mb-1.5 block text-sm font-medium">
              Description <span className="font-normal text-muted">(optional)</span>
            </label>
            <textarea
              id={`${titleId}-desc`}
              className="textarea min-h-24 w-full"
              value={values.description || ''}
              onChange={(e) => onChange({ ...values, description: e.target.value })}
              placeholder="What ties these games together?"
            />
          </div>

          <label className="flex cursor-pointer items-start gap-3 rounded-field border border-base-300 p-3">
            <input
              type="checkbox"
              className="toggle toggle-primary toggle-sm mt-0.5"
              checked={values.isPublic}
              onChange={(e) => onChange({ ...values, isPublic: e.target.checked })}
            />
            <span>
              <span className="block text-sm font-medium">Public list</span>
              <span className="block text-xs text-muted">
                Anyone can find it under Community lists and vote on it.
              </span>
            </span>
          </label>
        </div>

        {error && (
          <div role="alert" className="alert alert-error mt-5 text-sm">
            <span>{error}</span>
          </div>
        )}

        <div className="mt-7 flex justify-end gap-2">
          <button type="button" className="btn btn-ghost" onClick={onClose}>
            Cancel
          </button>
          <button type="submit" className="btn btn-primary" disabled={!canSubmit}>
            {mode === 'create' ? 'Create list' : 'Save changes'}
          </button>
        </div>
      </form>
    </Modal>
  );
};

export default ListFormModal;
