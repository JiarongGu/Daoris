import { useLayoutEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent } from "react";
import { announce } from "./announce.ts";
import { beginDrag, edgeScroll } from "./drag.ts";
import { useLatestRef } from "./hooks.ts";
import { clamp, isComposing } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./grip.css";

/** 一项在列表里占的地方。照排版算，不带拖动时的位移。 */
interface Spot { left: number; top: number; width: number; height: number }
interface Drag { from: number; to: number; x: number; y: number; spots: readonly Spot[] }

export interface ReorderOptions {
  /** 每一项的编号，按现在的先后。手里拿着一项时外面的单子变了，靠它认出谁还在。 */
  keys: readonly string[];
  /** 松手时才说，位置照那时候的单子算。 */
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
const spotOf = (node: HTMLElement): Spot => ({ left: node.offsetLeft, top: node.offsetTop, width: node.offsetWidth, height: node.offsetHeight });

/** 调整先后。拖把手，或在把手上按方向键、Home、End；Esc 放弃。没有把手的，用 grab 让整项能拖。 */
export function useReorder<T extends HTMLElement = HTMLDivElement>({ keys, onMove, name, grid, disabled, movable = always }: ReorderOptions) {
  const words = useWords(), box = useRef<T>(null), [drag, setDrag] = useState<Drag | null>(null), refocus = useRef<number | null>(null), call = useRef<() => void>(undefined);
  const now = useLatestRef({ keys, onMove, name, movable }), changed = useRef<() => void>(undefined), count = keys.length;
  const items = () => [...(box.current?.querySelectorAll<HTMLElement>("[data-reorder]") ?? [])].filter((node) => node.parentElement?.closest("[data-reorder-box]") === box.current);

  useLayoutEffect(() => {
    if (refocus.current === null) return;
    // 元素换了位置会丢焦点，还给它
    items()[refocus.current]?.querySelector<HTMLElement>("[data-reorder-handle]")?.focus();
    refocus.current = null;
  });
  useLayoutEffect(() => changed.current?.(), [keys.join("\n")]);
  useLayoutEffect(() => () => call.current?.(), []);

  const reach = (from: number, to: number) => {
    const way = Math.sign(to - from), { movable } = now.current;
    let at = from;
    while (at !== to && movable(at + way)) at += way;
    return at;
  };
  const move = (from: number, wanted: number) => {
    const { keys, name, onMove, movable } = now.current, to = movable(from) ? reach(from, clamp(wanted, 0, keys.length - 1)) : from;
    if (to === from) return;
    onMove(from, to);
    announce(words.movedTo(name(from), to + 1, keys.length));
  };

  const grab = (at: number, touch: "now" | "hold" = "hold") => (event: PointerEvent<HTMLElement>) => {
    if (disabled || count < 2 || !movable(at)) return;
    const key = keys[at]!, place = () => now.current.keys.indexOf(key);
    let spots: Spot[] = [], first: Spot | undefined, to = at, shift = { dx: 0, dy: 0 };
    let scroller: HTMLElement | null = box.current;
    while (scroller && !(scroller.scrollHeight > scroller.clientHeight + 1 && /auto|scroll/.test(getComputedStyle(scroller).overflowY))) scroller = scroller.parentElement;
    const began = scroller?.scrollTop ?? 0;
    const measure = () => { spots = items().map(spotOf); first ??= spots[place()]; };
    const track = () => {
      const from = place(), own = spots[from];
      if (!own || !first) return;
      // 前面少了一项，它自己的位置也跟着上去，差的补在位移里，才还在指针下面。
      const x = shift.dx + first.left - own.left, y = shift.dy + first.top - own.top + (scroller?.scrollTop ?? 0) - began;
      let next = from;
      if (grid) {
        const cx = own.left + own.width / 2 + x, cy = own.top + own.height / 2 + y;
        let best = Infinity;
        spots.forEach((spot, at) => { const far = Math.hypot(spot.left + spot.width / 2 - cx, spot.top + spot.height / 2 - cy); if (far < best) { best = far; next = at; } });
      } else {
        // 越过相邻一项的中线才换
        spots.forEach((spot, at) => {
          const middle = spot.top + spot.height / 2;
          if (at > from && own.top + own.height + y > middle) next = Math.max(next, at);
          if (at < from && own.top + y < middle) next = Math.min(next, at);
        });
      }
      to = reach(from, next);
      setDrag({ from, to, x: grid ? x : 0, y, spots });
    };
    const roll = scroller && edgeScroll(scroller, track);
    call.current = beginDrag(event, {
      threshold: 3, touch,
      onStart: () => {
        measure(); track();
        // 拿着的这一项自己走了，就没有什么可放的。
        changed.current = () => { if (place() < 0) call.current?.(); else { measure(); track(); } };
      },
      onMove: ({ x, y, dx, dy }) => { shift = { dx, dy }; roll?.move(x, y); track(); },
      onEnd: (kept) => { changed.current = undefined; roll?.stop(); setDrag(null); if (kept && place() >= 0) move(place(), to); },
    });
  };

  const shiftOf = (at: number): CSSProperties | undefined => {
    if (!drag) return undefined;
    const { from, to, spots } = drag, own = spots[at], held = spots[from];
    if (at === from) return { transform: `translate(${drag.x}px, ${drag.y}px)`, zIndex: 2, transition: "none" };
    const by = at > from && at <= to ? -1 : at < from && at >= to ? 1 : 0;
    if (!by || !own || !held) return { transform: "none" };
    if (grid) {
      const slot = spots[at + by]!;
      return { transform: `translate(${slot.left - own.left}px, ${slot.top - own.top}px)` };
    }
    const space = spots.length > 1 ? Math.max(0, spots[1]!.top - spots[0]!.top - spots[0]!.height) : 0;
    return { transform: `translateY(${by * (held.height + space)}px)` };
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
        const to = reach(at, clamp(wanted, 0, count - 1));
        if (to === at) return;
        refocus.current = to;
        move(at, to);
      },
    }),
  };
}
