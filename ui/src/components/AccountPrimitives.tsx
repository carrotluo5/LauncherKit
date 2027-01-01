import { Check, Edit3, Plus, Save, Star, Trash2, Upload } from 'lucide-react';
import { KitCheckbox } from './SettingsLayout';

export interface AccountSlotBadge {
  label: string;
  tone?: 'accent' | 'success' | 'info' | 'neutral' | 'plain';
}

export function AccountAddBar({
  value,
  onChange,
  onSubmit,
  placeholder,
  buttonLabel = '添加账号槽位',
  disabled,
}: {
  value: string;
  onChange: (value: string) => void;
  onSubmit: () => void;
  placeholder: string;
  buttonLabel?: string;
  disabled?: boolean;
}) {
  const canSubmit = !disabled && Boolean(value.trim());

  return (
    <div className="flex items-center gap-2.5">
      <input
        type="text"
        value={value}
        onChange={(e) => onChange(e.target.value)}
        onKeyDown={(e) => {
          if (e.key === 'Enter' && canSubmit) onSubmit();
        }}
        placeholder={placeholder}
        className="min-w-0 flex-1 rounded-xl border border-white/15 bg-black/40 px-3.5 py-2.5 text-sm text-white placeholder:text-zinc-400 outline-none transition focus:border-white/40"
      />
      <button
        type="button"
        disabled={!canSubmit}
        onClick={onSubmit}
        className={`flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-xl px-4 py-2.5 text-sm font-semibold transition focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] ${
          canSubmit
            ? 'hover:brightness-110'
            : 'cursor-not-allowed bg-white/10 text-zinc-400'
        }`}
        style={
          canSubmit
            ? {
                backgroundColor: 'var(--accent)',
                color: 'var(--accent-fg)',
              }
            : undefined
        }
      >
        <Plus className="h-4 w-4" />
        <span>{buttonLabel}</span>
      </button>
    </div>
  );
}

const SLOT_BADGE_CLASS = {
  success: 'bg-emerald-500/15 text-emerald-300',
  info: 'bg-sky-500/15 text-sky-200',
  neutral: 'bg-zinc-700/50 text-zinc-300',
} as const;

