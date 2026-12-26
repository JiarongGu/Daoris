import {
  Component, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState,
  type CSSProperties, type HTMLAttributes, type KeyboardEvent, type PointerEvent, type ReactNode,
} from "react";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { useControlled, useElementSize, useLatest, useMergedRef } from "../../foundation/hooks.ts";
import { clamp, commandKey, cx, prefersStill, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useDocumentWords } from "../words.tsx";
import { PageJump, stepZoom, ZoomControl, zoomSteps, type ZoomLevel } from "./Zoom.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import "./page-viewer.css";

export interface PageSize {
  width: number;
  height: number;
}

export type Rotation = 0 | 90 | 180 | 270;
/** continuous 上下连着；spread 左右两页；single 一次一页。 */
export type PageLayout = "continuous" | "spread" | "single";

export interface PageRender {
  /** 从 1 起。 */
  page: number;
  /** 画出来的像素大小，不含旋转。 */
  width: number;
  height: number;
  scale: number;
}

export interface PageViewerProps extends Omit<HTMLAttributes<HTMLDivElement>, "onChange">, Pick<RootProps, "ref"> {
  total: number;
  /** 一页在 100% 时多大。每页不同就给函数，页码从 1 起。 */
  size: PageSize | ((page: number) => PageSize);
  /** 画一页。只画看得见的几页，画布、图片、文字都可以。 */
  renderPage: (page: PageRender) => ReactNode;
  /** 缩略图另有画法时用，默认就是把 renderPage 画小。 */
  renderThumbnail?: ((page: PageRender) => ReactNode) | undefined;
  page?: number | undefined;
  defaultPage?: number;
  onPageChange?: ((page: number) => void) | undefined;
  zoom?: ZoomLevel | undefined;
  defaultZoom?: ZoomLevel;
  onZoomChange?: ((zoom: ZoomLevel) => void) | undefined;
  layout?: PageLayout | undefined;
  defaultLayout?: PageLayout;
  onLayoutChange?: ((layout: PageLayout) => void) | undefined;
  rotation?: Rotation | undefined;
  onRotationChange?: ((rotation: Rotation) => void) | undefined;
  /** 双页时第一页单独放，像一本书的封面。 */
  cover?: boolean;
  /** 一开始就打开缩略图。 */
  thumbnails?: boolean;
  toolbar?: boolean;
  /** 工具条右端再放什么。 */
  actions?: ReactNode;
}

interface Row {
  pages: number[];
  width: number;
  height: number;
}

const PADDING = 24;
const GAP = 16;

