/** 按行选择：点、按住 Shift 接着选、按住 Ctrl 或 ⌘ 另选一处、在行号上拖、键盘移动。 */
import { useCallback, useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import type { LineRange } from "../core/ranges.ts";
import { clamp } from "../core/text.ts";
import { useLatest } from "./basics.ts";

export interface RowCursor { anchor: number; head: number }

export function rangeOf(cursor: RowCursor): LineRange {
  return cursor.anchor <= cursor.head
    ? { start: cursor.anchor, end: cursor.head }
    : { start: cursor.head, end: cursor.anchor };
}

export interface RowDragOptions {
  scroller: HTMLElement | null;
  indexAt: (clientY: number) => number;
  /** `extend` 是按着 Shift，`add` 是按着 Ctrl 或 ⌘。 */
  onStart: (index: number, extend: boolean, add: boolean) => void;
  onMove: (index: number) => void;
  onEnd?: (moved: boolean) => void;
}

/** 在行号上按下并拖过若干行；拖到边上会自己滚。 */
export function useRowDrag(options: RowDragOptions): (event: ReactPointerEvent) => void {
  const latest = useLatest(options);
  const stop = useRef<(() => void) | null>(null);
  useEffect(() => () => stop.current?.(), []);
  return useCallback((event: ReactPointerEvent) => {
    if (event.button !== 0 || !event.isPrimary) return;
    event.preventDefault();
    stop.current?.();
    const { scroller: view, indexAt, onStart } = latest.current;
    let index = indexAt(event.clientY);
    let y = event.clientY;
    let moved = false;
    let frame = 0;
    onStart(index, event.shiftKey, event.ctrlKey || event.metaKey);

    const update = () => {
      const next = indexAt(y);
      if (next === index) return;
      index = next;
      moved = true;
      latest.current.onMove(index);
    };
    const roll = () => {
      frame = 0;
      if (!view) return;
      const box = view.getBoundingClientRect();
      const over = y < box.top + 24 ? y - box.top - 24 : y > box.bottom - 24 ? y - box.bottom + 24 : 0;
      if (!over) return;
      view.scrollTop += clamp(over / 2, -28, 28);
      update();
      frame = requestAnimationFrame(roll);
    };
    const move = (next: PointerEvent) => {
      y = next.clientY;
      update();
      if (!frame) frame = requestAnimationFrame(roll);
    };
    const finish = () => {
      cancelAnimationFrame(frame);
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", end);
      window.removeEventListener("pointercancel", end);
      stop.current = null;
    };
    const end = () => {
      finish();
      latest.current.onEnd?.(moved);
    };
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", end);
    window.addEventListener("pointercancel", end);
    stop.current = finish;
  }, [latest]);
}

/** 键盘在行之间走：方向键、翻页、首尾。不归它管的键返回 null。 */
export function strideOf(
  event: { key: string; ctrlKey: boolean; metaKey: boolean; altKey: boolean }, at: number, count: number, page: number,
): number | null {
  if (event.altKey || !count) return null;
  const jump = event.ctrlKey || event.metaKey;
  let next: number;
  switch (event.key) {
    case "ArrowDown": next = jump ? count - 1 : at + 1; break;
    case "ArrowUp": next = jump ? 0 : at - 1; break;
    case "PageDown": next = at + page; break;
    case "PageUp": next = at - page; break;
    case "Home": next = 0; break;
    case "End": next = count - 1; break;
    default: return null;
  }
  return clamp(next, 0, count - 1);
}

/**
 * 用鼠标选文字时记住从哪一行按下，交给虚拟滚动留住它。
 * 选区收起来就放手。
 */
export function useSelectionHold(): {
  hold: number | null; press: (event: ReactPointerEvent, index: number) => void;
} {
  const [hold, setHold] = useState<number | null>(null);
  const pressing = useRef(false);
  useEffect(() => {
    if (hold === null) return;
    const loosen = () => { if (!pressing.current && document.getSelection()?.isCollapsed !== false) setHold(null); };
    const release = () => { pressing.current = false; window.setTimeout(loosen, 0); };
    window.addEventListener("pointerup", release);
    window.addEventListener("pointercancel", release);
    document.addEventListener("selectionchange", loosen);
    return () => {
      window.removeEventListener("pointerup", release);
      window.removeEventListener("pointercancel", release);
      document.removeEventListener("selectionchange", loosen);
    };
  }, [hold]);
  const press = useCallback((event: ReactPointerEvent, index: number) => {
    if (event.button !== 0 || event.pointerType === "touch") return;
    pressing.current = true;
    setHold(index);
  }, []);
  return { hold, press };
}
