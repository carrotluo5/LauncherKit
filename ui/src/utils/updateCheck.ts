export interface StartupUpdateCheckOptions<
  T extends { available: boolean; latestVersion: string | null },
> {
  enabled: boolean;
  delayMs?: number;
  check: () => Promise<T>;
  onAvailable: (info: T) => void;
}

export function scheduleStartupUpdateCheck<
  T extends { available: boolean; latestVersion: string | null },
>(options: StartupUpdateCheckOptions<T>): () => void {
  if (!options.enabled) {
    return () => {};
  }

  let cancelled = false;
  const delayMs = options.delayMs ?? 1500;

  const timer = setTimeout(() => {
    if (cancelled) return;
    void options
      .check()
      .then((result) => {
        if (cancelled) return;
        if (result?.available && result.latestVersion) {
          options.onAvailable(result);
        }
      })
      .catch(() => {
        // Silent background check: ignore network/offline failures on startup.
      });
  }, delayMs);

  return () => {
    cancelled = true;
    clearTimeout(timer);
  };
}
