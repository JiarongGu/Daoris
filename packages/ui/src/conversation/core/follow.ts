// Where the reader stands in a flow that grows at both ends. At the foot the view follows what is written; anywhere else the line being read stays where it is.
import { prefersStill } from "../../foundation/utils.ts";
import { useCallback, useLayoutEffect, useMemo, useRef, useState, type RefObject } from "react";
import { useLatestRef } from "../../foundation/hooks.ts";

export { prefersStill as calm };

const near = 56, far = 160;
/** A fold takes this long at most, and a smooth way down is over by then. */
const folding = 340, gliding = 900;
/** What is open around a place that was gone to at once has been read and drawn by then. */
const drawing = 1500;

export const topOf = (node: Element) => node.getBoundingClientRect().top;
const leftOf = (view: Element) => view.scrollHeight - view.clientHeight - view.scrollTop;
export const nearEnd = (view: Element) => leftOf(view) <= near;

/** The height at which someone reads: right below what is kept at the top. Over the last screen it comes down to the foot, or what stands there would never be the thing being read. */
export function readingLine(view: Element, clear: number): number {
  const from = clear + 8, left = Math.min(1, Math.max(0, leftOf(view) / view.clientHeight));
  return topOf(view) + from + (1 - left) * Math.max(0, view.clientHeight - from);
}

/** The first in a list that reaches below a line. They stand in order, so it is found by halving. */
export function reaching(list: ArrayLike<Element>, line: number): number {
  let low = 0, high = list.length - 1;
  while (low < high) {
    const middle = (low + high) >> 1;
    if (list[middle]!.getBoundingClientRect().bottom > line) high = middle; else low = middle + 1;
  }
  return low;
}

/** A place in the flow: a line, and how far below the top of the view it stood. */
export interface Spot {
  node: Element;
  offset: number;
  /** The entry it is in, for when the line itself was drawn anew. */
  entry?: string;
  entryOffset: number;
}

const lines = "p, li, pre, tr, h3, h4, h5, h6, blockquote";

/** The rows of a flow, in order. They stand in groups: put in among thousands, one more would have the browser go over all of them. */
export const rowsOf = (list: Element | null | undefined) => list ? [...list.children].flatMap(group => [...group.children] as HTMLElement[]) : [];
function rowAt(list: Element | null | undefined, n: number): HTMLElement | undefined {
  for (const { children } of list?.children ?? []) { if (n < children.length) return children[n] as HTMLElement; n -= children.length; }
}

/** The row of an entry, by where it stands among them. Where only some of the entries are drawn it is looked for. */
export function rowOf(list: Element | null | undefined, id: string, n: number): HTMLElement | undefined {
  const row = rowAt(list, n);
  return row?.dataset.entry === id ? row : list?.querySelector<HTMLElement>(`[data-entry="${CSS.escape(id)}"]`) ?? undefined;
}
/** The first row that reaches below a line, and how many stand above it. */
export function rowBelow(list: Element | null | undefined, line: number): { row?: HTMLElement; n: number } {
  const groups = list?.children;
  if (!groups?.length) return { n: 0 };
  const own = reaching(groups, line), rows = groups[own]!.children, at = reaching(rows, line);
  let n = at;
  for (let before = 0; before < own; before++) n += groups[before]!.children.length;
  return { row: rows[at] as HTMLElement | undefined, n };
}

function locate(view: Element, list: Element | null): Spot | undefined {
  const top = topOf(view), { row } = rowBelow(list, top);
  if (!row) return;
  const parts = [...row.querySelectorAll("[data-anchor]")].filter(part => !part.closest("[inert]"));
  const own = parts.find(part => part.getBoundingClientRect().bottom > top) ?? parts[0] ?? row;
  let node = own;
  // Inside a long answer it is the line at the top that has to stay, also when the whole answer wraps anew.
  if (topOf(own) < top - 48) {
    const inside = own.querySelectorAll(lines), line = inside.length ? inside[reaching(inside, top)]! : own;
    if (!line.closest("[inert]") && line.getBoundingClientRect().bottom > top) node = line;
  }
  return { node, offset: topOf(node) - top, entry: row.dataset.entry, entryOffset: topOf(row) - top };
}

/** Whether something inside the view takes this turn of the wheel for itself. */
function taken(target: EventTarget | null, view: Element): boolean {
  for (let node = target instanceof Element ? target : null; node && node !== view; node = node.parentElement)
    if (node.scrollTop > 0 && /auto|scroll/.test(getComputedStyle(node).overflowY)) return true;
  return false;
}

export interface Follow {
  /** At the foot, and staying there. */
  following: boolean;
  /** So far from the foot that a way back is worth offering. */
  away: boolean;
  toLatest: (smooth?: boolean) => void;
  /** Stops following, because the reader went to see something here. */
  hold: () => void;
  /** From here on someone else moves the view, until `note` says it has arrived and this is where the reader is now. */
  lead: () => void;
  note: () => void;
  /** Keeps one element under the pointer while something beside it opens or closes. With `least` it comes down to at least that far below the top. */
  pin: (node: Element, closing?: boolean, least?: number) => void;
  /** Puts the view right after the content changed. */
  settle: () => void;
  /** Where the reader is now, and back to such a place. */
  spot: () => Spot | undefined;
  go: (spot: Spot, smooth?: boolean) => void;
  /** How far from where it was noted a place is now. */
  strayed: (spot: Spot) => number;
}

