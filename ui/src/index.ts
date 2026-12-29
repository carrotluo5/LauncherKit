export { centerCrop, createFrost } from './utils/frost';
export type { CropRect, FrostController } from './utils/frost';

export { FrostLayer, StageFrost, useFrostRefresh, useFrostSource } from './components/StageFrost';

export { ModalBackdrop, ModalShell } from './components/ModalShell';
export type { ModalShellProps } from './components/ModalShell';

export { ToastStack } from './components/ToastStack';
export type { ToastItem, ToastKind, ToastStackProps } from './components/ToastStack';

export {
  AccentSwatchGrid,
  KitCheckbox,
  LogsViewer,
  SettingsActionRow,
  SettingsGroup,
  SettingsModalLayout,
  SettingsSegmented,
  SettingsToggle,
} from './components/SettingsLayout';
export type {
  AccentSwatchOption,
  KitCheckboxProps,
  SettingsModalLayoutProps,
  SettingsSegmentOption,
  SettingsTabSpec,
} from './components/SettingsLayout';

export { AccountAddBar, AccountSlotRow } from './components/AccountPrimitives';
export type { AccountSlotBadge } from './components/AccountPrimitives';

export { PlaytimePill } from './components/PlaytimePill';
export type { PlaytimePillProps } from './components/PlaytimePill';

export { AppUpdatePanel } from './components/AppUpdatePanel';
export type {
  AppUpdatePanelProps,
  AppUpdateSummary,
  UpdateSourceOption,
} from './components/AppUpdatePanel';

export { UpdateAvailablePill } from './components/UpdateAvailablePill';
export type { UpdateAvailablePillProps } from './components/UpdateAvailablePill';

export { scheduleStartupUpdateCheck } from './utils/updateCheck';
export type { StartupUpdateCheckOptions } from './utils/updateCheck';

export { bindModalEscape } from './utils/modalEscape';

export { clampStageDragGhost, DUAL_ISLAND_GEOMETRY } from './utils/islandGeometry';
export type { ClampStageDragGhostOptions } from './utils/islandGeometry';

export { useVerticalDockDrag } from './hooks/useVerticalDockDrag';
export type {
  UseVerticalDockDragOptions,
  VerticalDockDragSession,
} from './hooks/useVerticalDockDrag';

export { ManageToolsModalContent, ToolThumb } from './components/ManageToolsModalContent';
export type {
  ManagedToolItem,
  ManageToolsLocalIconResult,
  ManageToolsModalContentProps,
  ManageToolsProbeResult,
} from './components/ManageToolsModalContent';

export { NoticePanel } from './components/NoticePanel';
export type {
  NoticeBannerItem,
  NoticeListItem,
  NoticePanelProps,
} from './components/NoticePanel';

export { SidebarBottomButton } from './components/SidebarBottomButton';
export type { SidebarBottomButtonProps } from './components/SidebarBottomButton';

export {
  closeActionToPatch,
  formatPlaytimeSummary,
  postLaunchActionToPatch,
  resolvePostLaunchAction,
  trayVisibilityToPatch,
} from './utils/settingsLogic';
export type {
  CloseActionPatch,
  CloseWindowAction,
  PostLaunchAction,
  PostLaunchPatch,
  TrayVisibilityPatch,
} from './utils/settingsLogic';

export {
  formatBytes,
  formatChannelName,
  formatDuration,
  formatShortHash,
  formatSpeed,
  formatUnixMsDate,
  formatUnixSeconds,
  getChannelShortTag,
  sumPlaytimeHours,
} from './utils/format';
export type { FormatBytesOptions } from './utils/format';

export { useLowResourceMode, useWindowBackgroundMode } from './utils/useLowResourceMode';
export type { LowResourceModeOptions, WindowActivityState } from './utils/useLowResourceMode';

export { createBridgeClient, RpcError } from './bridge/client';
export type {
  BridgeClient,
  BridgeClientOptions,
  PreviewBridgeAdapter,
  RpcEventMessage,
  WebView2BridgeTransport,
} from './bridge/client';
