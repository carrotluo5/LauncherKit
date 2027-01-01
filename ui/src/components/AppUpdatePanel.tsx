import { useEffect, useRef, useState, type ReactNode } from 'react';
import { ArrowDownToLine, ExternalLink, RefreshCw } from 'lucide-react';
import { formatBytes } from '../utils/format';

export interface UpdateSourceOption {
  id: string;
  name: string;
  description?: string;
}

export interface AppUpdateSummary {
  currentVersion?: string;
  latestVersion: string | null;
  available: boolean;
  releaseUrl: string | null;
  downloadBytes: number;
  sourceName?: string;
}

export interface AppUpdatePanelProps {
  native: boolean;
  modeBadge?: string;
  sourceLabel?: string;
  sources?: ReadonlyArray<UpdateSourceOption>;
  selectedSourceId?: string;
  onSelectSource?: (id: string) => void;
  extraSourceControl?: ReactNode;
  routeChainText?: string;
  checkingText?: string;
  downloadingText?: string;
  initialUpdate?: AppUpdateSummary | null;
  onUpdateChange?: (update: AppUpdateSummary | null) => void;
  onCheck: () => Promise<AppUpdateSummary>;
  onPrepare: () => Promise<AppUpdateSummary>;
  onInstall: () => Promise<void>;
  onOpenExternal: (url: string) => Promise<void>;
}

export function AppUpdatePanel({
  native,
  modeBadge,
  sourceLabel = '更新下载源',
  sources = [],
  selectedSourceId = '',
  onSelectSource,
  extraSourceControl,
  routeChainText,
  checkingText = '正在检查更新…',
  downloadingText = '正在下载更新…',
  initialUpdate,
  onUpdateChange,
  onCheck,
  onPrepare,
  onInstall,
  onOpenExternal,
}: AppUpdatePanelProps) {
  const [update, setUpdate] = useState<AppUpdateSummary | null>(initialUpdate ?? null);
  const [phase, setPhase] = useState<'idle' | 'checking' | 'downloading' | 'installing'>('idle');
  const [error, setError] = useState('');
  const phaseRef = useRef(phase);
  phaseRef.current = phase;
  const busy = phase !== 'idle';
  const actionClass =
    'inline-flex items-center gap-2 rounded-lg bg-white/[0.07] px-3 py-2 text-xs font-medium text-white transition hover:bg-white/14 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:opacity-45';
  const selectedSource = sources.find((s) => s.id === selectedSourceId) ?? sources[0];

  useEffect(() => {
    if (initialUpdate !== undefined && phaseRef.current === 'idle') {
      setUpdate(initialUpdate);
    }
  }, [initialUpdate]);

  async function handleCheck() {
    setPhase('checking');
    setError('');
    setUpdate(null);
    try {
      const next = await onCheck();
      setUpdate(next);
      onUpdateChange?.(next);
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setPhase('idle');
    }
  }

  async function handleInstall() {
    setPhase('downloading');
    setError('');
    try {
      const prepared = await onPrepare();
      setUpdate(prepared);
      onUpdateChange?.(prepared);
      if (!prepared.available) {
        setPhase('idle');
        return;
      }
      setPhase('installing');
      await onInstall();
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
      setPhase('idle');
    }
  }

  const sourceSuffix = update?.sourceName ? ` · 来源：${update.sourceName}` : '';
  const status = phase === 'checking'
    ? checkingText
    : phase === 'downloading'
      ? downloadingText
      : phase === 'installing'
        ? '正在安装并重启…'
        : update?.available
          ? `发现新版本 v${update.latestVersion}${update.downloadBytes > 0 ? `（${formatBytes(update.downloadBytes)}）` : ''}${sourceSuffix}`
          : update
            ? `已是最新版本${update.sourceName ? `（${update.sourceName}）` : ''}`
            : native
              ? ''
              : '仅桌面端支持在线更新';

  return (
    <section className="w-full rounded-xl bg-white/[0.03] p-4 text-left">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-sm font-semibold text-white">启动器更新</h3>
        {modeBadge && (
          <span className="rounded-md bg-white/8 px-2 py-0.5 text-[11px] font-medium text-zinc-300">
            {modeBadge}
          </span>
        )}
      </div>

      {sources.length > 0 && (
        <div className="mt-3 flex flex-col gap-2">
          <div className="text-[11px] font-medium text-zinc-400">{sourceLabel}</div>
          <div className="flex flex-wrap gap-1.5" role="group" aria-label={sourceLabel}>
            {sources.map((src) => {
              const active = src.id === (selectedSource?.id ?? selectedSourceId);
              return (
                <button
                  key={src.id}
                  type="button"
                  aria-pressed={active}
                  disabled={busy || !onSelectSource}
                  onClick={() => onSelectSource?.(src.id)}
                  className={`rounded-lg border px-2.5 py-1 text-[11px] font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:opacity-45 ${
                    active
                      ? 'border-[var(--accent)] bg-white/12 text-white'
                      : 'border-white/10 bg-white/[0.025] text-zinc-300 hover:border-white/20 hover:text-white'
                  }`}
                >
                  {src.name}
                </button>
              );
            })}
          </div>
          {selectedSource?.description && (
            <p className="text-[11px] leading-4 text-zinc-400">{selectedSource.description}</p>
          )}
          {extraSourceControl}
        </div>
      )}

      {routeChainText && (
        <div className="mt-2 break-words font-mono-tech text-[11px] leading-relaxed text-zinc-400">
          {routeChainText}
        </div>
      )}

      {(status || error) && (
        <p
          role={error ? 'alert' : 'status'}
          className={`mt-3 break-words text-xs ${error ? 'text-red-300' : 'text-zinc-300'}`}
        >
          {error || status}
        </p>
      )}

      <div className="mt-3 flex flex-wrap gap-2">
        <button
          type="button"
          className={actionClass}
          disabled={!native || busy}
          onClick={() => void handleCheck()}
        >
          <RefreshCw className={`h-3.5 w-3.5 ${phase === 'checking' ? 'animate-spin' : ''}`} />
          <span>检查更新</span>
        </button>

        {update?.available && (
          <button
            type="button"
            className="inline-flex items-center gap-2 rounded-lg px-3 py-2 text-xs font-semibold transition hover:brightness-105 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:opacity-45"
            style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
            disabled={busy}
            onClick={() => void handleInstall()}
          >
            <ArrowDownToLine className="h-3.5 w-3.5" />
            <span>立即更新</span>
          </button>
        )}

        {update?.releaseUrl && (
          <button
            type="button"
            className={actionClass}
            onClick={() =>
              void onOpenExternal(update.releaseUrl!).catch((err: unknown) => {
                setError(err instanceof Error ? err.message : String(err));
              })
            }
          >
            <ExternalLink className="h-3.5 w-3.5" />
            <span>更新日志</span>
          </button>
        )}
      </div>
    </section>
  );
}