/** `rows` holds the entries in groups, and `content` is everything that scrolls. `prepare` runs before the view is put right. */
export function useFollow(scroller: RefObject<HTMLElement | null>, content: RefObject<HTMLElement | null>, rows: RefObject<HTMLElement | null>, prepare?: () => void): Follow {
  const [following, setFollowing] = useState(true), [away, setAway] = useState(false), before = useLatestRef(prepare);
  const at = useRef({ following: true, top: 0, height: 0, spot: undefined as Spot | undefined, pinned: undefined as ReturnType<typeof setTimeout> | undefined, glide: 0, touched: false, pressed: false, picked: false, led: false, edge: undefined as number | undefined, tall: 0 });

  const set = useCallback((next: boolean) => {
    at.current.following = next;
    setFollowing(next);
    if (next) setAway(false);
    else at.current.glide = 0;
  }, []);
  const remember = useCallback(() => {
    const view = scroller.current;
    if (view && at.current.pinned === undefined) at.current.spot = locate(view, rows.current) ?? at.current.spot;
  }, [scroller, rows]);
  const unpin = useCallback(() => {
    clearTimeout(at.current.pinned);
    at.current.pinned = undefined;
  }, []);
  /** How far a place has moved since it was noted. */
  const drift = useCallback((spot: Spot) => {
    const top = topOf(scroller.current!), row = spot.node.isConnected ? undefined : spot.entry && rows.current?.querySelector(`[data-entry="${CSS.escape(spot.entry)}"]`);
    return spot.node.isConnected ? topOf(spot.node) - top - spot.offset : row ? topOf(row) - top - spot.entryOffset : 0;
  }, [scroller, rows]);

  const settle = useCallback(() => {
    const view = scroller.current, now = at.current;
    if (!view) return;
    before.current?.();
    // Something that opens above the view takes its room from the top. The lines stay where they are on the screen, not where they are in the view.
    const edge = topOf(view), slid = now.edge === undefined ? 0 : edge - now.edge;
    if (slid && Math.abs(slid + view.clientHeight - now.tall) <= 1 && now.spot) { now.spot.offset -= slid; now.spot.entryOffset -= slid; }
    now.edge = edge;
    now.tall = view.clientHeight;
    if (now.led) { now.top = view.scrollTop; now.height = view.scrollHeight; return; }
    if (!now.following && now.pinned === undefined && view.scrollHeight < now.height && leftOf(view) <= 2) set(true);
    if (now.following) {
      // A finger on the glass is reading; the view goes on when it lets go.
      if (now.touched) { /* stays */ }
      else if (performance.now() < now.glide) { if (view.scrollHeight !== now.height) view.scrollTo({ top: view.scrollHeight, behavior: "smooth" }); }
      else view.scrollTop = view.scrollHeight;
    } else if (now.spot) {
      const moved = drift(now.spot);
      if (Math.abs(moved) > 1) view.scrollTop += moved;
      setAway(leftOf(view) > far);
    }
    now.top = view.scrollTop;
    now.height = view.scrollHeight;
  }, [scroller, before, drift, set]);

  useLayoutEffect(() => {
    const view = scroller.current, inner = content.current, now = at.current;
    if (!view || !inner) return;
    const letGo = () => {
      unpin();
      if (!now.following || view.scrollTop <= 0) return;
      if (now.glide > performance.now()) view.scrollTo({ top: view.scrollTop });
      set(false);
      remember();
    };
    const scrolled = () => {
      if (now.led) { now.top = view.scrollTop; now.height = view.scrollHeight; setAway(leftOf(view) > far); return; }
      // Where the view was put by itself is not where the reader went, and the line it was put there for stays the one to keep.
      const own = !now.following && view.scrollTop === now.top;
      // A view that went up because the content became shorter was not moved by the reader, nor one that became taller and still stands at the foot.
      if (view.scrollTop < now.top - 1 && view.scrollHeight >= now.height && leftOf(view) > 1 && performance.now() >= now.glide) set(false);
      else if (nearEnd(view) && view.scrollTop > now.top) set(true);
      now.top = view.scrollTop;
      now.height = view.scrollHeight;
      if (now.following) return;
      setAway(leftOf(view) > far);
      if (!own) remember();
    };
    // The first turn upwards counts. Waiting for the scroll it causes would lose it to words arriving in the same moment.
    const wheeled = (event: WheelEvent) => { if (event.deltaY < 0 && !event.ctrlKey && !taken(event.target, view)) letGo(); else unpin(); };
    const keyed = (event: KeyboardEvent) => { if ((event.key === "PageUp" || event.key === "Home") && event.target === view) letGo(); };
    const touched = () => { now.touched = true; unpin(); }, lifted = () => { now.touched = false; if (now.following) settle(); };
    const pressed = () => { now.pressed = true; }, released = () => { now.pressed = false; };
    // Words being selected are not carried away from under the pointer.
    // A program's output keeps its own selection, which can reach past what is drawn, and tells of it.
    let within = false;
    const told = (event: Event) => { within = !!(event as CustomEvent<boolean>).detail; picking(); };
    const picking = () => {
      const selection = document.getSelection(), some = within || !!selection && !selection.isCollapsed && view.contains(selection.anchorNode);
      if (some && now.pressed && now.following && view.scrollTop > 0) { now.picked = true; set(false); remember(); }
      else if (!some && now.picked) { now.picked = false; if (nearEnd(view)) { set(true); settle(); } }
    };
    // A browser can drop the way down it was sent on just as the one before it came to its end. What was written by then would stay below.
    const arrived = () => { now.glide = 0; if (now.following && leftOf(view) > 1) settle(); };
    const on: [EventTarget, string, EventListener][] = [[view, "scroll", scrolled], [view, "scrollend", arrived], [view, "wheel", wheeled as EventListener], [view, "keydown", keyed as EventListener], [view, "touchstart", touched], [view, "touchend", lifted], [view, "touchcancel", lifted],
      [view, "pointerdown", pressed], [window, "pointerup", released], [window, "pointercancel", released], [document, "selectionchange", picking], [view, "du-pick", told]];
    for (const [target, name, listener] of on) target.addEventListener(name, listener, { passive: true });
    const watch = typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(settle);
    watch?.observe(inner);
    watch?.observe(view);
    return () => {
      for (const [target, name, listener] of on) target.removeEventListener(name, listener);
      watch?.disconnect();
      unpin();
    };
  }, [scroller, content, settle, remember, set, unpin]);

  const toLatest = useCallback((smooth = true) => {
    const view = scroller.current, now = at.current;
    unpin();
    now.picked = now.led = false;
    set(true);
    if (!view) return;
    before.current?.();
    // Over a long way a smooth move only makes the reader wait.
    const soft = smooth && !prefersStill() && leftOf(view) < view.clientHeight * 4 && leftOf(view) > 1;
    now.glide = soft ? performance.now() + gliding : 0;
    now.height = view.scrollHeight;
    view.scrollTo({ top: view.scrollHeight, behavior: soft ? "smooth" : "auto" });
  }, [scroller, set, before, unpin]);
  const hold = useCallback(() => {
    unpin();
    set(false);
    remember();
  }, [set, remember, unpin]);
  const lead = useCallback(() => { hold(); at.current.led = true; }, [hold]);
  const note = useCallback(() => {
    const view = scroller.current, now = at.current;
    if (!now.led) return;
    now.led = false;
    if (!view || now.following) return;
    now.top = view.scrollTop;
    now.height = view.scrollHeight;
    remember();
    setAway(leftOf(view) > far);
  }, [scroller, remember]);
  const pin = useCallback((node: Element, closing = false, least = -Infinity) => {
    const view = scroller.current, now = at.current, along = now.following;
    if (!view) return;
    hold();
    const offset = topOf(node) - topOf(view), row = node.closest<HTMLElement>("[data-entry]");
    now.spot = { node, offset: Math.max(offset, least), entry: row?.dataset.entry, entryOffset: row ? topOf(row) - topOf(view) : offset };
    now.pinned = setTimeout(() => {
      now.pinned = undefined;
      // Whoever opens something is about to read it, also where it still fits above the foot. What comes next must not carry it away.
      if (closing && (along || leftOf(view) <= 2)) { set(true); settle(); }
      else { remember(); setAway(leftOf(view) > far); }
    }, folding);
  }, [scroller, hold, set, settle, remember]);
  const spot = useCallback(() => scroller.current ? locate(scroller.current, rows.current) : undefined, [scroller, rows]);
  const go = useCallback((to: Spot, smooth = true) => {
    const view = scroller.current, now = at.current;
    if (!view) return;
    hold();
    const by = drift(to), soft = smooth && !prefersStill() && Math.abs(by) < view.clientHeight * 4;
    view.scrollTo({ top: view.scrollTop + by, behavior: soft ? "smooth" : "auto" });
    if (soft) return;
    // The scroll event comes later. The place gone to is the one to keep, also while what stands around it is still being drawn.
    now.spot = to;
    now.top = view.scrollTop;
    now.height = view.scrollHeight;
    // From then on it is the line itself that stays, also when the words wrap anew.
    setTimeout(() => { if (now.spot === to && !now.following) remember(); }, drawing);
  }, [scroller, hold, drift, remember]);
  const strayed = useCallback((from: Spot) => scroller.current ? drift(from) : 0, [scroller, drift]);

  return useMemo(() => ({ following, away, toLatest, hold, lead, note, pin, settle, spot, go, strayed }), [following, away, toLatest, hold, lead, note, pin, settle, spot, go, strayed]);
}
