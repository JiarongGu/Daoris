import { useCallback, useLayoutEffect, useMemo, useRef, useState, type RefObject } from "react";
import { useLatest } from "../../foundation/hooks.ts";

/**
 * 一长串行的位置。大多数行同高，少数行（展开的详情、多行内容）单独记录差额。
 * 差额放在树状数组里，查位置和按位置查行都是对数时间，十万行里改一行的高度不用重算其余。
 */
export class SizeIndex {
  readonly count: number;
  readonly estimate: number;
  private readonly tree: Float64Array;
  private readonly own = new Map<number, number>();

  constructor(count: number, estimate: number) {
    this.count = count;
    this.estimate = estimate;
    this.tree = new Float64Array(count + 1);
  }

  size(index: number): number {
    return this.own.get(index) ?? this.estimate;
  }

  /** 返回和原来的差额，没变就是 0。 */
  set(index: number, size: number): number {
    if (index < 0 || index >= this.count) return 0;
    const change = size - this.size(index);
    if (change === 0) return 0;
    this.own.set(index, size);
    for (let at = index + 1; at <= this.count; at += at & -at) this.tree[at]! += change;
    return change;
  }

  /** 第 index 行的顶边。index 等于总数时就是总高。 */
  offset(index: number): number {
    let extra = 0;
    for (let at = Math.min(index, this.count); at > 0; at -= at & -at) extra += this.tree[at]!;
    return Math.min(index, this.count) * this.estimate + extra;
  }

  get total(): number {
    return this.offset(this.count);
  }

  /** 这个位置落在哪一行。 */
  at(position: number): number {
    if (this.count === 0) return -1;
    let index = 0, passed = 0;
    for (let step = 2 ** Math.floor(Math.log2(this.count)); step > 0; step >>= 1) {
      const next = index + step;
      if (next > this.count) continue;
      const reach = passed + step * this.estimate + this.tree[next]!;
      if (reach <= position) { index = next; passed = reach; }
    }
    return Math.min(index, this.count - 1);
  }
}

export interface VirtualOptions {
  count: number;
  /** 一行通常多高。 */
  estimate: number;
  scroller: RefObject<HTMLElement | null>;
  /** 量过高度的行现在排第几；不再需要单独高度时返回 -1。 */
  indexOf?: (key: string) => number;
  /** 行的内容或次序变了就换一个新的引用，位置随之重算。 */
  version?: unknown;
  overscan?: number;
  /** 吸顶的表头和吸底的合计各占多高，滚到某行时要让开它们。 */
  before?: number;
  after?: number;
  /** 即使滚出视野也留在页面里的一行，键盘停在上面。 */
  keep?: number;
}

export interface Virtual {
  /** 已经量过外框。在那之前 start 和 end 只是估计，不能拿来判断有没有滚到底。 */
  ready: boolean;
  indexes: number[];
  /** 不含多画的部分，眼睛真正看到的首末两行。 */
  start: number;
  end: number;
  total: number;
  offset: (index: number) => number;
  size: (index: number) => number;
  /** 交给高度不定的行作为 ref，量到的高度会记住。 */
  measure: (key: string) => (node: HTMLElement | null) => (() => void) | void;
  scrollTo: (index: number, align?: "nearest" | "start" | "center" | "end") => void;
  onScroll: () => void;
}

const stride = 4;

