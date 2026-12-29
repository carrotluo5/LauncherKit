/**
 * Lockstep with LauncherKit.Host.Wpf.DualIslandGeometry (1304x764 window, 12px bezel,
 * 94px left island, 10px gap, 1152px main stage island).
 */
export const DUAL_ISLAND_GEOMETRY = {
  windowWidth: 1304,
  windowHeight: 764,
  outerMargin: 12,
  webViewWidth: 1280,
  webViewHeight: 740,
  islandCornerRadius: 16,
  leftIsland: { x: 12, y: 12, width: 94, height: 716 },
  stageIsland: { x: 116, y: 12, width: 1152, height: 716 },
} as const;

export interface ClampStageDragGhostOptions {
  nativeHost: boolean;
  removing?: boolean;
  ghostHalfSize?: number;
  padding?: number;
  removeBadgeExtraBottom?: number;
}

export function clampStageDragGhost(
  x: number,
  y: number,
  options: ClampStageDragGhostOptions,
): { x: number; y: number } {
  const outerOffset = options.nativeHost ? 0 : DUAL_ISLAND_GEOMETRY.outerMargin;
  const inset = (options.ghostHalfSize ?? 28) + (options.padding ?? 2);
  const extraBottom = options.removing ? (options.removeBadgeExtraBottom ?? 24) : 0;
  const { stageIsland } = DUAL_ISLAND_GEOMETRY;

  const minX = stageIsland.x + inset + outerOffset;
  const maxX = stageIsland.x + stageIsland.width - inset + outerOffset;
  const minY = stageIsland.y + inset + outerOffset;
  const maxY = stageIsland.y + stageIsland.height - inset - extraBottom + outerOffset;

  return {
    x: Math.min(Math.max(x, minX), maxX),
    y: Math.min(Math.max(y, minY), maxY),
  };
}
