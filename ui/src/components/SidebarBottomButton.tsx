import type { ReactNode } from 'react';
import { LayoutGrid } from 'lucide-react';

export interface SidebarBottomButtonProps {
  title: string;
  onClick: () => void;
  testId?: string;
  icon?: ReactNode;
}

export function SidebarBottomButton({
  title,
  onClick,
  testId,
  icon,
}: SidebarBottomButtonProps) {
  return (
    <div className="flex w-full justify-center pt-2">
      <button
        type="button"
        data-testid={testId}
        onClick={onClick}
        className="flex h-12 w-12 items-center justify-center rounded-[12px] text-zinc-300 transition hover:bg-white/14 hover:text-white"
        title={title}
      >
        {icon ?? <LayoutGrid className="h-6 w-6" />}
      </button>
    </div>
  );
}