export function useVirtual({ count, estimate, scroller, indexOf, version, overscan = 6, before = 0, after = 0, keep = -1 }: VirtualOptions): Virtual {
  const known = useRef(new Map<string, number>());
  const nodes = useRef(new Map<Element, string>());
  const find = useLatest(indexOf);
  const [range, setRange] = useState({ start: 0, end: 24, ready: false });
  const [revision, setRevision] = useState(0);

  const sizes = useMemo(() => {
    const index = new SizeIndex(count, estimate);
    if (indexOf) for (const [key, size] of known.current) index.set(indexOf(key), size);
    return index;
    // indexOf 每次渲染都可能是新函数，真正的变化由 version 说明。
  }, [count, estimate, version]);

  const read = useCallback(() => {
    const node = scroller.current;
    if (!node) return;
    const top = Math.max(0, node.scrollTop);
    const view = Math.max(0, node.clientHeight - before - after);
    // 按四行一组取整，慢慢滚的时候不必每一像素都重画。
    const start = Math.max(0, Math.floor(sizes.at(top) / stride) * stride);
    const end = Math.min(sizes.count, Math.ceil((sizes.at(top + view) + 1) / stride) * stride);
    setRange((old) => old.ready && old.start === start && old.end === end ? old : { start, end, ready: true });
  }, [scroller, sizes, before, after]);

  useLayoutEffect(read, [read, revision]);

  useLayoutEffect(() => {
    const node = scroller.current;
    if (!node) return;
    const observer = new ResizeObserver(read);
    observer.observe(node);
    return () => observer.disconnect();
  }, [scroller, read]);

  const took = useLatest((entries: ResizeObserverEntry[]) => {
    const node = scroller.current;
    let shift = 0, changed = false;
    for (const entry of entries) {
      const key = nodes.current.get(entry.target);
      const height = entry.borderBoxSize[0]?.blockSize ?? entry.contentRect.height;
      if (key === undefined || height === 0) continue;
      known.current.set(key, height);
      const index = find(key) ?? -1;
      const above = node ? sizes.offset(index) + sizes.size(index) <= node.scrollTop : false;
      const change = sizes.set(index, height);
      if (change !== 0) { changed = true; if (above) shift += change; }
    }
    // 上方的行变高时把滚动位置一起推下去，正在看的内容不动。
    if (shift && node) node.scrollTop += shift;
    if (changed) setRevision((n) => n + 1);
  });

  const watcher = useRef<ResizeObserver>(undefined);
  useLayoutEffect(() => () => { watcher.current?.disconnect(); watcher.current = undefined; }, []);

  // 同一行每次拿到同一个 ref，已经画好的行不会因此重画。
  const refs = useRef(new Map<string, ReturnType<Virtual["measure"]>>());
  const measure = useCallback<Virtual["measure"]>((key) => {
    let known = refs.current.get(key);
    if (!known) refs.current.set(key, known = (node) => {
      if (!node) return;
      watcher.current ??= new ResizeObserver((entries) => { took(entries); });
      const observer = watcher.current;
      nodes.current.set(node, key);
      observer.observe(node);
      return () => { observer.unobserve(node); nodes.current.delete(node); };
    });
    return known;
  }, [took]);

  const scrollTo = useCallback<Virtual["scrollTo"]>((index, align = "nearest") => {
    const node = scroller.current;
    if (!node || index < 0 || index >= sizes.count) return;
    const top = sizes.offset(index), bottom = top + sizes.size(index);
    const view = node.clientHeight - before - after;
    const from = node.scrollTop, to = from + view;
    if (align === "start") node.scrollTop = top;
    else if (align === "end") node.scrollTop = bottom - view;
    else if (align === "center") node.scrollTop = top - (view - (bottom - top)) / 2;
    else if (top < from) node.scrollTop = top;
    else if (bottom > to) node.scrollTop = Math.min(top, bottom - view);
    read();
  }, [scroller, sizes, before, after, read]);

  const from = Math.max(0, Math.min(range.start, sizes.count) - overscan), until = Math.min(sizes.count, range.end + overscan);
  const indexes: number[] = [];
  if (keep >= 0 && keep < from) indexes.push(keep);
  for (let index = from; index < until; index++) indexes.push(index);
  if (keep >= until && keep < sizes.count) indexes.push(keep);

  return {
    ready: range.ready, indexes, start: Math.min(range.start, sizes.count), end: Math.min(range.end, sizes.count), total: sizes.total,
    offset: (index) => sizes.offset(index), size: (index) => sizes.size(index), measure, scrollTo, onScroll: read,
  };
}
