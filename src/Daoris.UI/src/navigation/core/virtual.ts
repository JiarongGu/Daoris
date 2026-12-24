import { useCallback, useLayoutEffect, useMemo, useReducer, useRef, type RefObject } from "react";
import { useEvent } from "./react";

export interface VirtualOptions {
  count: number;
  /** A row's height before it has been seen. */
  estimate: (index: number) => number;
  keyOf: (index: number) => string;
  scroll: RefObject<HTMLElement | null>;
  overscan?: number;
  /** Draw every row. A short list needs no window on it, and the page can find its words. */
  all?: boolean;
}

/** The first index whose end is past `y`. */
export function rowAt(ends: Float64Array, y: number): number {
  let low = 0, high = ends.length - 1;
  while (low < high) {
    const middle = (low + high) >> 1;
    if (ends[middle]! > y) high = middle; else low = middle + 1;
  }
  return Math.max(low, 0);
}

/** Draws only the rows in sight. Heights are measured as rows appear, and a row above that turns out taller does not push what is being read. */
export function useVirtual({ count, estimate, keyOf, scroll, overscan = 6, all = false }: VirtualOptions) {
  const [version, redraw] = useReducer((n: number) => n + 1, 0);
  const heights = useRef(new Map<string, number>()), view = useRef({ top: 0, height: 0 });
  const guess = useEvent(estimate), name = useEvent(keyOf);
  const ends = useMemo(() => {
    const out = new Float64Array(count);
    let y = 0;
    for (let i = 0; i < count; i++) out[i] = y += heights.current.get(keyOf(i)) ?? estimate(i);
    return out;
    // `version` says a height changed.
  }, [count, estimate, keyOf, version]);
  const total = ends[count - 1] ?? 0, offset = useCallback((index: number) => index > 0 ? ends[index - 1] ?? 0 : 0, [ends]);

  useLayoutEffect(() => {
    const box = scroll.current;
    if (!box) return;
    const read = () => {
      const before = view.current;
      if (box.scrollTop === before.top && box.clientHeight === before.height) return;
      view.current = { top: box.scrollTop, height: box.clientHeight };
      redraw();
    };
    read();
    const watch = new ResizeObserver(read);
    watch.observe(box);
    box.addEventListener("scroll", read, { passive: true });
    return () => { watch.disconnect(); box.removeEventListener("scroll", read); };
  }, [scroll]);

  const latest = useRef(ends);
  latest.current = ends;
  const observer = useRef<ResizeObserver | null>(null);
  const rows = useRef(new Map<Element, string>());
  const measured = useEvent((entries: { target: Element; height: number }[]) => {
    let changed = false, above = 0;
    for (const { target, height } of entries) {
      const key = rows.current.get(target), index = Number((target as HTMLElement).dataset.index);
      if (key === undefined || !height) continue;
      const before = heights.current.get(key) ?? guess(index);
      if (Math.abs(before - height) < .5) { heights.current.set(key, before); continue; }
      heights.current.set(key, height);
      changed = true;
      if ((latest.current[index] ?? 0) <= view.current.top) above += height - before;
    }
    if (!changed) return;
    if (above && scroll.current) scroll.current.scrollTop += above;
    redraw();
  });
  useLayoutEffect(() => () => { observer.current?.disconnect(); observer.current = null; }, []);
  /** Put on each row that may be taller than its estimate, with `data-index`. */
  const measure = useCallback((node: HTMLElement | null) => {
    if (!node) return;
    observer.current ??= new ResizeObserver(entries => measured(entries.map(entry => ({ target: entry.target, height: (entry.target as HTMLElement).offsetHeight }))));
    const watch = observer.current;
    rows.current.set(node, name(Number(node.dataset.index)));
    watch.observe(node);
    return () => { rows.current.delete(node); watch.unobserve(node); };
  }, [measured, name]);

  const { top, height } = view.current, seen = height || 600;
  const first = all ? 0 : Math.max(rowAt(ends, top) - overscan, 0);
  /** The lowest row in sight. `last` is the lowest one drawn, which may be far below. */
  const lowest = count ? rowAt(ends, top + seen) : -1;
  const last = all ? count - 1 : Math.min(lowest + overscan, count - 1);

  const reveal = useEvent((index: number, where?: "nearest" | "center" | "start", inset?: number) => {
    const box = scroll.current;
    if (!box || index < 0 || index >= count) return;
    const over = inset ?? 0, from = offset(index), to = ends[index]!, low = box.scrollTop, high = low + box.clientHeight;
    if (where === "start") box.scrollTop = from - over;
    else if (where === "center") box.scrollTop = (from + to - box.clientHeight) / 2;
    else if (from - over < low) box.scrollTop = from - over;
    else if (to > high) box.scrollTop = to - box.clientHeight;
  });
  return { first, last, lowest, total, offset, ends, reveal, measure, top };
}
