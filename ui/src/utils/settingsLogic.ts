export type PostLaunchAction = 'keep' | 'tray' | 'close';
export type CloseWindowAction = 'exit' | 'tray';

export interface PostLaunchPatch {
  hideToTrayOnLaunch: boolean;
  closeAfterLaunch: boolean;
  showTrayIcon?: boolean;
}

export interface CloseActionPatch {
  minimizeToTray: boolean;
  showTrayIcon?: boolean;
}

export interface TrayVisibilityPatch {
  showTrayIcon: boolean;
  minimizeToTray?: boolean;
  hideToTrayOnLaunch?: boolean;
}

export function resolvePostLaunchAction(
  hideToTrayOnLaunch: boolean,
  closeAfterLaunch: boolean,
): PostLaunchAction {
  if (closeAfterLaunch) return 'close';
  if (hideToTrayOnLaunch) return 'tray';
  return 'keep';
}

export function postLaunchActionToPatch(action: PostLaunchAction): PostLaunchPatch {
  if (action === 'close') {
    return { hideToTrayOnLaunch: false, closeAfterLaunch: true };
  }
  if (action === 'tray') {
    return { hideToTrayOnLaunch: true, closeAfterLaunch: false, showTrayIcon: true };
  }
  return { hideToTrayOnLaunch: false, closeAfterLaunch: false };
}

export function closeActionToPatch(action: CloseWindowAction): CloseActionPatch {
  if (action === 'tray') {
    return { minimizeToTray: true, showTrayIcon: true };
  }
  return { minimizeToTray: false };
}

export function trayVisibilityToPatch(showTrayIcon: boolean): TrayVisibilityPatch {
  if (showTrayIcon) {
    return { showTrayIcon: true };
  }
  return {
    showTrayIcon: false,
    minimizeToTray: false,
    hideToTrayOnLaunch: false,
  };
}

export function formatPlaytimeSummary(weekHours: number, totalHours: number): string {
  const safeWeek = Number.isFinite(weekHours) && weekHours > 0 ? weekHours : 0;
  const safeTotal = Number.isFinite(totalHours) && totalHours > 0 ? totalHours : 0;
  return `周时长：${safeWeek.toFixed(1)} 小时  总时长：${safeTotal.toFixed(1)} 小时`;
}
