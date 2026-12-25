import type { PointerEvent } from "react";

export interface FollowOptions {
  /** 挪出几个像素才算拖动，不到就松手仍是一次点按。 */
  slack: number;
  onMove: (event: globalThis.PointerEvent) => void;
  /** 松手或被打断时调用一次。dragged 是真的拖过；canceled 是按了 Escape 或被系统收走。 */
  onEnd?: (result: { dragged: boolean; canceled: boolean; event: Event }) => void;
}

/** 按下之后一直跟着指针，直到松手。监听挂在窗口上，甩得再快、出了原来的元素也跟得住。 */
export function followPointer(event: PointerEvent<HTMLElement>, { slack, onMove, onEnd }: FollowOptions): void {
  const target = event.currentTarget, pointer = event.pointerId, { clientX: x, clientY: y } = event;
  let dragged = false;
  const move = (next: globalThis.PointerEvent) => {
    if (next.pointerId !== pointer || (!dragged && Math.hypot(next.clientX - x, next.clientY - y) < slack)) return;
    if (!dragged) { dragged = true; target.setPointerCapture(pointer); }
    onMove(next);
  };
  const finish = (last: Event, canceled: boolean) => {
    window.removeEventListener("pointermove", move);
    window.removeEventListener("pointerup", up);
    window.removeEventListener("pointercancel", stop);
    window.removeEventListener("keydown", key, true);
    onEnd?.({ dragged, canceled, event: last });
  };
  const up = (next: globalThis.PointerEvent) => { if (next.pointerId === pointer) finish(next, false); };
  const stop = (next: globalThis.PointerEvent) => { if (next.pointerId === pointer) finish(next, true); };
  const key = (next: KeyboardEvent) => { if (next.key === "Escape" && dragged) { next.preventDefault(); next.stopPropagation(); finish(next, true); } };
  window.addEventListener("pointermove", move);
  window.addEventListener("pointerup", up);
  window.addEventListener("pointercancel", stop);
  window.addEventListener("keydown", key, true);
}
