import React, { createContext, useCallback, useContext, useRef, useState } from 'react';
import Modal from '../components/ui/Modal';

interface ConfirmOptions {
  title: string;
  body?: string;
  /** Button text naming the action, e.g. "Delete list". */
  confirmLabel: string;
  danger?: boolean;
}

type Confirm = (options: ConfirmOptions) => Promise<boolean>;

const ConfirmContext = createContext<Confirm | null>(null);

/** In-app replacement for window.confirm(), styled like the rest of SavePoint. */
export const ConfirmProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [options, setOptions] = useState<ConfirmOptions | null>(null);
  const resolver = useRef<((value: boolean) => void) | undefined>(undefined);

  const confirm = useCallback<Confirm>((opts) => {
    setOptions(opts);
    return new Promise<boolean>((resolve) => {
      resolver.current = resolve;
    });
  }, []);

  const finish = (value: boolean) => {
    resolver.current?.(value);
    resolver.current = undefined;
    setOptions(null);
  };

  return (
    <ConfirmContext.Provider value={confirm}>
      {children}
      <Modal open={options !== null} onClose={() => finish(false)} labelledBy="confirm-title" className="max-w-sm" hideCloseButton>
        {options && (
          <div className="p-6">
            <h2 id="confirm-title" className="text-2xl">{options.title}</h2>
            {options.body && <p className="mt-2 text-sm text-base-content/70">{options.body}</p>}
            <div className="mt-6 flex justify-end gap-2">
              <button type="button" className="btn btn-ghost" onClick={() => finish(false)} data-autofocus>
                Cancel
              </button>
              <button type="button" className={`btn ${options.danger ? 'btn-error' : 'btn-primary'}`} onClick={() => finish(true)}>
                {options.confirmLabel}
              </button>
            </div>
          </div>
        )}
      </Modal>
    </ConfirmContext.Provider>
  );
};

/** Falls back to window.confirm outside the provider (e.g. isolated tests). */
export const useConfirm = (): Confirm => {
  const ctx = useContext(ConfirmContext);
  return ctx ?? (async (o) => window.confirm(`${o.title}${o.body ? `\n\n${o.body}` : ''}`));
};
