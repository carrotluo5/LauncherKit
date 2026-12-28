import { ArrowUpCircle } from 'lucide-react';

export interface UpdateAvailablePillProps {
  version: string;
  onClick: () => void;
  title?: string;
}

export function UpdateAvailablePill({
  version,
  onClick,
  title = '点击前往设置更新',
}: UpdateAvailablePillProps) {
  return (
    <button
      type="button"
      data-testid="update-available-pill"
      onClick={onClick}
      title={title}
      className="hg-glass-btn flex h-9 items-center gap-1.5 rounded-full border border-[var(--accent)]/45 px-3 text-xs font-medium text-white shadow-lg"
    >
      <ArrowUpCircle className="h-3.5 w-3.5 shrink-0" style={{ color: 'var(--accent)' }} />
      <span className="whitespace-nowrap">新版本 v{version}</span>
    </button>
  );
}
