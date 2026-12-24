/*
  带读者去某一处。

  滚动的阅读页、翻页的书、收起的折叠块都可能装着那段文字，所以分两步走：
  先在目标上发一个 open，收着它的外层各自展开；再发一个 seek，翻页的外层自己翻过去并取消它，
  没人接手才按普通滚动处理。
*/

import type { Box } from "../../foundation/place.ts";
import { prefersStill, scrollerOf } from "../../foundation/utils.ts";

export const OPEN_EVENT = "du-documents-open";
export const SEEK_EVENT = "du-documents-seek";

export interface SeekDetail {
  /** 目标此刻的位置。展开之后再量。 */
  rect: () => DOMRect;
  smooth: boolean;
}

export interface RevealOptions {
  /** 停在可视区从上往下的几分之几。 */
  at?: number;
  /** 已经看得见时也对齐过去。目录跳转要，查找不要。 */
  align?: boolean;
  smooth?: boolean;
  /** 到了之后亮一下。 */
  flash?: boolean;
  /** 到了之后把焦点也带过去。 */
  focus?: boolean;
}

export { scrollerOf };

export const isPage = (scroller: Element): boolean => scroller === document.scrollingElement || scroller === document.documentElement;

/** 可视区在窗口里的位置。 */
export function viewOf(scroller: Element): { top: number; bottom: number; height: number } {
  if (isPage(scroller)) return { top: 0, bottom: window.innerHeight, height: window.innerHeight };
  const { top } = scroller.getBoundingClientRect();
  return { top, bottom: top + scroller.clientHeight, height: scroller.clientHeight };
}

const elementOf = (node: Node): Element | null => (node instanceof Element ? node : node.parentElement);

/** 一段文字的位置。跨行时取第一行，跨很多段也不会把人带到中间。 */
export function firstRect(target: Range | Element): DOMRect {
  if (target instanceof Element) return target.getBoundingClientRect();
  const lines = [...target.getClientRects()].filter((rect) => rect.width > 0 || rect.height > 0);
  return lines[0] ?? target.getBoundingClientRect();
}

export function reveal(target: Range | Element, options: RevealOptions = {}): void {
  // 放到下一帧：调用它的多半是 React 的事件或副作用，要展开的块得等那边先画完
  requestAnimationFrame(() => {
    const element = target instanceof Element ? target : elementOf(target.startContainer);
    if (!element?.isConnected) return;
    const smooth = (options.smooth ?? true) && !prefersStill();
    element.dispatchEvent(new CustomEvent(OPEN_EVENT, { bubbles: true }));
    const seek = new CustomEvent<SeekDetail>(SEEK_EVENT, { bubbles: true, cancelable: true, detail: { rect: () => firstRect(target), smooth } });
    if (element.dispatchEvent(seek)) {
      const scroller = scrollerOf(element);
      const view = viewOf(scroller);
      const rect = firstRect(target);
      const comfortable = rect.top >= view.top + 48 && rect.bottom <= view.bottom - 48;
      if (options.align || !comfortable) {
        const inset = view.height * (options.at ?? 0.3);
        scroller.scrollTo({ top: scroller.scrollTop + rect.top - view.top - inset, behavior: smooth ? "smooth" : "auto" });
      }
    }
    if (options.focus && element instanceof HTMLElement) {
      if (!element.matches("a[href], button, input, [tabindex]")) element.tabIndex = -1;
      element.focus({ preventScroll: true });
    }
    if (options.flash) flash(element);
  });
}

/** 亮一下再淡掉，告诉读者落在哪里。 */
export function flash(element: Element): void {
  element.removeAttribute("data-du-flash");
  void (element as HTMLElement).offsetWidth;
  element.setAttribute("data-du-flash", "");
  setTimeout(() => element.removeAttribute("data-du-flash"), 1800);
}

/** 用选区的最后一行放工具条，离手最近。 */
export function selectionBox(range: Range, fromEnd: boolean): Box | undefined {
  const lines = [...range.getClientRects()].filter((rect) => rect.width > 1 && rect.height > 1);
  const rect = fromEnd ? lines[lines.length - 1] : lines[0];
  return rect && { left: rect.left, top: rect.top, width: rect.width, height: rect.height };
}

/* ---------- 不改动页面的着色 ---------- */

/**
 * 给几段文字着色，用的是 CSS Custom Highlight，不往正文里插元素。
 * 同名的着色由页面上所有文档共用，各自只增减自己的几段。
 */
export function paint(name: string, ranges: readonly Range[]): () => void {
  if (typeof Highlight === "undefined" || !CSS.highlights || ranges.length === 0) return () => undefined;
  let highlight = CSS.highlights.get(name);
  if (!highlight) {
    highlight = new Highlight();
    CSS.highlights.set(name, highlight);
  }
  const own = highlight;
  ranges.forEach((range) => own.add(range));
  return () => ranges.forEach((range) => own.delete(range));
}
