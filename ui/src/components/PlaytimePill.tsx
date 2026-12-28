import type { ReactNode } from 'react';
import { ChevronDown, Clock } from 'lucide-react';
import { formatPlaytimeSummary } from '../utils/settingsLogic';

export interface PlaytimePillProps {
  text?: string;
  weekHours?: number;
  totalHours?: number;
  expandable?: boolean;
  expanded?: boolean;
  title?: string;
  onClick: () => void;
  trailing?: ReactNode;
  testId?: string;
}

export function PlaytimePill({
  text,
  weekHours = 0,
  totalHours = 0,
  expandable = false,
  expanded = false,
  title,
  onClick,
  trailing,
  testId = 'playtime-pill',
}: PlaytimePillProps) {
  const display = text ?? formatPlaytimeSummary(weekHours, totalHours);
  return (
    <button
      type="button"
      data-testid={testId}
      aria-expanded={expandable ? expanded : undefined}
      title={title ?? (expandable ? (expanded ? '收起游戏数据面板' : '展开游戏数据面板') : '查看游玩时长统计')}
      onClick={onClick}
      className="hg-glass-btn flex h-9 items-center gap-2 overflow-hidden rounded-full px-3.5 text-xs font-medium text-white shadow-lg"
    >
      <Clock className="h-3.5 w-3.5 shrink-0" style={{ color: 'var(--accent)' }} />
      <span className="whitespace-nowrap font-mono-tech">{display}</span>
      {trailing}
      {expandable && (
        <ChevronDown
          className={`h-3.5 w-3.5 shrink-0 text-zinc-300 transition-transform duration-200 ${
            expanded ? 'rotate-180' : ''
          }`}
        />
      )}
    </button>
  );
}
