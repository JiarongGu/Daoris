import { RangeInput } from "../../foundation/Input.tsx";
import { useCallback, useEffect, useLayoutEffect, useRef, useState, type HTMLAttributes, type KeyboardEvent, type PointerEvent, type ReactNode, type WheelEvent } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { useControlled, useLatest } from "../../foundation/hooks.ts";
import { clamp, cx, prefersStill, type RootProps } from "../../foundation/utils.ts";
import { leafElements } from "../core/anchor.ts";
import { SEEK_EVENT, type SeekDetail } from "../core/dom.ts";
import { PAGED } from "../locate/follow.ts";
import { useDocumentWords } from "../words.tsx";
import "./paged-article.css";

export interface PagedArticleProps extends Omit<HTMLAttributes<HTMLDivElement>, "onChange">, Pick<RootProps, "ref"> {
  /** 一篇文章。滚动阅读用的那个 Article 原样放进来。 */
  children: ReactNode;
  /** 从 1 起。 */
  page?: number | undefined;
  defaultPage?: number;
  onPageChange?: ((page: number) => void) | undefined;
  onTotalChange?: ((total: number) => void) | undefined;
  /** 一屏几页。auto 在宽的地方摊开两页。 */
  spread?: "auto" | 1 | 2;
  /** 内容、字号这类影响排版的东西变了，就换一个值。 */
  version?: unknown;
  /** 下面的页码与滑条。 */
  footer?: boolean;
}

/**
 * 把流动的文章排成一页一页。
 * 用浏览器的分栏来断页，段落、列表都能从中间断开；选字、标注、查找照常能用，跳过去时会自己翻页。
 * 改变大小或字号之后，仍停在刚才读的那一段。
 */
