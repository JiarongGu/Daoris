/**
 * 只画看得见的行。
 * 高度先按 `estimate` 估，画出来的行里会变高的（换行的代码、评论）交给 `measure` 实测。
 * 滚动的容器可以就是列表的父级，也可以隔着别的内容：位置总是按两者的实际距离算。
 */
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";

export type ScrollAlign = "start" | "center" | "nearest";

export interface VirtualOptions {
  count: number;
  /** 需要稳定的函数：它变了就重新排一遍。 */
  estimate: (index: number) => number;
  keyOf: (index: number) => string | number;
  /** 滚动的那个元素。用状态存（`ref={setView}`），它晚些才出现时这里才知道。 */
  scroller: HTMLElement | null;
  /** 换行方式或宽度变了，之前量的都不算数。 */
  epoch?: string;
  overscan?: number;
  /** 被粘住的页眉挡掉的高度：算第一行时减去它，滚动到某行时让开它。 */
  inset?: number;
  /** 滚到某行时额外让开的高度，例如钉在顶上的外层代码。 */
  headroom?: (index: number) => number;
  /** 正在用鼠标选文字时按下的那一行：滚远了也留着，选区才不会断。 */
  hold?: number | null;
  /** 全都画。短的用不着只画一段，页面自己的查找也找得到每一行。 */
  all?: boolean;
}

/** 为了留住选区最多多画这么多行。 */
const HOLD_LIMIT = 3000;

export interface VirtualRows {
  /** 交给高度等于 `total` 的那个元素。 */
  listRef: (node: HTMLDivElement | null) => void;
  start: number;
  end: number;
  /** 视野里的第一行，不含多画的。 */
  first: number;
  /** 视野里的最后一行，含。还没量到时是 -1。 */
  last: number;
  offset: number;
  total: number;
  measure: (node: HTMLElement | null) => (() => void) | undefined;
  scrollTo: (index: number, align?: ScrollAlign) => void;
  /** 纵坐标（相对视口）落在哪一行。 */
  indexAt: (clientY: number) => number;
  offsetOf: (index: number) => number;
}

interface Range { start: number; end: number; first: number; last: number }

