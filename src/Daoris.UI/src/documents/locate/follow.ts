import { useCallback, useEffect, useMemo, useRef, useState, type RefObject } from "react";
import { leafElement, leafElements } from "../core/anchor.ts";
import { isPage, scrollerOf, viewOf } from "../core/dom.ts";

/** 滚动、改变大小、内容变高时量一次，每帧最多一次。 */
function useMeasured(root: RefObject<HTMLElement | null>, measure: (node: HTMLElement) => void, version: unknown): void {
  const latest = useRef(measure);
  useEffect(() => { latest.current = measure; });
  useEffect(() => {
    const node = root.current;
    if (!node) return;
    let frame = 0;
    const ask = () => { frame ||= requestAnimationFrame(() => { frame = 0; latest.current(node); }); };
    const onScroll = (event: Event) => { if (event.target instanceof Node && event.target.contains(node)) ask(); };
    const observer = new ResizeObserver(ask);
    observer.observe(node);
    // 捕获阶段收得到任何外层的滚动，不必先认准是谁在滚；翻页的外层也是这样滚过去的
    document.addEventListener("scroll", onScroll, { capture: true, passive: true });
    window.addEventListener("resize", ask);
    ask();
    return () => {
      cancelAnimationFrame(frame);
      observer.disconnect();
      document.removeEventListener("scroll", onScroll, { capture: true });
      window.removeEventListener("resize", ask);
    };
  }, [root, version]);
}

/** 翻页阅读的外层带着这个属性，此时按左右而不是上下算。 */
export const PAGED = "data-du-paged";

/** 读者眼前的第一片文字。 */
export function visibleLeaf(root: HTMLElement): HTMLElement | undefined {
  const book = root.closest(`[${PAGED}]`)?.getBoundingClientRect();
  const view = viewOf(scrollerOf(root));
  return leafElements(root).find((leaf) => {
    const rect = leaf.getBoundingClientRect();
    return book ? rect.right > book.left + 2 : rect.bottom > view.top + 2;
  });
}

/**
 * 读者正在看哪一节。
 * hold 用在点了目录之后：文末几节滚不到顶，也让点中的那一节亮着，直到读者自己再滚。
 */
export function useActiveHeading(root: RefObject<HTMLElement | null>, ids: readonly string[], version?: unknown): [string | undefined, (id: string) => void] {
  const [active, setActive] = useState<string>();
  const held = useRef<string>(undefined);
  const key = ids.join("\n");
  const stable = useMemo(() => (key ? key.split("\n") : []), [key]);
  useMeasured(root, (node) => {
    const paged = node.closest(`[${PAGED}]`);
    const scroller = scrollerOf(node);
    const view = viewOf(scroller);
    const book = paged?.getBoundingClientRect();
    const seen = (rect: DOMRect) => (book ? rect.left >= book.left - 2 && rect.left < book.right : rect.bottom > view.top && rect.top < view.bottom);
    const passed = (rect: DOMRect) => (book ? rect.left < book.right - 4 : rect.top <= view.top + Math.min(160, view.height * 0.25));
    const atEnd = !book && scroller.scrollHeight > scroller.clientHeight + 4 && scroller.scrollTop + scroller.clientHeight >= scroller.scrollHeight - 2;
    let now = stable[0];
    let last: string | undefined;
    for (const id of stable) {
      const heading = leafElement(node, id);
      if (!heading) continue;
      const rect = heading.getBoundingClientRect();
      if (id === held.current && seen(rect)) { setActive(id); return; }
      if (passed(rect)) now = id;
      if (seen(rect)) last = id;
    }
    setActive(atEnd && last ? last : now);
  }, `${key}|${String(version ?? "")}`);

  useEffect(() => {
    const release = () => { held.current = undefined; };
    const types = ["wheel", "touchmove", "keydown", "pointerdown"] as const;
    types.forEach((type) => document.addEventListener(type, release, { capture: true, passive: true }));
    return () => types.forEach((type) => document.removeEventListener(type, release, { capture: true }));
  }, []);
  const hold = useCallback((id: string) => { held.current = id; setActive(id); }, []);
  return [active !== undefined && stable.includes(active) ? active : stable[0], hold];
}

export interface ReadingPlace {
  /** 0 到 1。 */
  progress: number;
  /** 离开开头超过一屏。 */
  away: boolean;
  /** 整篇一屏就放得下。 */
  short: boolean;
}

export function useReadingPlace(root: RefObject<HTMLElement | null>, version?: unknown): ReadingPlace {
  const [place, setPlace] = useState<ReadingPlace>({ progress: 0, away: false, short: true });
  useMeasured(root, (node) => {
    const scroller = scrollerOf(node);
    const view = viewOf(scroller);
    const rect = node.getBoundingClientRect();
    const length = rect.height - view.height;
    const gone = view.top - rect.top;
    const short = length <= 4;
    const progress = short ? 1 : Math.round(Math.min(1, Math.max(0, gone / length)) * 1000) / 1000;
    const away = gone > view.height;
    setPlace((old) => (old.progress === progress && old.away === away && old.short === short ? old : { progress, away, short }));
  }, version);
  return place;
}

/** 让目录里亮着的那一行留在目录自己的可视区里，不带动整页。 */
export function keepInView(row: HTMLElement): void {
  const scroller = scrollerOf(row);
  if (isPage(scroller)) return;
  const view = viewOf(scroller);
  const rect = row.getBoundingClientRect();
  if (rect.top < view.top + 24) scroller.scrollTop -= view.top + 24 - rect.top;
  else if (rect.bottom > view.bottom - 24) scroller.scrollTop += rect.bottom - view.bottom + 24;
}
