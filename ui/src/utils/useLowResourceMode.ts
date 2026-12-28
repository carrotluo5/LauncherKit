import { useEffect, useState, useSyncExternalStore } from 'react';

export interface WindowActivityState {
  hidden?: boolean;
  minimized?: boolean;
  gameRunning?: boolean;
}

export interface LowResourceModeOptions {
  /** User preference enabling low-resource mode while a game is running. */
  enabled: boolean;
  /** Whether any managed game process is currently running (DOM-focus mode). */
  gameRunning?: boolean;
  /** Optional host-reported window activity subscription. */
  subscribeActivity?: (listener: (state: WindowActivityState) => void) => () => void;
  /** Watch DOM focus and visibility when `subscribeActivity` is not provided. Defaults to true. */
  useDomFocus?: boolean;
}

function watchFocus(onChange: () => void): () => void {
  if (typeof window === 'undefined' || typeof document === 'undefined') {
    return () => {};
  }
  window.addEventListener('focus', onChange);
  window.addEventListener('blur', onChange);
  document.addEventListener('visibilitychange', onChange);
  return () => {
    window.removeEventListener('focus', onChange);
    window.removeEventListener('blur', onChange);
    document.removeEventListener('visibilitychange', onChange);
  };
}

const isBackground = (): boolean =>
  typeof document !== 'undefined' && (document.hidden || !document.hasFocus());
const noopSubscribe = () => () => {};
const alwaysFalse = () => false;

/** Track whether the window is hidden or unfocused while `active` is true. */
export function useWindowBackgroundMode(active: boolean): boolean {
  return useSyncExternalStore(
    active ? watchFocus : noopSubscribe,
    active ? isBackground : alwaysFalse,
    alwaysFalse,
  );
}

/**
 * Unifies DOM-focus low-resource detection and host-event window activity reporting.
 * - With `subscribeActivity`: returns true when hidden, minimized, or (`enabled && activity.gameRunning`).
 * - Without `subscribeActivity`: returns true when `enabled && gameRunning` and the document is hidden or unfocused.
 */
export function useLowResourceMode(options: LowResourceModeOptions): boolean {
  const { enabled, gameRunning = false, subscribeActivity, useDomFocus = true } = options;
  const [activity, setActivity] = useState<{ hidden: boolean; minimized: boolean; gameRunning: boolean }>({
    hidden: false,
    minimized: false,
    gameRunning: false,
  });

  useEffect(() => {
    if (!subscribeActivity) return;
    return subscribeActivity((next) => {
      setActivity({
        hidden: Boolean(next.hidden),
        minimized: Boolean(next.minimized),
        gameRunning: Boolean(next.gameRunning),
      });
    });
  }, [subscribeActivity]);

  const domBackground = useWindowBackgroundMode(!subscribeActivity && useDomFocus && enabled && gameRunning);

  if (subscribeActivity) {
    return activity.hidden || activity.minimized || (enabled && activity.gameRunning);
  }
  return domBackground;
}
