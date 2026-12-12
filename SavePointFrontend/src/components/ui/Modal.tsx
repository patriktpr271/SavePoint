import React, { useEffect, useRef } from 'react';
import { X } from 'lucide-react';

interface ModalProps {
  open: boolean;
  onClose: () => void;
  children: React.ReactNode;
  /** id of the element that names the dialog (usually its heading) */
  labelledBy?: string;
  /** Extra classes for the modal box, e.g. a max width */
  className?: string;
  testId?: string;
  /** Hide the built-in close button when the content brings its own */
  hideCloseButton?: boolean;
}

/**
 * A real <dialog> opened with showModal(): Escape closes it, focus stays inside,
 * and the rest of the page is inert while it is open.
 */
const Modal: React.FC<ModalProps> = ({
  open,
  onClose,
  children,
  labelledBy,
  className = 'max-w-lg',
  testId,
  hideCloseButton = false,
}) => {
  const ref = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    const dialog = ref.current;
    if (!open || !dialog) return;
    // Remember what had focus so it can be restored when the dialog closes.
    const trigger = document.activeElement as HTMLElement | null;
    if (typeof dialog.showModal === 'function') {
      if (!dialog.open) dialog.showModal();
    } else {
      dialog.setAttribute('open', '');
    }
    // daisyUI fades the dialog in from visibility:hidden, and hidden elements can't take
    // focus, so retry briefly until focus lands inside.
    // A field marked data-autofocus wins; otherwise the close button.
    let attempts = 0;
    let timer = 0;
    const focusInside = () => {
      if (dialog.contains(document.activeElement)) return;
      const target =
        dialog.querySelector<HTMLElement>('[data-autofocus]') ??
        dialog.querySelector<HTMLElement>('button[aria-label="Close"]') ??
        dialog.querySelector<HTMLElement>('button');
      target?.focus();
      if (!dialog.contains(document.activeElement) && ++attempts < 10) {
        timer = window.setTimeout(focusInside, 40);
      }
    };
    timer = window.setTimeout(focusInside, 0);
    return () => {
      window.clearTimeout(timer);
      if (typeof dialog.close === 'function' && dialog.open) dialog.close();
      if (trigger && document.contains(trigger)) trigger.focus();
    };
  }, [open]);

  if (!open) return null;

  return (
    <dialog
      ref={ref}
      className="modal backdrop:bg-base-200/70 backdrop:backdrop-blur-sm"
      aria-labelledby={labelledBy}
      data-testid={testId}
      onCancel={(e) => {
        e.preventDefault();
        onClose();
      }}
    >
      <div className={`modal-box relative w-full border border-base-300 bg-base-100 p-0 ${className}`}>
        {!hideCloseButton && (
          <button
            type="button"
            className="btn btn-square btn-ghost btn-sm absolute right-3 top-3 z-10"
            aria-label="Close"
            onClick={onClose}
          >
            <X size={18} />
          </button>
        )}
        {children}
      </div>
      <div className="modal-backdrop" onClick={onClose} aria-hidden="true" />
    </dialog>
  );
};

export default Modal;
