import type { ComponentType, CSSProperties, ReactNode } from 'react';
import { Check, Copy, FolderOpen, RefreshCw, Trash2 } from 'lucide-react';
import { ModalShell } from './ModalShell';

export interface KitCheckboxProps {
  checked: boolean;
  onChange: (checked: boolean) => void;
  disabled?: boolean;
  title?: string;
  ariaLabel?: string;
  className?: string;
}

export function KitCheckbox({
  checked,
  onChange,
  disabled,
  title,
  ariaLabel,
  className = '',
}: KitCheckboxProps) {
  return (
    <span className={`relative inline-flex h-[18px] w-[18px] shrink-0 items-center justify-center ${className}`}>
      <input
        type="checkbox"
        checked={checked}
        disabled={disabled}
        title={title}
        aria-label={ariaLabel}
        onChange={(e) => onChange(e.target.checked)}
        className="peer h-[18px] w-[18px] cursor-pointer appearance-none rounded-[5px] border border-white/25 bg-black/35 transition-colors checked:border-transparent checked:bg-[var(--accent)] hover:border-white/45 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:cursor-not-allowed disabled:opacity-45"
      />
      <Check
        aria-hidden="true"
        strokeWidth={3}
        className="pointer-events-none absolute h-3 w-3 opacity-0 transition-opacity peer-checked:opacity-100"
        style={{ color: 'var(--accent-fg)' }}
      />
    </span>
  );
}

export interface SettingsTabSpec<T extends string> {
  id: T;
  label: string;
  icon: ComponentType<{ className?: string; style?: CSSProperties }>;
}

export interface SettingsModalLayoutProps<T extends string> {
  title?: string;
  subtitle?: string;
  widthClass?: string;
  tabs: ReadonlyArray<SettingsTabSpec<T>>;
  activeTab: T;
  onSelectTab: (tab: T) => void;
  onClose: () => void;
  footer?: ReactNode;
  children: ReactNode;
}

export function SettingsModalLayout<T extends string>({
  title = '设置',
  subtitle,
  widthClass = 'w-[860px]',
  tabs,
  activeTab,
  onSelectTab,
  onClose,
  footer,
  children,
}: SettingsModalLayoutProps<T>) {
  return (
    <ModalShell
      title={title}
      subtitle={subtitle}
      widthClass={widthClass}
      onClose={onClose}
      footer={footer}
    >
      <div className="flex h-[min(532px,calc(85vh_-_92px))] flex-col gap-4 sm:flex-row">
        <nav className="flex shrink-0 gap-1 overflow-x-auto sm:w-44 sm:flex-col sm:border-r sm:border-white/10 sm:pr-4">
          {tabs.map((t) => {
            const Icon = t.icon;
            const active = t.id === activeTab;
            return (
              <button
                key={t.id}
                type="button"
                aria-current={active ? 'page' : undefined}
                onClick={() => onSelectTab(t.id)}
                className={`relative flex shrink-0 items-center gap-2.5 rounded-lg px-3 py-2.5 text-left text-[13px] font-medium leading-5 transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] ${
                  active
                    ? 'bg-white/10 text-white'
                    : 'text-zinc-400 hover:bg-white/[0.06] hover:text-zinc-200'
                }`}
              >
                {active && (
                  <span
                    aria-hidden="true"
                    className="hidden sm:block absolute left-0 top-2 bottom-2 w-[3px] rounded-full"
                    style={{ backgroundColor: 'var(--accent)' }}
                  />
                )}
                <Icon
                  className="h-4 w-4 shrink-0"
                  style={active ? { color: 'var(--accent)' } : undefined}
                />
                <span className="whitespace-nowrap">{t.label}</span>
              </button>
            );
          })}
        </nav>

        <div
          key={activeTab}
          className="min-h-0 min-w-0 flex-1 overflow-y-auto overscroll-contain pb-2 pr-2 [scrollbar-gutter:stable]"
        >
          {children}
        </div>
      </div>
    </ModalShell>
  );
}

export function SettingsGroup({
  title,
  description,
  children,
}: {
  title?: string;
  description?: string;
  children: ReactNode;
}) {
  return (
    <section className="flex flex-col gap-1.5">
      {(title || description) && (
        <div className="flex flex-col gap-0.5 px-1">
          {title && <h3 className="text-xs font-semibold text-zinc-300">{title}</h3>}
          {description && <p className="text-[11px] leading-4 text-zinc-400">{description}</p>}
        </div>
      )}
      <div className="divide-y divide-white/8 overflow-hidden rounded-xl border border-white/10 bg-white/[0.025]">
        {children}
      </div>
    </section>
  );
}

