import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from 'react';

export interface VerticalDockDragSession<TItem> {
  source: 'left' | 'right';
  item: TItem;
  pointerId: number;
  captureTarget: HTMLElement;
  startX: number;
  startY: number;
  x: number;
  y: number;
  active: boolean;
}

export interface UseVerticalDockDragOptions<TItem> {
  items: ReadonlyArray<TItem>;
  getId: (item: TItem) => string;
  onReorder: (orderedIds: string[]) => Promise<void> | void;
  onRemoveFromLeft: (item: TItem) => Promise<void> | void;
  onDropFromRight: (item: TItem, slot: number) => Promise<void> | void;
  activationThresholdPx?: number;
}

export function useVerticalDockDrag<TItem>({
  items,
  getId,
  onReorder,
  onRemoveFromLeft,
  onDropFromRight,
  activationThresholdPx = 5,
}: UseVerticalDockDragOptions<TItem>) {
  const [drag, setDrag] = useState<VerticalDockDragSession<TItem> | null>(null);
  const [insertSlot, setInsertSlot] = useState<number | null>(null);
  const [overLeftDock, setOverLeftDock] = useState(false);

  const leftDockRef = useRef<HTMLDivElement | null>(null);
  const leftItemRefs = useRef<Record<string, HTMLDivElement | null>>({});
  const dragRef = useRef<VerticalDockDragSession<TItem> | null>(null);
  const itemsRef = useRef(items);
  itemsRef.current = items;
  const getIdRef = useRef(getId);
  getIdRef.current = getId;
  const callbacksRef = useRef({ onReorder, onRemoveFromLeft, onDropFromRight });
  callbacksRef.current = { onReorder, onRemoveFromLeft, onDropFromRight };

  useEffect(() => {
    const evaluateDropZone = (clientX: number, clientY: number) => {
      const dockEl = leftDockRef.current;
      if (!dockEl) return { inDock: false, slot: null as number | null };

      const rect = dockEl.getBoundingClientRect();
      const inDock =
        clientX >= rect.left - 16 &&
        clientX <= rect.right + 16 &&
        clientY >= rect.top - 12 &&
        clientY <= rect.bottom + 12;

      if (!inDock) return { inDock: false, slot: null as number | null };

      const list = itemsRef.current;
      let slot = list.length;
      for (let i = 0; i < list.length; i++) {
        const el = leftItemRefs.current[getIdRef.current(list[i])];
        if (!el) continue;
        const itemRect = el.getBoundingClientRect();
        if (clientY < itemRect.top + itemRect.height / 2) {
          slot = i;
          break;
        }
      }

      return { inDock: true, slot };
    };

    const clearDrag = () => {
      const cur = dragRef.current;
      if (!cur) return;
      dragRef.current = null;
      try {
        if (cur.captureTarget.hasPointerCapture(cur.pointerId)) {
          cur.captureTarget.releasePointerCapture(cur.pointerId);
        }
      } catch {
        // Ignore release errors from detached nodes or synthetic events.
      }
      setDrag(null);
      setOverLeftDock(false);
      setInsertSlot(null);
    };

    const handlePointerMove = (e: PointerEvent) => {
      const cur = dragRef.current;
      if (cur?.pointerId !== e.pointerId) return;

      const movedEnough =
        cur.active ||
        Math.hypot(e.clientX - cur.startX, e.clientY - cur.startY) >= activationThresholdPx;

      const updated: VerticalDockDragSession<TItem> = {
        ...cur,
        x: e.clientX,
        y: e.clientY,
        active: movedEnough,
      };
      dragRef.current = updated;

      if (!movedEnough) return;

      setDrag(updated);
      const { inDock, slot } = evaluateDropZone(e.clientX, e.clientY);
      setOverLeftDock(inDock);
      setInsertSlot(slot);
    };

    const finishDrag = async (e: PointerEvent) => {
      const cur = dragRef.current;
      if (cur?.pointerId !== e.pointerId) return;
      clearDrag();

      if (!cur.active) return;

      const { inDock, slot } = evaluateDropZone(e.clientX, e.clientY);
      const currentItems = itemsRef.current;
      const { onReorder: reorder, onRemoveFromLeft: remove, onDropFromRight: drop } =
        callbacksRef.current;

      if (cur.source === 'left') {
        if (!inDock) {
          await remove(cur.item);
          return;
        }

        const curId = getIdRef.current(cur.item);
        const fromIdx = currentItems.findIndex((it) => getIdRef.current(it) === curId);
        if (fromIdx < 0 || slot === null) return;

        let targetIdx = slot;
        if (fromIdx < targetIdx) targetIdx -= 1;
        targetIdx = Math.max(0, Math.min(currentItems.length - 1, targetIdx));
        if (targetIdx !== fromIdx) {
          const copy = [...currentItems];
          const [moved] = copy.splice(fromIdx, 1);
          copy.splice(targetIdx, 0, moved);
          await reorder(copy.map((it) => getIdRef.current(it)));
        }
        return;
      }

      if (!inDock || slot === null) return;
      await drop(cur.item, slot);
    };

    const onPointerUp = (e: PointerEvent) => {
      void finishDrag(e);
    };

    const handlePointerCancel = (e: PointerEvent) => {
      if (dragRef.current?.pointerId === e.pointerId) clearDrag();
    };

    window.addEventListener('pointermove', handlePointerMove);
    window.addEventListener('pointerup', onPointerUp);
    window.addEventListener('pointercancel', handlePointerCancel);
    window.addEventListener('lostpointercapture', handlePointerCancel);
    window.addEventListener('blur', clearDrag);

    return () => {
      window.removeEventListener('pointermove', handlePointerMove);
      window.removeEventListener('pointerup', onPointerUp);
      window.removeEventListener('pointercancel', handlePointerCancel);
      window.removeEventListener('lostpointercapture', handlePointerCancel);
      window.removeEventListener('blur', clearDrag);
      clearDrag();
    };
  }, [activationThresholdPx]);

  const startPointerDrag = (
    e: ReactPointerEvent<HTMLElement>,
    source: 'left' | 'right',
    item: TItem,
  ) => {
    if (e.button !== 0 || dragRef.current) return;
    if ((e.target as HTMLElement)?.closest('[data-no-drag="true"]')) return;

    e.preventDefault();
    if (e.isTrusted) {
      try {
        e.currentTarget.setPointerCapture(e.pointerId);
      } catch {
        // Ignore capture failures on older webviews.
      }
    }
    dragRef.current = {
      source,
      item,
      pointerId: e.pointerId,
      captureTarget: e.currentTarget,
      startX: e.clientX,
      startY: e.clientY,
      x: e.clientX,
      y: e.clientY,
      active: false,
    };
  };

  const setLeftItemRef = (id: string, el: HTMLDivElement | null) => {
    leftItemRefs.current[id] = el;
  };

  const isDraggingActive = Boolean(drag?.active);
  const isRemovingFromLeft = Boolean(drag?.active && drag.source === 'left' && !overLeftDock);

  return {
    drag,
    insertSlot,
    overLeftDock,
    isDraggingActive,
    isRemovingFromLeft,
    leftDockRef,
    setLeftItemRef,
    startPointerDrag,
  };
}
