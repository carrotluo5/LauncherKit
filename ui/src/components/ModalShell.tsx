import { useId, type ReactNode } from 'react';
import { motion, useIsPresent } from 'framer-motion';
import { X } from 'lucide-react';

export interface ModalShellProps {
  title: string;
  subtitle?: string;
  widthClass?: string;
  onClose: () => void;
  children: ReactNode;
  footer?: ReactNode;
  closeLabel?: string;
}

// The two Bezier control points make y = 1 - (1 - t)^3, matching WPF CubicEase.Out.
const fade = { duration: 0.2, ease: [1 / 3, 1, 2 / 3, 1] as const };

export function ModalBackdrop() {
  return (
    <motion.div
      data-testid="modal-backdrop"
      aria-hidden="true"
      initial={{ opacity: 0 }}
      animate={{ opacity: 1 }}
      exit={{ opacity: 0 }}
      transition={fade}
      className="pointer-events-none absolute inset-0 bg-black/45"
    />
  );
}

export function ModalShell({
  title,
  subtitle,
  widthClass = 'w-[680px]',
  onClose,
  children,
  footer,
  closeLabel = '关闭',
}: ModalShellProps) {
  const titleId = useId();
  const present = useIsPresent();
  return (
    <div
      className="absolute inset-0 flex items-center justify-center p-6"
      onClick={onClose}
      inert={!present}
    >
      <motion.div
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        initial={{ opacity: 0, y: 6 }}
        animate={{ opacity: 1, y: 0 }}
        exit={{ opacity: 0, y: 4 }}
        transition={fade}
        onClick={(e) => e.stopPropagation()}
        className={`flex max-h-[85vh] max-w-[92vw] flex-col overflow-hidden rounded-[16px] hg-dialog ${widthClass}`}
      >
        <div className="flex shrink-0 items-center justify-between border-b border-white/10 px-5 py-4">
          <div className="min-w-0">
            <h2 id={titleId} className="truncate text-base font-bold text-white">{title}</h2>
            {subtitle && (
              <p className="mt-0.5 truncate text-xs text-zinc-400">{subtitle}</p>
            )}
          </div>
          <button
            type="button"
            data-testid="modal-close-button"
            aria-label={closeLabel}
            onClick={onClose}
            className="ml-4 flex h-8 w-8 shrink-0 items-center justify-center rounded-lg text-zinc-400 transition hover:bg-white/10 hover:text-white focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)]"
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        <div className="min-h-0 flex-1 overflow-y-auto p-5">{children}</div>

        {footer && (
          <div className="flex shrink-0 items-center justify-end gap-2.5 border-t border-white/10 bg-black/25 px-5 py-3.5">
            {footer}
          </div>
        )}
      </motion.div>
    </div>
  );
}
