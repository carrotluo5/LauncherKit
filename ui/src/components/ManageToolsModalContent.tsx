import { useEffect, useRef, useState, type FormEvent } from 'react';
import { createPortal } from 'react-dom';
import {
  Check,
  Globe,
  ImagePlus,
  Loader2,
  Plus,
  RefreshCw,
  RotateCcw,
  Sparkles,
  Trash2,
  X,
} from 'lucide-react';
import { useVerticalDockDrag } from '../hooks/useVerticalDockDrag';
import { clampStageDragGhost } from '../utils/islandGeometry';

export interface ManagedToolItem {
  id: string;
  name: string;
  url: string;
  iconUrl: string;
  builtIn: boolean;
  isEnabled: boolean;
}

export interface ManageToolsProbeResult {
  suggestedName?: string;
  iconPath?: string;
  iconUrl?: string;
}

export interface ManageToolsLocalIconResult {
  iconPath: string;
  iconUrl: string;
}

export interface ManageToolsModalContentProps {
  nativeHost: boolean;
  scopeLabel?: string;
  urlPlaceholder: string;
  activeTools: ReadonlyArray<ManagedToolItem>;
  builtInTools: ReadonlyArray<ManagedToolItem>;
  customTools: ReadonlyArray<ManagedToolItem>;
  canReset?: boolean;
  onReset: () => Promise<void> | void;
  onAddBuiltIn: (toolId: string, insertIndex?: number) => Promise<void> | void;
  onAddCustom: (payload: {
    name: string;
    url: string;
    localIconPath?: string;
    preFetchedIconPath?: string;
  }) => Promise<void>;
  onRemoveTool: (tool: ManagedToolItem) => Promise<void> | void;
  onReorderTools: (orderedIds: string[]) => Promise<void> | void;
  onProbeWebsite: (url: string) => Promise<ManageToolsProbeResult>;
  onPickLocalIcon: () => Promise<ManageToolsLocalIconResult | null>;
  onRefreshCustomIcon: (toolId: string) => Promise<void>;
  onNotify?: (kind: 'info' | 'success' | 'warn' | 'error', message: string) => void;
}

function extractHostname(url: string): string {
  try {
    return new URL(url.includes('://') ? url : `https://${url}`).hostname.replace(/^www\./i, '');
  } catch {
    return url;
  }
}