export function PagedArticle({ children, page: given, defaultPage = 1, onPageChange, onTotalChange, spread = "auto", version, footer = true, className, onKeyDown, ref, ...rest }: PagedArticleProps) {
  const words = useDocumentWords();
  const view = useRef<HTMLDivElement>(null);
  const flow = useRef<HTMLDivElement>(null);
  const end = useRef<HTMLDivElement>(null);
  const spacer = useRef<HTMLDivElement>(null);
  const step = useRef(0);
  /* 这一页的第一段，重排之后靠它找回来。 */
  const kept = useRef<HTMLElement>(undefined);
  const [total, setTotal] = useState(1);
  const [page, setPage] = useControlled(given, defaultPage, onPageChange);
  const tell = useLatest(onTotalChange);
  const shown = clamp(page, 1, total);

  const keep = useCallback(() => {
    const node = view.current;
    if (!node) return;
    const { left, right } = node.getBoundingClientRect();
    const leaves = leafElements(node);
    kept.current = leaves.find((leaf) => { const rect = leaf.getBoundingClientRect(); return rect.left >= left - 2 && rect.left < right; })
      ?? leaves.find((leaf) => { const rect = leaf.getBoundingClientRect(); return rect.right > left && rect.left < right; });
  }, []);

  const pageAt = (left: number) => {
    const node = view.current;
    return node && step.current > 0 ? Math.floor((left - node.getBoundingClientRect().left + node.scrollLeft + 2) / step.current) + 1 : 1;
  };
  const turn = useLatest((to: number, smooth = true) => {
    const node = view.current;
    if (!node || step.current === 0) return;
    const next = clamp(to, 1, total);
    node.scrollTo({ left: (next - 1) * step.current, behavior: smooth && !prefersStill() ? "smooth" : "auto" });
    if (next !== page) setPage(next);
  });

  const arrange = useLatest(() => {
    const [node, text, mark, room] = [view.current, flow.current, end.current, spacer.current];
    if (!node || !text || !mark || !room || node.clientWidth === 0 || node.clientHeight === 0) return;
    const count = spread === "auto" ? (node.clientWidth >= 860 ? 2 : 1) : spread;
    const gap = count === 2 ? 72 : 48;
    const column = Math.floor((node.clientWidth - gap * (count - 1)) / count);
    text.style.columnCount = String(count);
    text.style.columnGap = `${gap}px`;
    text.style.width = `${column * count + gap * (count - 1)}px`;
    text.style.height = `${node.clientHeight}px`;
    node.style.setProperty("--_page", `${node.clientHeight}px`);
    node.dataset.columns = String(count);
    step.current = (column + gap) * count;
    const next = Math.floor(Math.max(0, mark.offsetLeft - text.offsetLeft) / step.current) + 1;
    // 最后一页可能只有半边，补足宽度才翻得到底
    room.style.left = `${next * step.current - gap - 1}px`;
    const back = kept.current?.isConnected ? clamp(pageAt(kept.current.getBoundingClientRect().left), 1, next) : clamp(page, 1, next);
    node.scrollLeft = (back - 1) * step.current;
    if (next !== total) { setTotal(next); tell(next); }
    if (back !== page) setPage(back);
    if (!kept.current?.isConnected) keep();
  });

  useLayoutEffect(() => { arrange(); }, [arrange, spread, version]);
  useEffect(() => {
    const node = view.current;
    const text = flow.current;
    if (!node || !text) return;
    let frame = 0;
    const ask = () => { frame ||= requestAnimationFrame(() => { frame = 0; arrange(); }); };
    const size = new ResizeObserver(ask);
    size.observe(node);
    const content = new MutationObserver(ask);
    content.observe(text, { childList: true, characterData: true, subtree: true });
    // 图片载入、折叠展开都会改变页数，它们不冒泡，所以在捕获阶段听
    text.addEventListener("load", ask, true);
    text.addEventListener("toggle", ask, true);
    void document.fonts.ready.then(ask);

    const onSeek = (event: Event) => {
      event.preventDefault();
      const { rect, smooth } = (event as CustomEvent<SeekDetail>).detail;
      arrange();
      const to = pageAt(rect().left);
      kept.current = undefined;
      turn(to, smooth);
      setTimeout(keep, 420);
    };
    // 选字拖到边上、读屏移动都会带着它滚，停下后对齐到整页
    const onSettled = () => {
      if (step.current === 0) return;
      const at = Math.round(node.scrollLeft / step.current);
      if (Math.abs(node.scrollLeft - at * step.current) > 1) node.scrollLeft = at * step.current;
      turn(at + 1, false);
      keep();
    };
    node.addEventListener(SEEK_EVENT, onSeek);
    node.addEventListener("scrollend", onSettled);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      content.disconnect();
      text.removeEventListener("load", ask, true);
      text.removeEventListener("toggle", ask, true);
      node.removeEventListener(SEEK_EVENT, onSeek);
      node.removeEventListener("scrollend", onSettled);
    };
  }, [arrange, turn, keep]);

  // 外面改了页码
  useEffect(() => {
    const node = view.current;
    if (!node || step.current === 0) return;
    if (Math.abs(node.scrollLeft - (shown - 1) * step.current) > 1 && Math.round(node.scrollLeft / step.current) !== shown - 1) turn(shown);
  }, [shown, turn]);

  const wheel = useRef({ sum: 0, until: 0, last: 0, at: 0 });
  const onWheel = (event: WheelEvent<HTMLDivElement>) => {
    if (event.ctrlKey || event.metaKey) return;
    const delta = Math.abs(event.deltaX) > Math.abs(event.deltaY) ? event.deltaX : event.deltaY;
    const inner = (event.target as Element).closest("pre, .du-documents-table-scroll");
    if (inner && (Math.abs(event.deltaX) > Math.abs(event.deltaY) ? inner.scrollWidth > inner.clientWidth : inner.scrollHeight > inner.clientHeight)) return;
    const state = wheel.current;
    const now = event.timeStamp;
    // 触控板松手后的余势越来越小，不算再翻一页
    const coasting = now - state.at < 60 && Math.abs(delta) <= state.last;
    state.at = now;
    state.last = Math.abs(delta);
    if (now < state.until || (state.until > 0 && coasting)) return;
    if (Math.sign(delta) !== Math.sign(state.sum)) state.sum = 0;
    state.sum += event.deltaMode === 0 ? delta : delta * 40;
    if (Math.abs(state.sum) < 48) return;
    turn(shown + Math.sign(state.sum));
    state.sum = 0;
    state.until = now + 380;
  };

  const swipe = useRef<{ x: number; y: number }>(undefined);
  const onUp = (event: PointerEvent<HTMLDivElement>) => {
    const from = swipe.current;
    swipe.current = undefined;
    if (!from || window.getSelection()?.isCollapsed === false) return;
    const x = event.clientX - from.x;
    if (Math.abs(x) > 48 && Math.abs(x) > Math.abs(event.clientY - from.y) * 1.6) turn(shown + (x < 0 ? 1 : -1));
  };

  const onKey = (event: KeyboardEvent<HTMLDivElement>) => {
    onKeyDown?.(event);
    if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey) return;
    if ((event.target as Element).closest("input, textarea, select, [contenteditable], [role='toolbar']")) return;
    if (event.key === " " && (event.target as Element).closest("button, a, summary, [data-du-mark]")) return;
    const to = event.key === "ArrowRight" || event.key === "PageDown" || (event.key === " " && !event.shiftKey) ? shown + 1
      : event.key === "ArrowLeft" || event.key === "PageUp" || event.key === " " ? shown - 1
        : event.key === "Home" ? 1 : event.key === "End" ? total : undefined;
    if (to === undefined) return;
    event.preventDefault();
    turn(to);
  };

  return (
    <div ref={ref} role="group" aria-roledescription={words.modePaged} aria-label={words.pages} {...rest} className={cx("du-documents-book", className)} onKeyDown={onKey}>
      <IconButton className="du-documents-book-side" icon="chevronLeft" round label={words.previousPage} hint={false} disabled={shown <= 1} onClick={() => turn(shown - 1)} />
      <div ref={view} {...{ [PAGED]: "" }} className="du-documents-book-view" tabIndex={0} onWheel={onWheel}
        onPointerDown={(event) => { swipe.current = event.pointerType === "touch" ? { x: event.clientX, y: event.clientY } : undefined; }} onPointerUp={onUp} onPointerCancel={() => { swipe.current = undefined; }}
        onFocus={(event) => {
          // Tab 走到别的页上的链接：浏览器只把它滚到边上，这里翻到整页
          if (event.target === event.currentTarget) return;
          const to = pageAt(event.target.getBoundingClientRect().left);
          if (to !== shown) turn(to, false);
        }}>
        <div ref={flow} className="du-documents-book-flow">{children}<div ref={end} className="du-documents-book-end" aria-hidden="true" /></div>
        <div ref={spacer} className="du-documents-book-spacer" aria-hidden="true" />
      </div>
      <IconButton className="du-documents-book-side" icon="chevronRight" round label={words.nextPage} hint={false} disabled={shown >= total} onClick={() => turn(shown + 1)} />
      {footer && (
        <footer className="du-documents-book-foot">
          <RangeInput min={1} max={Math.max(2, total)} value={shown} disabled={total < 2} aria-label={words.pageInput} aria-valuetext={`${words.page(shown)}，${words.pageOf(total)}`} onChange={(next) => turn(next, false)} />
          <span role="status">{shown} / {total}</span>
        </footer>
      )}
    </div>
  );
}