/** 看固定页面的文档：扫描件、排好版的稿子、幻灯片。只画眼前的几页，缩放时指着的那一点不动。 */
export function PageViewer({
  total, size, renderPage, renderThumbnail, page: givenPage, defaultPage = 1, onPageChange, zoom: givenZoom, defaultZoom = "width", onZoomChange,
  layout: givenLayout, defaultLayout = "continuous", onLayoutChange, rotation: givenRotation, onRotationChange, cover = true, thumbnails = false, toolbar = true, actions, className, onKeyDown, ref, ...rest
}: PageViewerProps) {
  const words = useDocumentWords();
  const view = useRef<HTMLDivElement>(null);
  const room = useElementSize(view);
  const [page, setPage] = useControlled(givenPage, defaultPage, onPageChange);
  const [zoom, setZoom] = useControlled<ZoomLevel>(givenZoom, defaultZoom, onZoomChange);
  const [layout, setLayout] = useControlled<PageLayout>(givenLayout, defaultLayout, onLayoutChange);
  const [rotation, setRotation] = useControlled<Rotation>(givenRotation, 0, onRotationChange);
  const [thumbs, setThumbs] = useState(thumbnails);
  const [pan, setPan] = useState(false);
  const [scroll, setScroll] = useState(0);
  const here = clamp(page, 1, Math.max(1, total));
  const turned = rotation === 90 || rotation === 270;

  const sizeOf = useCallback((at: number): PageSize => {
    const own = typeof size === "function" ? size(at) : size;
    return turned ? { width: own.height, height: own.width } : own;
  }, [size, turned]);

  const rows = useMemo((): Row[] => {
    const groups: number[][] = [];
    if (total < 1) return [];
    if (layout === "single") groups.push([here]);
    else if (layout === "continuous") for (let at = 1; at <= total; at += 1) groups.push([at]);
    else for (let at = 1; at <= total;) {
      const pair = at === 1 && cover ? [1] : at + 1 <= total ? [at, at + 1] : [at];
      groups.push(pair);
      at += pair.length;
    }
    return groups.map((pages) => {
      const sizes = pages.map(sizeOf);
      return { pages, width: sizes.reduce((sum, own) => sum + own.width, 0), height: Math.max(...sizes.map((own) => own.height)) };
    });
  }, [layout, layout === "single" ? here : 0, total, cover, sizeOf]);

  const rowAt = Math.max(0, rows.findIndex((row) => row.pages.includes(here)));
  const scale = useMemo(() => {
    if (typeof zoom === "number") return clamp(zoom, zoomSteps[0], zoomSteps[zoomSteps.length - 1]);
    if (!room || rows.length === 0) return 1;
    const widest = zoom === "width" ? Math.max(...rows.map((row) => row.width)) : rows[rowAt].width;
    const wide = (room.width - PADDING * 2) / widest;
    const fit = zoom === "width" ? wide : Math.min(wide, (room.height - PADDING * 2) / rows[rowAt].height);
    return clamp(fit, 0.1, zoomSteps[zoomSteps.length - 1]);
  }, [zoom, room, rows, rowAt]);

  const tops = useMemo(() => {
    let at = PADDING;
    return rows.map((row) => { const top = at; at += row.height * scale + GAP; return top; });
  }, [rows, scale]);
  const height = rows.length === 0 ? 0 : tops[rows.length - 1] + rows[rows.length - 1].height * scale + PADDING;
  const width = Math.max(0, ...rows.map((row) => row.width * scale + (row.pages.length - 1) * 2)) + PADDING * 2;

  /* ---------- 缩放时留住指着的那一点 ---------- */

  const spot = useRef<{ row: number; down: number; across: number; x: number; y: number }>(undefined);
  const latest = useRef({ rows, tops, scale, width });
  const mark = useLatest((x?: number, y?: number) => {
    const node = view.current;
    if (!node) return;
    const now = latest.current;
    const px = x ?? node.clientWidth / 2;
    const py = y ?? Math.min(node.clientHeight / 3, 200);
    const at = node.scrollTop + py;
    const row = Math.max(0, now.tops.findLastIndex((top) => top <= at));
    const inner = Math.max(now.width, node.clientWidth);
    spot.current = { row, down: (at - now.tops[row]) / Math.max(1, now.rows[row].height * now.scale), across: (node.scrollLeft + px - inner / 2) / now.scale, x: px, y: py };
  });
  useLayoutEffect(() => {
    const node = view.current;
    const kept = spot.current;
    const before = latest.current;
    latest.current = { rows, tops, scale, width };
    if (!node || !kept || (before.scale === scale && before.rows === rows)) return;
    if (before.rows !== rows) return;
    node.scrollTop = tops[kept.row] + kept.down * rows[kept.row].height * scale - kept.y;
    node.scrollLeft = Math.max(width, node.clientWidth) / 2 + kept.across * scale - kept.x;
  }, [rows, tops, scale, width]);

  const wanted = useRef(scale);
  useEffect(() => { wanted.current = scale; }, [scale]);
  const zoomTo = useLatest((next: ZoomLevel, x?: number, y?: number) => {
    mark(x, y);
    if (typeof next === "number") wanted.current = next;
    setZoom(next);
  });

  /* ---------- 页码与滚动互相跟随 ---------- */

  const told = useRef(here);
  const goTo = useLatest((to: number, smooth = false) => {
    const next = clamp(to, 1, Math.max(1, total));
    told.current = next;
    const node = view.current;
    const at = latest.current.rows.findIndex((row) => row.pages.includes(next));
    if (node) {
      if (at >= 0 && layout !== "single") node.scrollTo({ top: latest.current.tops[at] - PADDING / 2, behavior: smooth && !prefersStill() ? "smooth" : "auto" });
      else node.scrollTop = 0;
    }
    if (next !== page) setPage(next);
  });
  useLayoutEffect(() => {
    if (here !== told.current) goTo(here);
  }, [here, goTo]);
  // 换排列、转方向之后仍停在这一页
  useLayoutEffect(() => { goTo(told.current); }, [layout, rotation, goTo]);
  const measured = room !== undefined;
  useLayoutEffect(() => { if (measured && told.current > 1) goTo(told.current); }, [measured, goTo]);

  const onScroll = useLatest(() => {
    const node = view.current;
    if (!node) return;
    setScroll(node.scrollTop);
    mark();
    if (layout === "single") return;
    const line = node.scrollTop + node.clientHeight * 0.4;
    const atEnd = node.scrollTop + node.clientHeight >= node.scrollHeight - 2 && node.scrollTop > 0;
    const at = atEnd ? latest.current.rows.length - 1 : Math.max(0, latest.current.tops.findLastIndex((top) => top <= line));
    const row = latest.current.rows[at];
    if (!row || row.pages.includes(told.current)) return;
    told.current = row.pages[0];
    setPage(row.pages[0]);
  });

  useEffect(() => {
    const node = view.current;
    if (!node) return;
    let frame = 0;
    const scrolled = () => { frame ||= requestAnimationFrame(() => { frame = 0; onScroll(); }); };
    // 要拦下浏览器自己的页面缩放，所以不能是被动监听
    const wheel = (event: WheelEvent) => {
      if (!event.ctrlKey && !event.metaKey) return;
      event.preventDefault();
      const rect = node.getBoundingClientRect();
      const delta = event.deltaMode === 0 ? event.deltaY : event.deltaY * 24;
      const next = clamp(wanted.current * Math.exp(-clamp(delta, -80, 80) * 0.0045), zoomSteps[0], zoomSteps[zoomSteps.length - 1]);
      zoomTo(next, event.clientX - rect.left, event.clientY - rect.top);
    };
    node.addEventListener("scroll", scrolled, { passive: true });
    node.addEventListener("wheel", wheel, { passive: false });
    return () => { cancelAnimationFrame(frame); node.removeEventListener("scroll", scrolled); node.removeEventListener("wheel", wheel); };
  }, [onScroll, zoomTo]);

  /* ---------- 拖着看、双指缩放 ---------- */

  const fingers = useRef(new Map<number, { x: number; y: number }>());
  const pinch = useRef<{ apart: number; scale: number }>(undefined);
  const [dragging, setDragging] = useState(false);
  const onDown = (event: PointerEvent<HTMLDivElement>) => {
    const node = view.current;
    if (!node) return;
    if (event.pointerType === "touch") {
      fingers.current.set(event.pointerId, { x: event.clientX, y: event.clientY });
      if (fingers.current.size === 2) {
        const [a, b] = [...fingers.current.values()];
        pinch.current = { apart: Math.hypot(a.x - b.x, a.y - b.y), scale };
      }
      return;
    }
    if (event.button !== 1 && !(event.button === 0 && pan)) return;
    event.preventDefault();
    node.focus({ preventScroll: true });
    node.setPointerCapture(event.pointerId);
    setDragging(true);
  };
  const onMove = (event: PointerEvent<HTMLDivElement>) => {
    const node = view.current;
    if (!node) return;
    if (dragging) { node.scrollLeft -= event.movementX; node.scrollTop -= event.movementY; return; }
    if (!fingers.current.has(event.pointerId)) return;
    fingers.current.set(event.pointerId, { x: event.clientX, y: event.clientY });
    if (!pinch.current || fingers.current.size !== 2) return;
    const [a, b] = [...fingers.current.values()];
    const rect = node.getBoundingClientRect();
    const next = clamp((pinch.current.scale * Math.hypot(a.x - b.x, a.y - b.y)) / Math.max(1, pinch.current.apart), zoomSteps[0], zoomSteps[zoomSteps.length - 1]);
    zoomTo(next, (a.x + b.x) / 2 - rect.left, (a.y + b.y) / 2 - rect.top);
  };
  const onUp = (event: PointerEvent<HTMLDivElement>) => {
    fingers.current.delete(event.pointerId);
    if (fingers.current.size < 2) pinch.current = undefined;
    setDragging(false);
  };

  const onKey = (event: KeyboardEvent<HTMLDivElement>) => {
    onKeyDown?.(event);
    if (event.defaultPrevented || (event.target as Element).closest("input, textarea, [role='menu'], [role='radiogroup'], [role='listbox']")) return;
    if (commandKey(event)) {
      if (event.key === "=" || event.key === "+") zoomTo(stepZoom(scale, 1));
      else if (event.key === "-") zoomTo(stepZoom(scale, -1));
      else if (event.key === "0") zoomTo("width");
      else return;
      event.preventDefault();
      return;
    }
    if (event.altKey || event.shiftKey) return;
    const by = layout === "spread" ? rows[rowAt]?.pages.length ?? 1 : 1;
    const node = view.current;
    const sideways = node ? node.scrollWidth > node.clientWidth + 1 : false;
    const to = event.key === "PageDown" || (event.key === "ArrowRight" && !sideways) ? here + by
      : event.key === "PageUp" ? here - 1 : event.key === "ArrowLeft" && !sideways ? here - 1
        : event.key === "Home" ? 1 : event.key === "End" ? total : undefined;
    if (to === undefined) return;
    event.preventDefault();
    goTo(to, true);
  };

  const seen = room?.height ?? 800;
  const first = Math.max(0, tops.findLastIndex((top) => top <= scroll) - 1);
  const drawn = rows.map((row, at) => ({ row, at })).filter(({ at }) => at >= first && tops[at] <= scroll + seen * 1.6);

  return (
    <div ref={ref} role="group" aria-label={words.pages} {...rest} className={cx("du-documents-viewer", className)} onKeyDown={onKey}>
      {toolbar && (
        <div className="du-documents-viewer-bar" role="toolbar" aria-label={words.pages}>
          <IconButton size="sm" icon="grid" label={words.thumbnails} pressed={thumbs} onClick={() => setThumbs(!thumbs)} />
          <PageJump page={here} total={total} onChange={(next) => goTo(next)} />
          <span className="du-documents-viewer-space" />
          <ZoomControl value={zoom} scale={scale} onChange={(next) => zoomTo(next)} />
          <span className="du-documents-viewer-space" />
          <Segments size="sm" label={words.layout} value={layout} onChange={setLayout} options={[
            { value: "continuous", label: words.layoutContinuous }, { value: "spread", label: words.layoutSpread }, { value: "single", label: words.layoutSingle },
          ]} />
          <IconButton size="sm" icon="redo" label={words.rotate} onClick={() => setRotation(((rotation + 90) % 360) as Rotation)} />
          <IconButton size="sm" icon="drag" label={words.pan} pressed={pan} onClick={() => setPan(!pan)} />
          {actions}
        </div>
      )}
      <div className="du-documents-viewer-main">
        {thumbs && <PageThumbnails total={total} page={here} size={size} rotation={rotation} render={renderThumbnail ?? renderPage} onSelect={(next) => goTo(next)} />}
        <div ref={view} className="du-documents-viewer-view" tabIndex={0} data-pan={pan || undefined} data-dragging={dragging || undefined}
          onPointerDown={onDown} onPointerMove={onMove} onPointerUp={onUp} onPointerCancel={onUp}>
          <div className="du-documents-viewer-room" style={{ width: Math.max(width, room?.width ?? 0), height: Math.max(height, room?.height ?? 0) }}>
            {drawn.map(({ row, at }) => (
              <div key={row.pages[0]} className="du-documents-viewer-row" style={{ top: layout === "single" && room ? Math.max(PADDING, (room.height - row.height * scale) / 2) : tops[at] }}>
                {row.pages.map((number) => {
                  const own = typeof size === "function" ? size(number) : size;
                  const box = sizeOf(number);
                  return (
                    <div key={number} role="group" aria-label={words.page(number)} aria-current={number === here ? "page" : undefined} data-page={number} className="du-documents-page" style={{ width: box.width * scale, height: box.height * scale }}>
                      <div className="du-documents-page-face" style={{ width: own.width * scale, height: own.height * scale, rotate: `${rotation}deg` }}>
                        <PageGuard page={number}><PageFace render={renderPage} page={number} width={own.width * scale} height={own.height * scale} scale={scale} /></PageGuard>
                      </div>
                    </div>
                  );
                })}
              </div>
            ))}
          </div>
        </div>
      </div>
    </div>
  );
}

