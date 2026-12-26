import { useLayoutEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent } from "react";
import { announce } from "./announce.ts";
import { beginDrag, edgeScroll } from "./drag.ts";
import { isComposing } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./grip.css";

interface Drag { from: number; to: number; x: number; y: number; rects: readonly DOMRect[] }

export interface ReorderOptions {
  count: number;
  onMove: (from: number, to: number) => void;
  /** 每一项叫什么，读屏时用 */
  name: (at: number) => string;
  /** 网格里横竖都能走 */
  grid?: boolean;
  disabled?: boolean;
  /** 这一项能不能动。不能动的也越不过去。 */
  movable?: (at: number) => boolean;
}

const always = () => true;

/** 调整先后。拖把手，或在把手上按方向键、Home、End；Esc 放弃。没有把手的，用 grab 让整项能拖。 */
export function useReorder<T extends HTMLElement = HTMLDivElement>({ count, onMove, name, grid, disabled, movable = always }: ReorderOptions) {
  const words = useWords(), box = useRef<T>(null), [drag, setDrag] = useState<Drag | null>(null), refocus = useRef<number | null>(null), call = useRef<() => void>(undefined);
  const items = () => [...(box.current?.querySelectorAll<HTMLElement>("[data-reorder]") ?? [])].filter((node) => node.parentElement?.closest("[data-reorder-box]") === box.current);

  useLayoutEffect(() => {
    if (refocus.current === null) return;
    // 元素换了位置会丢焦点，还给它
    items()[refocus.current]?.querySelector<HTMLElement>("[data-reorder-handle]")?.focus();
    refocus.current = null;
  });
  useLayoutEffect(() => () => call.current?.(), []);

  const reach = (from: number, to: number) => {
    const way = Math.sign(to - from);
    let at = from;
    while (at !== to && movable(at + way)) at += way;
    return at;
  };
  const move = (from: number, wanted: number) => {
    const to = reach(from, Math.max(0, Math.min(count - 1, wanted)));
    if (to === from) return;
    onMove(from, to);
    announce(words.movedTo(name(from), to + 1, count));
  };

  const grab = (from: number, touch: "now" | "hold" = "hold") => (event: PointerEvent<HTMLElement>) => {
    if (disabled || count < 2 || !movable(from)) return;
    let rects: DOMRect[] = [], own: DOMRect, to = from, shift = { dx: 0, dy: 0 };
    let scroller: HTMLElement | null = box.current;
    while (scroller && !(scroller.scrollHeight > scroller.clientHeight + 1 && /auto|scroll/.test(getComputedStyle(scroller).overflowY))) scroller = scroller.parentElement;
    const began = scroller?.scrollTop ?? 0;
    const track = () => {
      const x = shift.dx, y = shift.dy + (scroller?.scrollTop ?? 0) - began;
      let next = from;
      if (grid) {
        const cx = own.left + own.width / 2 + x, cy = own.top + own.height / 2 + y;
        let best = Infinity;
        rects.forEach((rect, at) => { const far = Math.hypot(rect.left + rect.width / 2 - cx, rect.top + rect.height / 2 - cy); if (far < best) { best = far; next = at; } });
      } else {
        // 越过相邻一项的中线才换
        rects.forEach((rect, at) => {
          const middle = rect.top + rect.height / 2;
          if (at > from && own.bottom + y > middle) next = Math.max(next, at);
          if (at < from && own.top + y < middle) next = Math.min(next, at);
        });
      }
      to = reach(from, next);
      setDrag({ from, to, x: grid ? x : 0, y, rects });
    };
    const roll = scroller && edgeScroll(scroller, track);
    call.current = beginDrag(event, {
      threshold: 3, touch,
      onStart: () => { rects = items().map((node) => node.getBoundingClientRect()); own = rects[from]!; setDrag({ from, to: from, x: 0, y: 0, rects }); },
      onMove: ({ x, y, dx, dy }) => { shift = { dx, dy }; roll?.move(x, y); track(); },
      onEnd: (kept) => { roll?.stop(); setDrag(null); if (kept) move(from, to); },
    });
  };

  const shiftOf = (at: number): CSSProperties | undefined => {
    if (!drag) return undefined;
    const { from, to, rects } = drag;
    if (at === from) return { transform: `translate(${drag.x}px, ${drag.y}px)`, zIndex: 2, transition: "none" };
    const by = at > from && at <= to ? -1 : at < from && at >= to ? 1 : 0;
    if (!by) return { transform: "none" };
    if (grid) {
      const slot = rects[at + by]!;
      return { transform: `translate(${slot.left - rects[at]!.left}px, ${slot.top - rects[at]!.top}px)` };
    }
    const space = rects.length > 1 ? Math.max(0, rects[1]!.top - rects[0]!.bottom) : 0;
    return { transform: `translateY(${by * (rects[from]!.height + space)}px)` };
  };

  return {
    /** 放在列表容器上 */
    box: { ref: box, "data-reorder-box": "" },
    dragging: drag?.from ?? null,
    grab,
    item: (at: number) => ({
      "data-reorder": at,
      "data-dragging": drag?.from === at || undefined,
      "data-shifting": (drag !== null && drag.from !== at) || undefined,
      style: shiftOf(at),
    }),
    /** 放在 Grip 上 */
    handle: (at: number) => ({
      "data-reorder-handle": "",
      disabled: disabled || count < 2 || !movable(at),
      "aria-label": words.moveHandle(name(at)),
      onPointerDown: grab(at, "now"),
      onKeyDown: (event: KeyboardEvent<HTMLElement>) => {
        if (isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
        const way = event.key === "ArrowUp" || (grid && event.key === "ArrowLeft") ? -1 : event.key === "ArrowDown" || (grid && event.key === "ArrowRight") ? 1 : 0;
        const wanted = way ? at + way : event.key === "Home" ? 0 : event.key === "End" ? count - 1 : undefined;
        if (wanted === undefined) return;
        event.preventDefault();
        event.stopPropagation();
        const to = reach(at, Math.max(0, Math.min(count - 1, wanted)));
        if (to === at) return;
        refocus.current = to;
        move(at, to);
      },
    }),
  };
}
