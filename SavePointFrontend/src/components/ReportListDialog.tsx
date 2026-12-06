import React, { useEffect, useId, useState } from 'react';
import Modal from './ui/Modal';

export type ReportReason = 'Offensive' | 'Spam' | 'Other';

const REASONS: { value: ReportReason; label: string; hint: string }[] = [
  { value: 'Offensive', label: 'Offensive', hint: 'Slurs, insults or hateful text in the name or description' },
  { value: 'Spam', label: 'Spam', hint: 'Advertising, links or junk' },
  { value: 'Other', label: 'Something else', hint: 'Tell us what’s wrong in the note' },
];

const NOTE_MAX = 300;

interface ReportListDialogProps {
  listId: string;
  open: boolean;
  onClose: () => void;
  /** Called after the report was saved, or when the server says this user already reported it. */
  onReported: () => void;
}

const ReportListDialog: React.FC<ReportListDialogProps> = ({ listId, open, onClose, onReported }) => {
  const titleId = useId();
  const [reason, setReason] = useState<ReportReason | null>(null);
  const [note, setNote] = useState('');
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (open) {
      setReason(null);
      setNote('');
      setError(null);
    }
  }, [open]);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reason || sending) return;
    setSending(true);
    setError(null);
    try {
      const response = await fetch(`/api/List/${listId}/report`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        credentials: 'include',
        body: JSON.stringify({ reason, note: note.trim() || null }),
      });
      if (response.ok || response.status === 409) {
        onReported();
        return;
      }
      setError('Couldn’t send the report. Try again in a moment.');
    } catch {
      setError('Couldn’t send the report. Check your connection and try again.');
    } finally {
      setSending(false);
    }
  };

  return (
    <Modal open={open} onClose={onClose} labelledBy={titleId} className="max-w-md">
      <form className="p-6 sm:p-8" onSubmit={submit}>
        <h2 id={titleId} className="text-xl font-bold">Report this list</h2>
        <p className="mt-1 text-sm text-muted">An admin will look at it. The owner won’t see who reported it.</p>

        <fieldset className="mt-6 space-y-2">
          <legend className="mb-1.5 block text-sm font-medium">What’s wrong with it?</legend>
          {REASONS.map((r) => (
            <label key={r.value} className="flex cursor-pointer items-start gap-3 rounded-field border border-base-300 p-3">
              <input
                type="radio"
                name="report-reason"
                className="radio radio-sm mt-0.5"
                value={r.value}
                checked={reason === r.value}
                onChange={() => setReason(r.value)}
              />
              <span>
                <span className="block text-sm font-medium">{r.label}</span>
                <span className="block text-xs text-muted">{r.hint}</span>
              </span>
            </label>
          ))}
        </fieldset>

        <div className="mt-4">
          <label htmlFor={`${titleId}-note`} className="mb-1.5 block text-sm font-medium">
            Note <span className="font-normal text-muted">(optional)</span>
          </label>
          <textarea
            id={`${titleId}-note`}
            className="textarea min-h-20 w-full"
            maxLength={NOTE_MAX}
            value={note}
            onChange={(e) => setNote(e.target.value)}
          />
        </div>

        {error && <p role="alert" className="mt-3 text-sm text-error">{error}</p>}

        <div className="mt-7 flex justify-end gap-2">
          <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={!reason || sending}>
            {sending ? 'Sending…' : 'Send report'}
          </button>
        </div>
      </form>
    </Modal>
  );
};

export default ReportListDialog;
