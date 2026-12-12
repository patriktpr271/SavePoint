import React from 'react';
import { Check, AlertTriangle } from 'lucide-react';
import { useTracking } from '../../contexts/TrackingContext';

/**
 * Bottom-corner status, like a game's autosave icon: a spinning disc while saving,
 * then a short confirmation. Announced to screen readers through a live region.
 */
const SaveIndicator: React.FC = () => {
  const { saveState } = useTracking();
  const visible = saveState.kind !== 'idle';

  return (
    <div
      role="status"
      aria-live="polite"
      className={`pointer-events-none fixed bottom-4 right-4 z-[70] transition-all duration-200 sm:bottom-6 sm:right-6 ${
        visible ? 'translate-y-0 opacity-100' : 'translate-y-2 opacity-0'
      }`}
    >
      {visible && (
        <div
          className={`flex max-w-sm items-center gap-3 rounded-[var(--radius-field)] border px-3.5 py-2.5 text-sm shadow-lg ${
            saveState.kind === 'error'
              ? 'border-error/50 bg-base-100 text-base-content'
              : 'border-base-300 bg-base-100 text-base-content'
          }`}
        >
          {saveState.kind === 'saving' && (
            <>
              <svg viewBox="0 0 20 20" className="size-4 shrink-0 animate-[save-spin_0.9s_linear_infinite]" aria-hidden="true">
                <circle cx="10" cy="10" r="8" fill="none" stroke="currentColor" strokeOpacity=".25" strokeWidth="2.5" />
                <path d="M10 2a8 8 0 0 1 8 8" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" />
              </svg>
              <span>Saving…</span>
            </>
          )}
          {saveState.kind === 'saved' && (
            <>
              <Check size={16} className="shrink-0 text-accent" aria-hidden="true" />
              <span>{saveState.message}</span>
            </>
          )}
          {saveState.kind === 'error' && (
            <>
              <AlertTriangle size={16} className="shrink-0 text-error" aria-hidden="true" />
              <span>{saveState.message}</span>
            </>
          )}
        </div>
      )}
    </div>
  );
};

export default SaveIndicator;