const BADGE_TONE_CLASS = {
  neutral: 'bg-white/8 text-zinc-300',
  success: 'bg-emerald-500/18 text-emerald-300',
  warn: 'bg-amber-500/18 text-amber-200',
} as const;

export function SettingsToggle({
  title,
  checked,
  onChange,
  badge,
  badgeTone = 'neutral',
  description,
  disabled,
  action,
}: {
  title: string;
  checked: boolean;
  onChange: (val: boolean) => void;
  badge?: string;
  badgeTone?: 'neutral' | 'success' | 'warn';
  description?: string;
  disabled?: boolean;
  action?: ReactNode;
}) {
  return (
    <div
      className={`flex min-h-[42px] items-center justify-between gap-4 px-3.5 py-2 transition-colors hover:bg-white/[0.04] focus-within:bg-white/[0.04] ${
        disabled ? 'opacity-55' : ''
      }`}
    >
      <label
        className={`flex min-w-0 flex-1 items-center justify-between gap-4 ${
          disabled ? 'cursor-not-allowed' : 'cursor-pointer'
        }`}
      >
        <span className="min-w-0">
          <span className="flex flex-wrap items-center gap-x-2 gap-y-1 text-[13px] font-medium leading-5 text-zinc-100">
            <span>{title}</span>
            {badge && (
              <span
                className={`shrink-0 whitespace-nowrap rounded-md px-1.5 text-[11px] font-normal leading-[18px] ${BADGE_TONE_CLASS[badgeTone]}`}
              >
                {badge}
              </span>
            )}
          </span>
          {description && (
            <span className="mt-0.5 block text-xs leading-[18px] text-zinc-400">{description}</span>
          )}
        </span>

        <span className="flex shrink-0 items-center gap-2.5">
          {action && <span onClick={(e) => e.preventDefault()}>{action}</span>}
          <input
            type="checkbox"
            checked={checked}
            disabled={disabled}
            onChange={(e) => onChange(e.target.checked)}
            className="h-5 w-9 shrink-0 cursor-pointer appearance-none rounded-full bg-white/20 p-[3px] transition-colors before:block before:size-3.5 before:rounded-full before:bg-zinc-100 before:shadow-sm before:transition-transform checked:bg-[var(--accent)] checked:before:translate-x-4 checked:before:bg-[var(--accent-fg)] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:cursor-not-allowed motion-reduce:before:transition-none"
          />
        </span>
      </label>
    </div>
  );
}

export interface SettingsSegmentOption<T extends string> {
  value: T;
  label: string;
  description?: string;
}

export function SettingsSegmented<T extends string>({
  title,
  value,
  options,
  onChange,
  badge,
  badgeTone = 'neutral',
  description,
  disabled,
}: {
  title: string;
  value: T;
  options: ReadonlyArray<SettingsSegmentOption<T>>;
  onChange: (value: T) => void;
  badge?: string;
  badgeTone?: 'neutral' | 'success' | 'warn';
  description?: string;
  disabled?: boolean;
}) {
  const activeOption = options.find((o) => o.value === value);
  const resolvedDescription = description ?? activeOption?.description;

  return (
    <div
      className={`flex min-h-[44px] flex-wrap items-center justify-between gap-3 px-3.5 py-2 transition-colors hover:bg-white/[0.04] ${
        disabled ? 'opacity-55' : ''
      }`}
    >
      <div className="min-w-[180px] flex-1">
        <div className="flex flex-wrap items-center gap-x-2 gap-y-1 text-[13px] font-medium leading-5 text-zinc-100">
          <span>{title}</span>
          {badge && (
            <span
              className={`shrink-0 whitespace-nowrap rounded-md px-1.5 text-[11px] font-normal leading-[18px] ${BADGE_TONE_CLASS[badgeTone]}`}
            >
              {badge}
            </span>
          )}
        </div>
        {resolvedDescription && (
          <p className="mt-0.5 text-xs leading-[18px] text-zinc-400">{resolvedDescription}</p>
        )}
      </div>

      <div
        role="radiogroup"
        aria-label={title}
        className="inline-flex shrink-0 items-center rounded-lg border border-white/10 bg-black/35 p-0.5"
      >
        {options.map((opt) => {
          const active = opt.value === value;
          return (
            <button
              key={opt.value}
              type="button"
              role="radio"
              aria-checked={active}
              disabled={disabled}
              onClick={() => onChange(opt.value)}
              className={`whitespace-nowrap rounded-[6px] px-2.5 py-1 text-xs transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:cursor-not-allowed ${
                active
                  ? 'font-bold shadow-sm'
                  : 'font-medium text-zinc-300 hover:bg-white/8 hover:text-white'
              }`}
              style={
                active
                  ? { backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }
                  : undefined
              }
            >
              {opt.label}
            </button>
          );
        })}
      </div>
    </div>
  );
}

