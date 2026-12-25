import { useRef, type PointerEvent as ReactPointerEvent } from "react";
import { prefersStill } from "../../foundation/utils.ts";
import type { Point } from "./types.ts";

export { isTyping } from "../../foundation/focus.ts";
export { useClientSize as useSize, useControlled, useLatestRef as useLatest } from "../../foundation/hooks.ts";
export { cx, isComposing } from "../../foundation/utils.ts";

/** 事件离元素左上角多远。 */
export function pointIn(element: Element, event: { clientX: number; clientY: number }): Point {
  const box = element.getBoundingClientRect();
  return { x: event.clientX - box.left, y: event.clientY - box.top };
}

/** 事件离元素中心多远。 */
export function pointFromCentre(element: Element, event: { clientX: number; clientY: number }): Point {
  const box = element.getBoundingClientRect();
  return { x: event.clientX - box.left - box.width / 2, y: event.clientY - box.top - box.height / 2 };
}

export interface DragEnd {
  dx: number;
  dy: number;
  /** 移动过没有。没移动过就是一次点按。 */
  moved: boolean;
  /** 被系统打断，例如触摸变成了滚动。 */
  cancelled: boolean;
}

export interface DragSpec<S> {
  /** 记下起点时的状态；返回 null 表示不接这次拖动。 */
  start: (event: ReactPointerEvent<HTMLElement>) => S | null;
  move: (from: S, dx: number, dy: number, event: ReactPointerEvent<HTMLElement>) => void;
  end?: (from: S, result: DragEnd, event: ReactPointerEvent<HTMLElement>) => void;
  /** 移动多少像素才算拖动。默认 3。 */
  slop?: number;
}

/** 一次拖动：按下时抓住指针，移出元素也不丢，松手或被打断时收尾。 */
export function useDrag<S>({ start, move, end, slop = 3 }: DragSpec<S>) {
  const active = useRef<{ id: number; x: number; y: number; from: S; moved: boolean } | null>(null);
  const finish = (event: ReactPointerEvent<HTMLElement>, cancelled: boolean) => {
    const now = active.current;
    if (!now || now.id !== event.pointerId) return;
    active.current = null;
    end?.(now.from, { dx: event.clientX - now.x, dy: event.clientY - now.y, moved: now.moved, cancelled }, event);
  };
  return {
    onPointerDown(event: ReactPointerEvent<HTMLElement>) {
      if (active.current || event.button !== 0) return;
      const from = start(event);
      if (from === null) return;
      event.currentTarget.setPointerCapture(event.pointerId);
      active.current = { id: event.pointerId, x: event.clientX, y: event.clientY, from, moved: false };
    },
    onPointerMove(event: ReactPointerEvent<HTMLElement>) {
      const now = active.current;
      if (!now || now.id !== event.pointerId) return;
      const dx = event.clientX - now.x;
      const dy = event.clientY - now.y;
      if (!now.moved && Math.hypot(dx, dy) < slop) return;
      now.moved = true;
      move(now.from, dx, dy, event);
    },
    onPointerUp: (event: ReactPointerEvent<HTMLElement>) => finish(event, false),
    onPointerCancel: (event: ReactPointerEvent<HTMLElement>) => finish(event, true),
  };
}

/** 焦点在按钮、链接或菜单项上，空格和回车归它们自己。 */
export const isPressable = (target: EventTarget | null): boolean =>
  target instanceof Element && target.closest("button, a[href], summary, [role=option]") !== null;

/** 只滚动列表自己，不牵动外面的页面。 */
export function revealIn(list: HTMLElement, item: HTMLElement, axis: "x" | "y", smooth = true) {
  const behavior = smooth && !prefersStill() ? "smooth" : "auto";
  const outer = list.getBoundingClientRect();
  const inner = item.getBoundingClientRect();
  if (axis === "x") {
    const left = list.scrollLeft + inner.left - outer.left - (list.clientWidth - inner.width) / 2;
    list.scrollTo({ left, behavior });
  } else {
    const top = list.scrollTop + inner.top - outer.top - (list.clientHeight - inner.height) / 2;
    list.scrollTo({ top, behavior });
  }
}
