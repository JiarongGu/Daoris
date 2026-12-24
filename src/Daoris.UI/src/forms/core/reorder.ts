import { useLayoutEffect, useRef, useState } from "react";
import type { CSSProperties, KeyboardEvent, PointerEvent } from "react";
import { clamp, useEvent } from "./base.ts";
import { useWords } from "./words.tsx";

interface Drag {
  from: number;
  to: number;
  x: number;
  y: number;
}

export interface ReorderOptions {
  count: number;
  onMove: (from: number, to: number) => void;
  /** 每一项叫什么，读屏时用 */
  name: (at: number) => string;
  /** 网格里横竖都能走 */
  grid?: boolean;
  disabled?: boolean;
}

/** 拖动排序。鼠标、触笔拖手柄；键盘在手柄上按方向键；Esc 放弃。 */
export function useReorder<T extends HTMLElement = HTMLDivElement>({ count, onMove, name, grid, disabled }: ReorderOptions) {
  const words = useWords();
  const box = useRef<T>(null);
  const [drag, setDrag] = useState<Drag | null>(null);
  const [said, setSaid] = useState("");
  const start = useRef<{ x: number; y: number; rects: DOMRect[]; scroller: Element | null; scroll: number; pointer: number } | null>(null);
  const frame = useRef(0);
  const last = useRef({ x: 0, y: 0 });
  const refocus = useRef<number | null>(null);

  const items = () => [...(box.current?.querySelectorAll<HTMLElement>("[data-reorder]") ?? [])].filter((node) => node.parentElement?.closest("[data-reorder-box]") === box.current);

  useLayoutEffect(() => {
    if (refocus.current === null) return;
    // 元素换了位置会丢焦点，还给它
    items()[refocus.current]?.querySelector<HTMLElement>("[data-reorder-handle]")?.focus();
    refocus.current = null;
  });
  useLayoutEffect(() => () => cancelAnimationFrame(frame.current), []);

  const track = useEvent(() => {
    const from = start.current;
    if (!from || !drag) return;
    const scrolled = (from.scroller?.scrollTop ?? 0) - from.scroll;
    const x = last.current.x - from.x;
    const y = last.current.y - from.y + scrolled;
    const own = from.rects[drag.from]!;
    const cx = own.left + own.width / 2 + x;
    const cy = own.top + own.height / 2 + y;
    let to = drag.from;
    if (grid) {
      let best = Infinity;
      from.rects.forEach((rect, at) => {
        const far = Math.hypot(rect.left + rect.width / 2 - cx, rect.top + rect.height / 2 - cy);
        if (far < best) {
          best = far;
          to = at;
        }
      });
    } else {
      // 越过相邻一项的中线才换
      from.rects.forEach((rect, at) => {
        const middle = rect.top + rect.height / 2;
        if (at > drag.from && own.bottom + y > middle) to = Math.max(to, at);
        if (at < drag.from && own.top + y < middle) to = Math.min(to, at);
      });
    }
    setDrag({ from: drag.from, to, x: grid ? x : 0, y });
  });

  const creep = useEvent(() => {
    const from = start.current;
    if (!from?.scroller) return;
    const area = from.scroller.getBoundingClientRect();
    const near = last.current.y < area.top + 36 ? -1 : last.current.y > area.bottom - 36 ? 1 : 0;
    if (near) {
      from.scroller.scrollTop += near * 9;
      track();
    }
    frame.current = requestAnimationFrame(creep);
  });

  const finish = useEvent((keep: boolean) => {
    cancelAnimationFrame(frame.current);
    const now = drag;
    start.current = null;
    setDrag(null);
    if (!keep || !now || now.from === now.to) return;
    onMove(now.from, now.to);
    setSaid(words.movedTo(name(now.from), now.to + 1, count));
  });

  useLayoutEffect(() => {
    if (!drag) return;
    const move = (event: globalThis.PointerEvent) => {
      if (event.pointerId !== start.current?.pointer) return;
      last.current = { x: event.clientX, y: event.clientY };
      track();
    };
    const up = () => finish(true);
    const cancel = () => finish(false);
    const key = (event: globalThis.KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.preventDefault();
      event.stopPropagation();
      finish(false);
    };
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", up);
    window.addEventListener("pointercancel", cancel);
    window.addEventListener("keydown", key, true);
    return () => {
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", up);
      window.removeEventListener("pointercancel", cancel);
      window.removeEventListener("keydown", key, true);
    };
  }, [drag !== null, track, finish]);

  const shiftOf = (at: number): CSSProperties | undefined => {
    if (!drag || !start.current) return undefined;
    if (at === drag.from) return { transform: `translate(${drag.x}px, ${drag.y}px)`, zIndex: 2, transition: "none" };
    const { rects } = start.current;
    const by = at > drag.from && at <= drag.to ? -1 : at < drag.from && at >= drag.to ? 1 : 0;
    if (!by) return { transform: "none" };
    const own = rects[drag.from]!;
    if (grid) {
      const slot = rects[at + by]!;
      return { transform: `translate(${slot.left - rects[at]!.left}px, ${slot.top - rects[at]!.top}px)` };
    }
    const space = rects.length > 1 ? Math.max(0, rects[1]!.top - rects[0]!.bottom) : 0;
    return { transform: `translateY(${by * (own.height + space)}px)` };
  };

  return {
    /** 放在列表容器上 */
    box: { ref: box, "data-reorder-box": "" },
    dragging: drag?.from ?? null,
    said,
    item: (at: number) => ({
      "data-reorder": at,
      "data-dragging": drag?.from === at || undefined,
      "data-shifting": (drag !== null && drag.from !== at) || undefined,
      style: shiftOf(at),
    }),
    handle: (at: number) => ({
      "data-reorder-handle": "",
      type: "button" as const,
      disabled: disabled || count < 2,
      "aria-label": words.dragHandle(name(at)),
      title: undefined as string | undefined,
      onPointerDown: (event: PointerEvent<HTMLElement>) => {
        if (event.button !== 0 || disabled) return;
        event.preventDefault();
        event.currentTarget.focus({ preventScroll: true });
        let scroller: Element | null = box.current;
        while (scroller && !(scroller.scrollHeight > scroller.clientHeight + 1 && /auto|scroll/.test(getComputedStyle(scroller).overflowY))) scroller = scroller.parentElement;
        start.current = {
          x: event.clientX, y: event.clientY, rects: items().map((node) => node.getBoundingClientRect()),
          scroller, scroll: scroller?.scrollTop ?? 0, pointer: event.pointerId,
        };
        last.current = { x: event.clientX, y: event.clientY };
        setDrag({ from: at, to: at, x: 0, y: 0 });
        frame.current = requestAnimationFrame(creep);
      },
      onKeyDown: (event: KeyboardEvent<HTMLElement>) => {
        const way = event.key === "ArrowUp" || (grid && event.key === "ArrowLeft") ? -1 : event.key === "ArrowDown" || (grid && event.key === "ArrowRight") ? 1 : 0;
        const to = way ? at + way : event.key === "Home" ? 0 : event.key === "End" ? count - 1 : at;
        if (to === at && !way) return;
        event.preventDefault();
        const next = clamp(to, 0, count - 1);
        if (next === at) return;
        refocus.current = next;
        onMove(at, next);
        setSaid(words.movedTo(name(at), next + 1, count));
      },
    }),
  };
}