export function useVirtualRows(options: VirtualOptions): VirtualRows {
  const { count, estimate, keyOf, scroller, epoch = "", overscan = 14, inset = 0, headroom, hold = null, all = false } = options;
  const [list, listRef] = useState<HTMLDivElement | null>(null);
  const sizes = useRef(new Map<string, number>());
  const live = useRef(new Set<HTMLElement>());
  const known = useRef(epoch);
  const [measured, setMeasured] = useState(0);
  const shift = useRef(0);

  const offsets = useMemo(() => {
    if (known.current !== epoch) {
      known.current = epoch;
      // 正画着的行若高度没变，浏览器不会再报一次，所以留着它们的；其余作废。
      const keep = new Set([...live.current].map((node) => node.dataset.key));
      for (const key of sizes.current.keys()) if (!keep.has(key)) sizes.current.delete(key);
    }
    const table = sizes.current;
    const result = new Float64Array(count + 1);
    let top = 0;
    for (let index = 0; index < count; index++) {
      result[index] = top;
      top += (table.size ? table.get(String(keyOf(index))) : undefined) ?? estimate(index);
    }
    result[count] = top;
    return result;
    // measured 只为在量到新高度后重排。
  }, [count, estimate, keyOf, epoch, measured]);

  const [range, setRange] = useState<Range>(() => ({ start: 0, end: Math.min(count, 60), first: 0, last: -1 }));

  const place = useRef({ offsets, count, inset, overscan, headroom });
  // 滚动事件与测量回调在两次画之间发生，要读到刚排好的位置。
  useLayoutEffect(() => { place.current = { offsets, count, inset, overscan, headroom }; });

  const find = useCallback((top: number) => {
    const { offsets: table, count: size } = place.current;
    let low = 0;
    let high = size;
    while (low < high) {
      const middle = (low + high) >> 1;
      if (table[middle + 1] <= top) low = middle + 1;
      else high = middle;
    }
    return Math.min(low, Math.max(0, size - 1));
  }, []);

  const refresh = useCallback(() => {
    const view = scroller;
    if (!view || !list) return;
    const { offsets: table, count: size, inset: covered, overscan: extra } = place.current;
    const top = view.getBoundingClientRect().top + view.clientTop - list.getBoundingClientRect().top;
    const bottom = top + view.clientHeight;
    let next: Range;
    if (size === 0 || bottom <= 0 || top >= table[size]) next = { start: 0, end: 0, first: 0, last: -1 };
    else {
      const first = find(Math.max(0, top + covered));
      const last = find(Math.max(0, bottom - 1));
      next = { start: Math.max(0, first - extra), end: Math.min(size, last + 1 + extra), first, last };
    }
    setRange((before) => before.start === next.start && before.end === next.end && before.first === next.first
      && before.last === next.last ? before : next);
  }, [find, list, scroller]);

  useLayoutEffect(() => {
    // 视野上方的行量出来比估的高，把差额补给滚动位置，眼前的内容就不跳。
    if (shift.current && scroller) scroller.scrollTop += shift.current;
    shift.current = 0;
    refresh();
  }, [offsets, inset, refresh, scroller]);

  useEffect(() => {
    const view = scroller;
    if (!view) return;
    refresh();
    view.addEventListener("scroll", refresh, { passive: true });
    const observer = new ResizeObserver(refresh);
    observer.observe(view);
    return () => {
      view.removeEventListener("scroll", refresh);
      observer.disconnect();
    };
  }, [refresh, scroller]);

  // 测量回调要一直是同一个，不然每次都重新量所有行；两头的元素另放一处给它读。
  const parts = useRef({ view: scroller, list });
  useLayoutEffect(() => { parts.current = { view: scroller, list }; });
  const observer = useRef<ResizeObserver | null>(null);
  const measure = useCallback((node: HTMLElement | null) => {
    if (!node) return undefined;
    observer.current ??= new ResizeObserver((entries) => {
      const { view, list: box } = parts.current;
      let changed = false;
      const edge = view && box ? view.getBoundingClientRect().top - box.getBoundingClientRect().top : 0;
      for (const entry of entries) {
        const row = entry.target as HTMLElement;
        const key = row.dataset.key;
        const index = Number(row.dataset.index);
        if (key === undefined || !row.isConnected) continue;
        const height = entry.borderBoxSize?.[0]?.blockSize ?? row.offsetHeight;
        const { offsets: table } = place.current;
        const before = sizes.current.get(key) ?? table[index + 1] - table[index];
        if (Math.abs(before - height) < 0.5) continue;
        sizes.current.set(key, height);
        changed = true;
        if (table[index + 1] <= edge) shift.current += height - before;
      }
      if (changed) setMeasured((count) => count + 1);
    });
    const watch = observer.current;
    const rows = live.current;
    watch.observe(node);
    rows.add(node);
    return () => {
      watch.unobserve(node);
      rows.delete(node);
    };
  }, []);
  useEffect(() => () => { observer.current?.disconnect(); observer.current = null; }, []);

  const pending = useRef(0);
  useEffect(() => () => cancelAnimationFrame(pending.current), []);
  const scrollTo = useCallback((index: number, align: ScrollAlign = "nearest") => {
    const go = (again: number) => {
      const { view, list: box } = parts.current;
      if (!view || !box) return;
      const { offsets: table, count: size, inset: fixed, headroom: extra } = place.current;
      const covered = fixed + (extra?.(index) ?? 0);
      if (index < 0 || index >= size) return;
      const base = box.getBoundingClientRect().top - view.getBoundingClientRect().top - view.clientTop + view.scrollTop;
      const top = base + table[index];
      const height = table[index + 1] - table[index];
      const room = view.clientHeight - covered;
      const from = view.scrollTop + covered;
      let target = view.scrollTop;
      if (align === "start") target = top - covered;
      else if (align === "center") target = top - covered - Math.max(0, (room - height) / 2);
      else if (top < from) target = top - covered;
      else if (top + height > from + room) target = Math.min(top - covered, top + height - view.clientHeight);
      if (Math.abs(target - view.scrollTop) >= 1) view.scrollTop = target;
      // 目标附近的行可能刚画出来才量到真高，再对一两次。
      if (again > 0) pending.current = requestAnimationFrame(() => go(again - 1));
    };
    cancelAnimationFrame(pending.current);
    go(2);
  }, []);

  const indexAt = useCallback((clientY: number) => {
    const { list: box } = parts.current;
    return box ? find(Math.max(0, clientY - box.getBoundingClientRect().top)) : 0;
  }, [find]);
  const offsetOf = useCallback((index: number) => place.current.offsets[index] ?? 0, []);

  // 行数刚变少时，上一次的范围可能越界，这一画先收住。
  let end = Math.min(range.end, count);
  let start = Math.min(range.start, end);
  if (hold !== null && hold < count && end > start && Math.abs(hold - range.first) < HOLD_LIMIT) {
    start = Math.min(start, hold);
    end = Math.max(end, hold + 1);
  }
  if (all) { start = 0; end = count; }
  return {
    listRef, start, end,
    first: Math.min(range.first, Math.max(0, count - 1)),
    last: Math.min(range.last, count - 1),
    offset: offsets[start], total: offsets[count],
    measure, scrollTo, indexAt, offsetOf,
  };
}