/* renderPage 要在 PageGuard 里面才调用，出错时才接得住。 */
function PageFace({ render, page, width, height, scale }: PageRender & { render: (page: PageRender) => ReactNode }) {
  return <>{render({ page, width, height, scale })}</>;
}

/* 一页画坏了只影响那一页。 */
class PageGuard extends Component<{ page: number; children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  render() {
    return this.state.failed ? <PageFailed onRetry={() => this.setState({ failed: false })} /> : this.props.children;
  }
}

function PageFailed({ onRetry }: { onRetry: () => void }) {
  const words = useDocumentWords();
  const common = useWords();
  return <div className="du-documents-page-failed" role="alert"><span>{words.pageFailed}</span><Button size="xs" onClick={onRetry}>{common.retry}</Button></div>;
}

/* ---------- 缩略图 ---------- */

export interface PageThumbnailsProps extends Omit<HTMLAttributes<HTMLDivElement>, "onSelect">, Pick<RootProps, "ref"> {
  total: number;
  page: number;
  size: PageSize | ((page: number) => PageSize);
  render: (page: PageRender) => ReactNode;
  onSelect: (page: number) => void;
  rotation?: Rotation;
  /** 每张的最大宽度。 */
  width?: number;
}

/** 一列缩略图。上下键换页，只画看得见的。 */
export function PageThumbnails({ total, page, size, render, onSelect, rotation = 0, width = 92, className, ref, ...rest }: PageThumbnailsProps) {
  const words = useDocumentWords();
  const list = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(list, ref);
  const [near, setNear] = useState<ReadonlySet<number>>(new Set());
  useEffect(() => {
    const node = list.current;
    if (!node) return;
    const observer = new IntersectionObserver((entries) => {
      setNear((old) => {
        const next = new Set(old);
        for (const entry of entries) {
          const at = Number((entry.target as HTMLElement).dataset.thumb);
          if (entry.isIntersecting) next.add(at);
          else next.delete(at);
        }
        return next;
      });
    }, { root: node, rootMargin: "300px 0px" });
    node.querySelectorAll("[data-thumb]").forEach((thumb) => observer.observe(thumb));
    return () => observer.disconnect();
  }, [total]);
  useEffect(() => {
    const node = list.current;
    const thumb = node?.querySelector<HTMLElement>(`[data-thumb="${page}"]`);
    if (!node || !thumb) return;
    if (thumb.offsetTop < node.scrollTop + 8) node.scrollTop = thumb.offsetTop - 8;
    else if (thumb.offsetTop + thumb.offsetHeight > node.scrollTop + node.clientHeight - 8) node.scrollTop = thumb.offsetTop + thumb.offsetHeight - node.clientHeight + 8;
  }, [page]);
  const turned = rotation === 90 || rotation === 270;
  return (
    <div ref={outer} role="listbox" aria-label={words.thumbnails} {...rest} className={cx("du-documents-thumbs", className)} style={{ "--_thumb": `${width}px` } as CSSProperties}
      onKeyDown={(event) => {
        const to = event.key === "ArrowDown" ? page + 1 : event.key === "ArrowUp" ? page - 1 : event.key === "Home" ? 1 : event.key === "End" ? total : undefined;
        if (to === undefined) return;
        event.preventDefault();
        const next = clamp(to, 1, total);
        onSelect(next);
        list.current?.querySelector<HTMLElement>(`[data-thumb="${next}"]`)?.focus({ preventScroll: true });
      }}>
      {Array.from({ length: total }, (_, index) => {
        const number = index + 1;
        const own = typeof size === "function" ? size(number) : size;
        const scale = Math.min(width / (turned ? own.height : own.width), (width * 1.45) / (turned ? own.width : own.height));
        const box = { width: own.width * scale, height: own.height * scale };
        return (
          <div key={number} role="option" aria-selected={number === page} aria-label={words.page(number)} data-thumb={number} tabIndex={number === page ? 0 : -1} onClick={() => onSelect(number)}>
            <div className="du-documents-thumb-page" style={{ width: turned ? box.height : box.width, height: turned ? box.width : box.height }} inert>
              {near.has(number) && <div className="du-documents-page-face" style={{ ...box, rotate: `${rotation}deg` }}><PageGuard page={number}><PageFace render={render} page={number} {...box} scale={scale} /></PageGuard></div>}
            </div>
            <span aria-hidden="true">{number}</span>
          </div>
        );
      })}
    </div>
  );
}