export function AccountSlotRow({
  remark,
  subtitle,
  subtitleTitle,
  enabled,
  enabledTitle = '在启动栏账号列表中显示',
  onToggleEnabled,
  toggleDisabled,
  badges = [],
  isDefault,
  isEditing,
  editingText,
  onEditingTextChange,
  onStartEdit,
  onSubmitEdit,
  onCancelEdit,
  backupLabel = '记录当前登录',
  backupTitle = '保存当前游戏登录态到此槽位',
  backupDisabled,
  onBackup,
  hasSnapshot,
  applyLabel = '应用',
  applyTitle = '立即切换到此账号',
  applyDisabled,
  onApply,
  defaultDisabled,
  onSetDefault,
  isConfirmDelete,
  onRequestDelete,
  onConfirmDelete,
  onCancelDelete,
}: {
  remark: string;
  subtitle?: string;
  subtitleTitle?: string;
  enabled: boolean;
  enabledTitle?: string;
  onToggleEnabled: (enabled: boolean) => void;
  toggleDisabled?: boolean;
  badges?: ReadonlyArray<AccountSlotBadge>;
  isDefault: boolean;
  isEditing: boolean;
  editingText: string;
  onEditingTextChange: (text: string) => void;
  onStartEdit: () => void;
  onSubmitEdit: () => void;
  onCancelEdit: () => void;
  backupLabel?: string;
  backupTitle?: string;
  backupDisabled?: boolean;
  onBackup: () => void;
  hasSnapshot: boolean;
  applyLabel?: string;
  applyTitle?: string;
  applyDisabled?: boolean;
  onApply?: () => void;
  defaultDisabled?: boolean;
  onSetDefault: () => void;
  isConfirmDelete: boolean;
  onRequestDelete: () => void;
  onConfirmDelete: () => void;
  onCancelDelete: () => void;
}) {
  return (
    <div className="flex items-center justify-between gap-3 px-4 py-3 transition-colors hover:bg-white/[0.04]">
      <div className="flex min-w-0 flex-1 items-center gap-3">
        <KitCheckbox
          checked={enabled}
          disabled={toggleDisabled}
          title={enabledTitle}
          ariaLabel={enabledTitle}
          onChange={onToggleEnabled}
        />

        {isEditing ? (
          <div className="flex min-w-0 flex-1 items-center gap-1.5">
            <input
              type="text"
              value={editingText}
              onChange={(e) => onEditingTextChange(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  onSubmitEdit();
                } else if (e.key === 'Escape') {
                  e.preventDefault();
                  e.stopPropagation();
                  onCancelEdit();
                }
              }}
              autoFocus
              className="min-w-0 flex-1 rounded-lg border border-white/25 bg-black/50 px-2.5 py-1 text-sm text-white outline-none focus:border-white/45"
            />
            <button
              type="button"
              onClick={onSubmitEdit}
              className="shrink-0 rounded-lg bg-emerald-500/20 p-1.5 text-emerald-300 hover:bg-emerald-500/30"
              title="保存备注"
            >
              <Check className="h-3.5 w-3.5" />
            </button>
          </div>
        ) : (
          <div className="min-w-0 flex-1">
            <div className="flex min-w-0 items-center gap-2">
              <span className="truncate text-sm font-medium text-white" title={remark}>
                {remark}
              </span>
              {badges.map((badge, idx) =>
                badge.tone === 'plain' ? (
                  <span
                    key={`${badge.label}-${idx}`}
                    className="shrink-0 whitespace-nowrap text-[11px] font-normal leading-none text-zinc-400"
                  >
                    {badge.label}
                  </span>
                ) : (
                  <span
                    key={`${badge.label}-${idx}`}
                    className={`shrink-0 whitespace-nowrap rounded px-1.5 py-0.5 text-[11px] leading-none ${
                      badge.tone === 'accent'
                        ? 'font-semibold'
                        : SLOT_BADGE_CLASS[badge.tone ?? 'neutral']
                    }`}
                    style={
                      badge.tone === 'accent'
                        ? { backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }
                        : undefined
                    }
                  >
                    {badge.label}
                  </span>
                ),
              )}
            </div>
            {subtitle && (
              <div
                className="mt-0.5 truncate font-mono-tech text-[11px] text-zinc-400"
                title={subtitleTitle ?? subtitle}
              >
                {subtitle}
              </div>
            )}
          </div>
        )}
      </div>

      <div className="flex shrink-0 items-center gap-1.5">
        <button
          type="button"
          disabled={backupDisabled}
          onClick={onBackup}
          className="flex items-center gap-1 whitespace-nowrap rounded-lg bg-white/[0.07] px-2.5 py-1.5 text-xs text-zinc-200 transition hover:bg-white/14 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:opacity-40"
          title={backupTitle}
        >
          <Save className="h-3.5 w-3.5 shrink-0" />
          <span>{backupLabel}</span>
        </button>

        {hasSnapshot && onApply && (
          <button
            type="button"
            disabled={applyDisabled}
            onClick={onApply}
            className="flex items-center gap-1 whitespace-nowrap rounded-lg bg-white/[0.07] px-2.5 py-1.5 text-xs text-zinc-200 transition hover:bg-white/14 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:opacity-40"
            title={applyTitle}
          >
            <Upload className="h-3.5 w-3.5 shrink-0" />
            <span>{applyLabel}</span>
          </button>
        )}

        <button
          type="button"
          disabled={defaultDisabled}
          onClick={onSetDefault}
          className="rounded-lg p-1.5 text-zinc-400 transition hover:bg-white/10 hover:text-amber-300 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] disabled:opacity-40"
          title="设为默认启动账号"
        >
          <Star className={`h-3.5 w-3.5 ${isDefault ? 'fill-current text-amber-300' : ''}`} />
        </button>

        <button
          type="button"
          onClick={onStartEdit}
          className="rounded-lg p-1.5 text-zinc-400 transition hover:bg-white/10 hover:text-white focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)]"
          title="重命名"
        >
          <Edit3 className="h-3.5 w-3.5" />
        </button>

        {isConfirmDelete ? (
          <div className="flex shrink-0 items-center gap-1">
            <button
              type="button"
              onClick={onConfirmDelete}
              className="whitespace-nowrap rounded-lg border border-red-500/50 bg-red-500/25 px-2 py-1.5 text-[11px] font-medium text-red-200 hover:bg-red-500/40 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)]"
            >
              确定
            </button>
            <button
              type="button"
              onClick={onCancelDelete}
              className="whitespace-nowrap rounded-lg bg-white/8 px-2 py-1.5 text-[11px] text-zinc-300 hover:bg-white/15 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)]"
            >
              取消
            </button>
          </div>
        ) : (
          <button
            type="button"
            onClick={onRequestDelete}
            className="rounded-lg p-1.5 text-zinc-400 transition hover:bg-red-500/20 hover:text-red-300 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)]"
            title="删除槽位"
          >
            <Trash2 className="h-3.5 w-3.5" />
          </button>
        )}
      </div>
    </div>
  );
}