export function ManageToolsModalContent({
  nativeHost,
  scopeLabel,
  urlPlaceholder,
  activeTools,
  builtInTools,
  customTools,
  canReset = true,
  onReset,
  onAddBuiltIn,
  onAddCustom,
  onRemoveTool,
  onReorderTools,
  onProbeWebsite,
  onPickLocalIcon,
  onRefreshCustomIcon,
  onNotify,
}: ManageToolsModalContentProps) {
  const {
    drag,
    insertSlot,
    overLeftDock,
    isDraggingActive,
    isRemovingFromLeft,
    leftDockRef,
    setLeftItemRef,
    startPointerDrag,
  } = useVerticalDockDrag<ManagedToolItem>({
    items: activeTools,
    getId: (t) => t.id,
    onReorder: onReorderTools,
    onRemoveFromLeft: onRemoveTool,
    onDropFromRight: (tool, slot) => {
      if (tool.builtIn) return onAddBuiltIn(tool.id, slot);
    },
  });

  const [urlInput, setUrlInput] = useState('');
  const [nameInput, setNameInput] = useState('');
  const [probing, setProbing] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [refreshingId, setRefreshingId] = useState<string | null>(null);
  const [localIconPath, setLocalIconPath] = useState('');
  const [preFetchedIconPath, setPreFetchedIconPath] = useState('');
  const [previewIconUrl, setPreviewIconUrl] = useState('');
  const [statusNote, setStatusNote] = useState('');

  const probeSeqRef = useRef(0);
  const lastProbedUrlRef = useRef('');
  const localIconRef = useRef('');
  localIconRef.current = localIconPath;

  const runProbe = async (rawUrl: string, force = false) => {
    const trimmed = rawUrl.trim();
    if (!trimmed) {
      if (force) setStatusNote('请先输入网站地址。');
      return;
    }
    if (!force && trimmed === lastProbedUrlRef.current) return;

    const seq = ++probeSeqRef.current;
    lastProbedUrlRef.current = trimmed;
    setProbing(true);
    setStatusNote('正在识别网站图标与名称...');

    try {
      const res = await onProbeWebsite(trimmed);
      if (seq !== probeSeqRef.current) return;

      if (res.suggestedName && !nameInput.trim()) {
        setNameInput(res.suggestedName);
      }
      if (!localIconRef.current) {
        setPreFetchedIconPath(res.iconPath || '');
        setPreviewIconUrl(res.iconUrl || '');
        setStatusNote(
          res.iconUrl ? '已自动识别网站图标。' : '未检测到网站图标，添加后将显示首字图标。',
        );
      } else {
        setStatusNote('已选择本地图标；已识别并保留当前名称。');
      }
    } catch (err) {
      if (seq !== probeSeqRef.current) return;
      setStatusNote(err instanceof Error ? err.message : '网站图标识别失败');
    } finally {
      if (seq === probeSeqRef.current) {
        setProbing(false);
      }
    }
  };

  const handlePickLocalIcon = async () => {
    if (!nativeHost) return;
    try {
      const imported = await onPickLocalIcon();
      if (!imported) return;
      setLocalIconPath(imported.iconPath);
      setPreFetchedIconPath('');
      setPreviewIconUrl(imported.iconUrl);
      setStatusNote('已选择本地图标。');
    } catch (err) {
      onNotify?.('error', err instanceof Error ? err.message : String(err));
    }
  };

  const handleClearLocalIcon = () => {
    setLocalIconPath('');
    setPreFetchedIconPath('');
    setPreviewIconUrl('');
    setStatusNote('');
    if (urlInput.trim().includes('.')) {
      void runProbe(urlInput, true);
    }
  };

  const handleAddCustomSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (submitting) return;

    const url = urlInput.trim();
    const fallbackName = extractHostname(url);
    const name = (nameInput.trim() || fallbackName).trim();
    if (!url || !name) {
      onNotify?.('warn', '请填写工具名称和网站地址。');
      return;
    }

    setSubmitting(true);
    try {
      await onAddCustom({
        name,
        url,
        ...(localIconPath ? { localIconPath } : {}),
        ...(!localIconPath && preFetchedIconPath ? { preFetchedIconPath } : {}),
      });
      probeSeqRef.current += 1;
      lastProbedUrlRef.current = '';
      setUrlInput('');
      setNameInput('');
      setLocalIconPath('');
      setPreFetchedIconPath('');
      setPreviewIconUrl('');
      setStatusNote('');
    } catch (err) {
      onNotify?.('error', err instanceof Error ? err.message : String(err));
    } finally {
      setSubmitting(false);
    }
  };

  const handleRefreshCustomIcon = async (toolId: string) => {
    if (refreshingId) return;
    setRefreshingId(toolId);
    try {
      await onRefreshCustomIcon(toolId);
    } finally {
      setRefreshingId(null);
    }
  };

  const ghostCoords = drag?.active
    ? clampStageDragGhost(drag.x, drag.y, {
        nativeHost,
        removing: isRemovingFromLeft,
      })
    : null;

  const canSubmit = !submitting && Boolean(urlInput.trim());

  return (
    <>
      <div className="flex min-h-[430px] gap-4">
        <section className="flex w-[96px] shrink-0 flex-col items-center gap-2.5">
          <div className="flex w-full items-center justify-between px-1.5">
            <span
              className="font-mono-tech rounded-full bg-white/10 px-2 py-0.5 text-[11px] font-bold text-zinc-200"
              title={`当前显示 ${activeTools.length} 个快捷工具`}
            >
              {activeTools.length}
            </span>
            <button
              type="button"
              data-testid="tools-reset-btn"
              onClick={() => void onReset()}
              disabled={!canReset}
              className="flex h-6 w-6 items-center justify-center rounded-[7px] bg-white/[0.08] text-zinc-300 transition hover:bg-white/16 hover:text-white disabled:opacity-30"
              title="恢复默认工具与顺位"
            >
              <RotateCcw className="h-3 w-3" />
            </button>
          </div>

          <div
            ref={leftDockRef}
            data-testid="tools-left-dock"
            className={`relative flex w-full flex-1 flex-col items-center gap-2 overflow-y-auto rounded-[16px] p-2 transition ${
              overLeftDock && isDraggingActive
                ? 'bg-white/[0.11] ring-2 ring-[var(--accent)]'
                : 'bg-white/[0.05]'
            }`}
          >
            {activeTools.length === 0 ? (
              <div className="flex flex-1 items-center justify-center rounded-[12px] border border-dashed border-white/15 p-1.5">
                <Plus className="h-5 w-5 text-zinc-400" />
              </div>
            ) : (
              <>
                {activeTools.map((tool, idx) => {
                  const isDraggingThis =
                    isDraggingActive && drag?.source === 'left' && drag.item.id === tool.id;
                  const showBefore = isDraggingActive && overLeftDock && insertSlot === idx;

                  return (
                    <div
                      key={tool.id}
                      ref={(el) => setLeftItemRef(tool.id, el)}
                      data-testid={`tool-dock-item-${tool.id}`}
                      onPointerDown={(e) => startPointerDrag(e, 'left', tool)}
                      title={`${tool.name}（上下拖拽排序，拖出移除）`}
                      className={`group relative flex w-full shrink-0 cursor-grab select-none touch-none flex-col items-center gap-1 rounded-[12px] bg-white/[0.08] px-1.5 py-2 transition hover:bg-white/[0.15] active:cursor-grabbing ${
                        isDraggingThis ? 'scale-90 opacity-35' : ''
                      }`}
                    >
                      {showBefore && (
                        <div
                          className="pointer-events-none absolute -top-1.5 inset-x-0 h-[3px] rounded-full shadow"
                          style={{ backgroundColor: 'var(--accent)' }}
                        />
                      )}

                      <ToolThumb iconUrl={tool.iconUrl} name={tool.name} size="dock" />

                      <span className="max-w-full truncate text-[11px] font-medium leading-tight text-zinc-300">
                        {tool.name}
                      </span>

                      <button
                        type="button"
                        data-no-drag="true"
                        onClick={(e) => {
                          e.stopPropagation();
                          void onRemoveTool(tool);
                        }}
                        title="移除此工具"
                        className="absolute -right-1 -top-1 flex h-4 w-4 items-center justify-center rounded-full bg-zinc-900/90 text-zinc-300 opacity-0 shadow transition hover:bg-red-500 hover:text-white group-hover:opacity-100"
                      >
                        <X className="h-2.5 w-2.5" />
                      </button>
                    </div>
                  );
                })}

                {isDraggingActive && overLeftDock && insertSlot === activeTools.length && (
                  <div
                    className="h-[3px] w-full shrink-0 rounded-full shadow"
                    style={{ backgroundColor: 'var(--accent)' }}
                  />
                )}
              </>
            )}
          </div>
        </section>

        <section
          className={`flex min-w-0 flex-1 flex-col gap-5 rounded-[14px] p-1 transition ${
            isRemovingFromLeft ? 'bg-red-500/12 ring-2 ring-red-400/70' : ''
          }`}
        >
          {isDraggingActive && drag?.source === 'left' && (
            <div
              className={`flex items-center justify-center gap-2 rounded-[10px] px-3 py-2 text-xs font-medium transition ${
                isRemovingFromLeft
                  ? 'bg-red-500/25 text-red-100'
                  : 'bg-white/[0.06] text-zinc-300'
              }`}
            >
              <Trash2 className="h-3.5 w-3.5" />
              <span>
                {isRemovingFromLeft
                  ? '松开即可从右侧工具栏移除'
                  : '在左侧栏内移动排序，或拖离左侧栏松开以移除'}
              </span>
            </div>
          )}

          <form
            onSubmit={(e) => void handleAddCustomSubmit(e)}
            className="flex flex-col gap-2.5 rounded-[12px] bg-white/[0.045] p-3.5"
          >
            <div className="flex items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <span
                  className="h-3 w-1 rounded-full"
                  style={{ backgroundColor: 'var(--accent)' }}
                />
                <h3 className="text-xs font-bold tracking-wider text-zinc-200">
                  添加自定义网站工具
                </h3>
              </div>
              {scopeLabel && (
                <span className="rounded-full bg-white/[0.08] px-2 py-0.5 text-[11px] text-zinc-300">
                  {scopeLabel}
                </span>
              )}
            </div>

            <div className="flex items-start gap-3">
              <div className="relative shrink-0">
                <button
                  type="button"
                  onClick={() => void handlePickLocalIcon()}
                  disabled={!nativeHost}
                  title={nativeHost ? '点击选择本地图标图片' : '桌面端支持选择本地图标'}
                  className="relative flex h-[54px] w-[54px] items-center justify-center overflow-hidden rounded-[12px] bg-white/[0.08] transition hover:bg-white/[0.14] disabled:cursor-default disabled:hover:bg-white/[0.08]"
                >
                  <ToolThumb
                    iconUrl={previewIconUrl}
                    name={nameInput.trim() || extractHostname(urlInput.trim()) || '工具'}
                    size="preview"
                    isPlaceholder={!previewIconUrl && !urlInput.trim() && !nameInput.trim()}
                  />
                  {probing && (
                    <div className="absolute inset-0 flex items-center justify-center bg-black/55">
                      <Loader2 className="h-4 w-4 animate-spin text-white" />
                    </div>
                  )}
                </button>
                {localIconPath && (
                  <button
                    type="button"
                    onClick={handleClearLocalIcon}
                    title="清除本地图标并恢复自动识别"
                    className="absolute -right-1 -top-1 flex h-4 w-4 items-center justify-center rounded-full bg-zinc-900 text-zinc-200 shadow hover:bg-red-500 hover:text-white"
                  >
                    <X className="h-2.5 w-2.5" />
                  </button>
                )}
              </div>

              <div className="flex min-w-0 flex-1 flex-col gap-2">
                <div className="flex items-center gap-2">
                  <input
                    type="text"
                    data-testid="custom-tool-url-input"
                    value={urlInput}
                    onChange={(e) => setUrlInput(e.target.value)}
                    onBlur={() => {
                      const trimmed = urlInput.trim();
                      if (!localIconPath && trimmed.includes('.')) {
                        void runProbe(trimmed);
                      }
                    }}
                    placeholder={urlPlaceholder}
                    className="h-9 min-w-0 flex-1 rounded-[8px] border border-white/10 bg-black/25 px-3 text-xs text-white placeholder:text-zinc-400 focus:border-[var(--accent)] focus:outline-none"
                  />
                  <button
                    type="button"
                    data-testid="probe-tool-icon-btn"
                    onClick={() => void runProbe(urlInput, true)}
                    disabled={probing || !urlInput.trim()}
                    className="flex h-9 shrink-0 items-center gap-1.5 rounded-[8px] bg-white/[0.09] px-3 text-xs font-medium text-zinc-100 transition hover:bg-white/16 disabled:opacity-45"
                  >
                    {probing ? (
                      <Loader2 className="h-3.5 w-3.5 animate-spin" />
                    ) : (
                      <Sparkles className="h-3.5 w-3.5" style={{ color: 'var(--accent)' }} />
                    )}
                    <span>识别图标</span>
                  </button>
                </div>

                <div className="flex items-center gap-2">
                  <input
                    type="text"
                    data-testid="custom-tool-name-input"
                    value={nameInput}
                    onChange={(e) => setNameInput(e.target.value)}
                    placeholder="名称（留空自动识别）"
                    className="h-9 min-w-0 flex-1 rounded-[8px] border border-white/10 bg-black/25 px-3 text-xs text-white placeholder:text-zinc-400 focus:border-[var(--accent)] focus:outline-none"
                  />
                  {nativeHost && (
                    <button
                      type="button"
                      onClick={() => void handlePickLocalIcon()}
                      className="flex h-9 shrink-0 items-center gap-1.5 rounded-[8px] bg-white/[0.08] px-2.5 text-xs text-zinc-200 transition hover:bg-white/16"
                    >
                      <ImagePlus className="h-3.5 w-3.5" />
                      <span>本地图标</span>
                    </button>
                  )}
                  <button
                    type="submit"
                    data-testid="add-custom-tool-btn"
                    disabled={!canSubmit}
                    className={`flex h-9 shrink-0 items-center gap-1 rounded-[8px] px-3.5 text-xs font-semibold transition ${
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
                    {submitting ? (
                      <Loader2 className="h-3.5 w-3.5 animate-spin" />
                    ) : (
                      <Plus className="h-3.5 w-3.5" />
                    )}
                    <span>添加工具</span>
                  </button>
                </div>
              </div>
            </div>

            {statusNote && (
              <div data-testid="probe-status-note" className="text-[11px] text-zinc-400">
                {statusNote}
              </div>
            )}
          </form>

          {builtInTools.length > 0 && (
            <div className="flex flex-col gap-2.5">
              <div className="flex items-center gap-2">
                <span
                  className="h-3 w-1 rounded-full"
                  style={{ backgroundColor: 'var(--accent)' }}
                />
                <h3 className="text-xs font-bold uppercase tracking-wider text-zinc-300">
                  内置推荐网站
                </h3>
              </div>
              <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                {builtInTools.map((tool) => {
                  const enabled = tool.isEnabled;
                  const canDragRight = !enabled;
                  const isBeingDragged =
                    isDraggingActive && drag?.source === 'right' && drag.item.id === tool.id;

                  return (
                    <div
                      key={tool.id}
                      data-testid={`built-in-tool-card-${tool.id}`}
                      onPointerDown={(e) => {
                        if (!canDragRight) return;
                        startPointerDrag(e, 'right', tool);
                      }}
                      className={`flex select-none touch-none items-center gap-3 rounded-[12px] p-3 transition ${
                        enabled
                          ? 'bg-white/[0.08]'
                          : 'cursor-grab bg-white/[0.035] hover:bg-white/[0.07] active:cursor-grabbing'
                      } ${isBeingDragged ? 'scale-[0.98] opacity-45' : ''}`}
                      title={canDragRight ? '拖拽至左侧栏添加，或点击添加按钮' : '已在右侧工具栏展示'}
                    >
                      <ToolThumb iconUrl={tool.iconUrl} name={tool.name} size="card" />

                      <div className="min-w-0 flex-1">
                        <div className="truncate text-[13px] font-medium text-white">
                          {tool.name}
                        </div>
                        <div className="font-mono-tech mt-0.5 truncate text-[11px] text-zinc-400">
                          {extractHostname(tool.url)}
                        </div>
                      </div>

                      {enabled ? (
                        <button
                          type="button"
                          data-no-drag="true"
                          onClick={() => void onRemoveTool(tool)}
                          className="flex shrink-0 items-center gap-1 rounded-[8px] bg-white/[0.06] px-2.5 py-1.5 text-xs font-medium text-zinc-300 transition hover:bg-red-500/20 hover:text-red-300"
                          title="点击从工具栏移除"
                        >
                          <Check className="h-3.5 w-3.5" />
                          <span>已添加</span>
                        </button>
                      ) : (
                        <button
                          type="button"
                          data-no-drag="true"
                          onClick={() => void onAddBuiltIn(tool.id)}
                          className="flex shrink-0 items-center gap-1 rounded-[8px] px-3 py-1.5 text-xs font-semibold transition hover:brightness-110"
                          style={{
                            backgroundColor: 'var(--accent)',
                            color: 'var(--accent-fg)',
                          }}
                        >
                          <Plus className="h-3.5 w-3.5" />
                          <span>添加</span>
                        </button>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          )}

          {customTools.length > 0 && (
            <div className="flex flex-col gap-2.5">
              <div className="flex items-center gap-2">
                <span
                  className="h-3 w-1 rounded-full"
                  style={{ backgroundColor: 'var(--accent)' }}
                />
                <h3 className="text-xs font-bold uppercase tracking-wider text-zinc-300">
                  已添加的自定义工具
                </h3>
              </div>
              <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                {customTools.map((tool) => (
                  <div
                    key={tool.id}
                    data-testid={`custom-tool-card-${tool.id}`}
                    className="flex items-center gap-3 rounded-[12px] bg-white/[0.06] p-3"
                  >
                    <ToolThumb iconUrl={tool.iconUrl} name={tool.name} size="card" />

                    <div className="min-w-0 flex-1">
                      <div className="truncate text-[13px] font-medium text-white">
                        {tool.name}
                      </div>
                      <div className="font-mono-tech mt-0.5 truncate text-[11px] text-zinc-400">
                        {extractHostname(tool.url)}
                      </div>
                    </div>

                    <div className="flex shrink-0 items-center gap-1">
                      <button
                        type="button"
                        onClick={() => void handleRefreshCustomIcon(tool.id)}
                        disabled={refreshingId === tool.id}
                        title="重新识别网站图标"
                        className="flex h-7 w-7 items-center justify-center rounded-[8px] bg-white/[0.08] text-zinc-300 transition hover:bg-white/16 hover:text-white disabled:opacity-45"
                      >
                        <RefreshCw
                          className={`h-3.5 w-3.5 ${refreshingId === tool.id ? 'animate-spin' : ''}`}
                        />
                      </button>
                      <button
                        type="button"
                        onClick={() => void onRemoveTool(tool)}
                        title="删除此自定义工具"
                        className="flex h-7 w-7 items-center justify-center rounded-[8px] bg-white/[0.08] text-zinc-300 transition hover:bg-red-500/20 hover:text-red-300"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          )}
        </section>
      </div>

      {ghostCoords &&
        drag?.active &&
        typeof document !== 'undefined' &&
        createPortal(
          <div
            data-testid="tools-drag-ghost"
            className={`pointer-events-none fixed z-[200] flex h-[56px] w-[56px] -translate-x-1/2 -translate-y-1/2 items-center justify-center rounded-[14px] bg-[#1F2129]/95 shadow-[0_14px_32px_rgba(0,0,0,0.55)] ring-2 ${
              isRemovingFromLeft ? 'ring-red-400' : 'ring-[var(--accent)]'
            }`}
            style={{ left: ghostCoords.x, top: ghostCoords.y }}
          >
            <ToolThumb iconUrl={drag.item.iconUrl} name={drag.item.name} size="dock" />
            {isRemovingFromLeft && (
              <div className="absolute left-1/2 top-full mt-1.5 -translate-x-1/2 whitespace-nowrap rounded-full bg-red-500 px-2 py-0.5 text-center text-[11px] font-semibold text-white shadow">
                松开移除
              </div>
            )}
          </div>,
          document.body,
        )}
    </>
  );
}

function ToolThumb({
  iconUrl,
  name,
  size,
  isPlaceholder,
}: {
  iconUrl: string;
  name: string;
  size: 'card' | 'dock' | 'preview';
  isPlaceholder?: boolean;
}) {
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    setFailed(false);
  }, [iconUrl]);

  const boxClass = size === 'preview' ? 'h-10 w-10' : 'h-9 w-9';

  if (iconUrl && !failed) {
    return (
      <div
        className={`${boxClass} flex shrink-0 items-center justify-center overflow-hidden rounded-[10px] bg-white/[0.08]`}
      >
        <img
          src={iconUrl}
          alt={name}
          draggable={false}
          onError={() => setFailed(true)}
          className="h-7 w-7 select-none rounded-[6px] object-contain"
        />
      </div>
    );
  }

  if (isPlaceholder) {
    return (
      <div
        className={`${boxClass} flex shrink-0 select-none items-center justify-center rounded-[10px] bg-white/[0.08] text-zinc-400`}
      >
        <Globe className="h-5 w-5" />
      </div>
    );
  }

  return (
    <div
      className={`${boxClass} flex shrink-0 select-none items-center justify-center rounded-[10px] bg-white/12 text-sm font-medium text-zinc-100`}
    >
      {(name.trim()[0] || '?').toUpperCase()}
    </div>
  );
}