export function SettingsActionRow({
  title,
  description,
  monospace,
  actions,
}: {
  title: string;
  description?: string;
  monospace?: boolean;
  actions: ReactNode;
}) {
  return (
    <div className="flex min-h-[42px] items-center justify-between gap-4 px-3.5 py-2 transition-colors hover:bg-white/[0.04]">
      <div className="min-w-0 flex-1">
        <div className="text-[13px] font-medium leading-5 text-zinc-100">{title}</div>
        {description && (
          <div
            title={description}
            className={`mt-0.5 truncate text-xs leading-[18px] text-zinc-400 ${
              monospace ? 'font-mono-tech text-[11px]' : ''
            }`}
          >
            {description}
          </div>
        )}
      </div>
      <div className="flex shrink-0 items-center gap-2">{actions}</div>
    </div>
  );
}

export interface AccentSwatchOption<T extends string> {
  id: T;
  label: string;
  swatch: string;
  description?: string;
}

export function AccentSwatchGrid<T extends string>({
  title = '主题强调色',
  value,
  options,
  onChange,
}: {
  title?: string;
  value: T;
  options: ReadonlyArray<AccentSwatchOption<T>>;
  onChange: (value: T) => void;
}) {
  return (
    <div className="flex flex-col gap-2">
      {title && <h3 className="px-1 text-xs font-semibold text-zinc-300">{title}</h3>}
      <div className="grid grid-cols-3 gap-2.5">
        {options.map((opt) => {
          const active = value === opt.id;
          return (
            <button
              key={opt.id}
              type="button"
              aria-pressed={active}
              onClick={() => onChange(opt.id)}
              className={`flex flex-col items-start gap-2 rounded-xl border p-3 text-left transition ${
                active
                  ? 'border-[var(--accent)] bg-white/10'
                  : 'border-white/10 bg-white/[0.025] hover:border-white/22 hover:bg-white/[0.05]'
              }`}
            >
              <span
                className="h-4 w-10 rounded"
                style={{ background: opt.swatch }}
              />
              <div className="min-w-0">
                <div className="text-xs font-semibold text-white">{opt.label}</div>
                {opt.description && (
                  <div className="mt-0.5 text-[11px] leading-4 text-zinc-400">{opt.description}</div>
                )}
              </div>
            </button>
          );
        })}
      </div>
    </div>
  );
}

export function LogsViewer({
  logsDir,
  logsText,
  emptyText = '暂无日志输出。',
  onRefresh,
  onCopy,
  onClear,
  onOpenDir,
}: {
  logsDir?: string;
  logsText: string;
  emptyText?: string;
  onRefresh: () => void;
  onCopy?: () => void;
  onClear?: () => void;
  onOpenDir: () => void;
}) {
  const btnClass =
    'flex items-center gap-1 rounded-lg border border-white/12 bg-white/5 px-2.5 py-1.5 text-xs text-zinc-200 transition hover:bg-white/10 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)]';

  return (
    <div className="flex h-full flex-col gap-3">
      <div className="flex items-center justify-between gap-3">
        <span
          className="min-w-0 truncate font-mono-tech text-xs text-zinc-400"
          title={logsDir || undefined}
        >
          {logsDir || '运行日志'}
        </span>
        <div className="flex shrink-0 items-center gap-2">
          <button type="button" onClick={onRefresh} className={btnClass}>
            <RefreshCw className="h-3.5 w-3.5" />
            <span>刷新</span>
          </button>
          {onCopy && (
            <button type="button" onClick={onCopy} className={btnClass}>
              <Copy className="h-3.5 w-3.5" />
              <span>复制</span>
            </button>
          )}
          {onClear && (
            <button type="button" onClick={onClear} className={btnClass}>
              <Trash2 className="h-3.5 w-3.5" />
              <span>清空</span>
            </button>
          )}
          <button type="button" onClick={onOpenDir} className={btnClass}>
            <FolderOpen className="h-3.5 w-3.5" />
            <span>打开目录</span>
          </button>
        </div>
      </div>
      <pre className="min-h-0 flex-1 overflow-auto whitespace-pre-wrap break-all rounded-xl border border-white/10 bg-black/55 p-3 font-mono-tech text-[11px] leading-relaxed text-zinc-300">
        {logsText || emptyText}
      </pre>
    </div>
  );
}
