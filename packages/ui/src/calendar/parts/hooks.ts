import { useState } from "react";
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

export type DragPoint = { x: number; y: number; event: PointerEvent };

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

const EDGE = 36;

/**
 * 跟住一次按下到松开。触摸要按住三百五十毫秒才开始拖，不妨碍滚动；
 * Escape 和失去指针都会取消，不会留下拖了一半的状态。
 */
export function trackPointer(start: PointerEvent, options: DragOptions): void {
  const { threshold = 4, scroller } = options;
  const touch = start.pointerType === "touch";
  let last: DragPoint = { x: start.clientX, y: start.clientY, event: start };
  let armed = !touch;
  let moving = false;
  let frame = 0;

  const begin = () => {
    moving = true;
    document.documentElement.style.setProperty("user-select", "none");
    options.onStart?.();
    options.onMove(last);
    if (scroller) frame = requestAnimationFrame(scroll);
  };
  const hold = touch ? window.setTimeout(() => { armed = true; begin(); }, 350) : 0;
  const pull = (at: number, low: number, high: number) =>
    (at < low + EDGE ? -Math.min(1, (low + EDGE - at) / EDGE) : at > high - EDGE ? Math.min(1, (at - high + EDGE) / EDGE) : 0) * 14;
  const scroll = () => {
    const box = scroller!.getBoundingClientRect();
    const left = scroller!.scrollLeft;
    const top = scroller!.scrollTop;
    scroller!.scrollLeft += pull(last.x, box.left, box.right);
    scroller!.scrollTop += pull(last.y, box.top, box.bottom);
    if (left !== scroller!.scrollLeft || top !== scroller!.scrollTop) options.onMove(last);
    frame = requestAnimationFrame(scroll);
  };
  const stop = () => {
    window.clearTimeout(hold);
    cancelAnimationFrame(frame);
    document.documentElement.style.removeProperty("user-select");
    window.removeEventListener("pointermove", move);
    window.removeEventListener("pointerup", up);
    window.removeEventListener("pointercancel", cancel);
    window.removeEventListener("keydown", key, true);
    window.removeEventListener("touchmove", block);
  };
  const cancel = () => { stop(); options.onCancel?.(); };
  const move = (event: PointerEvent) => {
    if (event.pointerId !== start.pointerId) return;
    const far = Math.hypot(event.clientX - start.clientX, event.clientY - start.clientY);
    if (!armed) { if (far > 8) cancel(); return; }
    last = { x: event.clientX, y: event.clientY, event };
    if (!moving && far < threshold) return;
    if (!moving) begin(); else options.onMove(last);
  };
  const up = (event: PointerEvent) => {
    if (event.pointerId !== start.pointerId) return;
    stop();
    options.onEnd(moving, { x: event.clientX, y: event.clientY, event });
  };
  const key = (event: globalThis.KeyboardEvent) => {
    if (event.key !== "Escape") return;
    event.preventDefault();
    event.stopPropagation();
    cancel();
  };
  const block = (event: TouchEvent) => { if (moving) event.preventDefault(); };
  window.addEventListener("pointermove", move);
  window.addEventListener("pointerup", up);
  window.addEventListener("pointercancel", cancel);
  window.addEventListener("keydown", key, true);
  window.addEventListener("touchmove", block, { passive: false });
}
