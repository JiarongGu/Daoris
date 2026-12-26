import { useState } from "react";
import { beginDrag, edgeScroll } from "../../foundation/drag.ts";
import { useClientSize } from "../../foundation/hooks.ts";

export { useControlled, useLatestRef as useLatest } from "../../foundation/hooks.ts";
export { isComposing } from "../../foundation/utils.ts";

/**
 * 分段输入的草稿。写到一半的内容对外是空值，草稿仍留在屏幕上；
 * 外面给了新的值，草稿才跟着换。
 */
export function useDraft<D, V>(value: V, read: (value: V) => D, write: (draft: D) => V, emit: (value: V) => void): [D, (draft: D) => void] {
  const now = JSON.stringify(value);
  const [held, setHeld] = useState(() => ({ known: now, draft: read(value) }));
  let current = held;
  if (held.known !== now) {
    current = { known: now, draft: read(value) };
    setHeld(current);
  }
  return [current.draft, (draft: D) => {
    const next = write(draft);
    const known = JSON.stringify(next);
    setHeld({ known, draft });
    if (known !== now) emit(next);
  }];
}

export function useSize<T extends HTMLElement>(): [(node: T | null) => (() => void) | undefined, { width: number; height: number }] {
  const { ref, size } = useClientSize<T>();
  return [ref, size];
}

export type DragPoint = { x: number; y: number; altKey: boolean };

export type DragOptions = {
  /** 移动超过几个像素才算拖动，默认 4 */
  threshold?: number;
  /** 拖到边上时自动滚动的容器 */
  scroller?: HTMLElement | null;
  onStart?: () => void;
  onMove: (point: DragPoint) => void;
  /** moved 为假表示只是按了一下 */
  onEnd: (moved: boolean, point: DragPoint) => void;
  onCancel?: () => void;
};

/** 跟住一次按下到松开，横竖两边都会自己滚。手指要停一下才开始拖，不妨碍滚动。 */
export function trackPointer(start: PointerEvent, { threshold, scroller, onStart, onMove, onEnd, onCancel }: DragOptions): void {
  let last: DragPoint = { x: start.clientX, y: start.clientY, altKey: start.altKey };
  const rolls = scroller ? (["x", "y"] as const).map((axis) => edgeScroll(scroller, () => onMove(last), axis)) : [];
  beginDrag(start, {
    threshold, touch: "hold", onPress: (at) => onEnd(false, at), onStart: (at) => { onStart?.(); onMove(at); },
    onMove: (at) => { last = at; for (const roll of rolls) roll.move(at.x, at.y); onMove(at); },
    onEnd: (kept, at) => { for (const roll of rolls) roll.stop(); if (kept) onEnd(true, at); else onCancel?.(); },
  });
}
