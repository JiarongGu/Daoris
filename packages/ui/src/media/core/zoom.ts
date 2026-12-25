import { useCallback, useLayoutEffect, useRef, useState, type CSSProperties, type PointerEvent as ReactPointerEvent, type MouseEvent as ReactMouseEvent } from "react";
import { clamp, clampView, fitZoom, turned, zoomAt, type ZoomView } from "./geometry.ts";
import { pointFromCentre, useLatest } from "./hooks.ts";
import type { Point, Size } from "./types.ts";

export interface ZoomOptions {
  /** 内容的原始尺寸；还不知道时不画。 */
  natural?: Size;
  /** 最多放大到几倍，1 是原大。默认 8。 */
  maxZoom?: number;
  /** zoom：滚轮直接缩放；modified：按住 Ctrl 或双指捏合才缩放，平常滚页面；off：不接滚轮。默认 modified。 */
  wheel?: "zoom" | "modified" | "off";
  /** 适合窗口时四周留多少像素。 */
  inset?: number;
  /** 图比框小时也撑满。 */
  enlarge?: boolean;
  /** 没放大时左右一划：-1 上一张，1 下一张。 */
  onSwipe?: (step: 1 | -1) => void;
  onZoomChange?: (zoom: number, fitted: boolean) => void;
}

export interface ZoomControl {
  /** 交给取景框。几个同样大小的框可以共用，它们会一起动。 */
  frame: (element: HTMLElement | null) => (() => void) | undefined;
  frameSize: Size;
  /** 转过之后的内容尺寸。 */
  content: Size;
  view: ZoomView;
  /** 正好适合窗口。 */
  fitted: boolean;
  floor: number;
  ceiling: number;
  turns: number;
  held: boolean;
  handlers: {
    onPointerDown: (event: ReactPointerEvent<HTMLElement>) => void;
    onPointerMove: (event: ReactPointerEvent<HTMLElement>) => void;
    onPointerUp: (event: ReactPointerEvent<HTMLElement>) => void;
    onPointerCancel: (event: ReactPointerEvent<HTMLElement>) => void;
    onDoubleClick: (event: ReactMouseEvent<HTMLElement>) => void;
  };
  zoomTo: (zoom: number, point?: Point) => void;
  zoomIn: () => void;
  zoomOut: () => void;
  fit: () => void;
  actual: () => void;
  rotate: (step?: 1 | -1) => void;
  panTo: (x: number, y: number) => void;
  /** 处理一个按键，认得就返回 true。 */
  press: (key: string, shift?: boolean) => boolean;
  /** 给内容层：按原始尺寸摆好，再平移、缩放、旋转。 */
  layer: CSSProperties;
}

const step = 1.4;

/** 缩放、平移、捏合、旋转和键盘，画什么由调用的一方决定。 */
export function useZoom(options: ZoomOptions): ZoomControl {
  const { natural, maxZoom = 8, wheel = "modified", inset = 0, enlarge = false } = options;
  const [frameSize, setFrameSize] = useState<Size>({ width: 0, height: 0 });
  const [turns, setTurns] = useState(0);
  // null 就是“适合窗口”。窗口变了，合适的大小自然跟着变
  const [chosen, setChosen] = useState<ZoomView | null>(null);
  const [smooth, setSmooth] = useState(false);
  const [held, setHeld] = useState(false);

  const content = natural ? turned(natural, turns) : { width: 0, height: 0 };
  const floor = fitZoom(content, { width: frameSize.width - inset * 2, height: frameSize.height - inset * 2 }, enlarge);
  const ceiling = Math.max(maxZoom, floor);
  const view = chosen && floor > 0
    ? clampView({ ...chosen, zoom: clamp(chosen.zoom, floor, ceiling) }, content, frameSize)
    : { zoom: floor, x: 0, y: 0 };
  const fitted = view.zoom <= floor * 1.001;

  const live = useRef({ view, floor, ceiling, content, frameSize });
  useLayoutEffect(() => {
    live.current = { view, floor, ceiling, content, frameSize };
  });

  const change = (next: ZoomView, animate: boolean) => {
    const now = live.current;
    if (now.floor <= 0) return;
    const zoom = clamp(next.zoom, now.floor, now.ceiling);
    const settled = zoom <= now.floor * 1.001;
    const shown = settled ? { zoom: now.floor, x: 0, y: 0 } : clampView({ ...next, zoom }, now.content, now.frameSize);
    // 同一帧里可能来好几个滚轮事件，后一个要接着前一个算
    live.current = { ...now, view: shown };
    setSmooth(animate);
    setChosen(settled ? null : shown);
    if (zoom !== now.view.zoom) options.onZoomChange?.(zoom, settled);
  };

  const zoomTo = (zoom: number, point: Point = { x: 0, y: 0 }, animate = true) => {
    const now = live.current;
    change(zoomAt(now.view, clamp(zoom, now.floor, now.ceiling), point), animate);
  };
  const panTo = (x: number, y: number) => change({ ...live.current.view, x, y }, false);
  const pan = (dx: number, dy: number) => change({ zoom: live.current.view.zoom, x: live.current.view.x + dx, y: live.current.view.y + dy }, true);
  const fit = () => zoomTo(0);
  const rotate = (by: 1 | -1 = 1) => {
    setSmooth(true);
    setTurns((old) => old + by);
    setChosen(null);
  };

  const onWheel = useLatest((event: WheelEvent) => {
    const pinch = event.ctrlKey || event.metaKey;
    if (wheel === "off" || (wheel === "modified" && !pinch)) return;
    event.preventDefault();
    const amount = clamp(event.deltaY * (event.deltaMode === WheelEvent.DOM_DELTA_LINE ? 16 : 1), -60, 60);
    // 触控板捏合送来的数很小，滚轮一格则是一大步
    const factor = Math.exp(-amount * (pinch && Math.abs(amount) < 40 ? 0.012 : 0.004));
    zoomTo(live.current.view.zoom * factor, pointFromCentre(event.currentTarget as Element, event), false);
  });

  const frame = useCallback((element: HTMLElement | null) => {
    if (!element) return undefined;
    const read = () => {
      const { clientWidth: width, clientHeight: height } = element;
      setFrameSize((old) => (old.width === width && old.height === height ? old : { width, height }));
    };
    const roll = (event: WheelEvent) => onWheel.current(event);
    read();
    const observer = new ResizeObserver(read);
    observer.observe(element);
    // React 挂的滚轮监听是被动的，拦不住页面滚动
    element.addEventListener("wheel", roll, { passive: false });
    return () => {
      observer.disconnect();
      element.removeEventListener("wheel", roll);
    };
  }, [onWheel]);

  const pointers = useRef(new Map<number, Point>());
  const gesture = useRef<{ view: ZoomView; middle: Point; spread: number; fingers: number; fitted: boolean } | null>(null);

  const measure = () => {
    const points = [...pointers.current.values()];
    const [a, b] = points;
    if (!a) return null;
    if (!b) return { middle: a, spread: 0, fingers: 1 };
    return { middle: { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 }, spread: Math.hypot(a.x - b.x, a.y - b.y), fingers: 2 };
  };
  const begin = () => {
    const now = measure();
    const { view: from, floor: least } = live.current;
    gesture.current = now && { ...now, view: from, fitted: from.zoom <= least * 1.001 };
    setHeld(now !== null);
  };

  const release = (event: ReactPointerEvent<HTMLElement>, cancelled: boolean) => {
    if (!pointers.current.has(event.pointerId)) return;
    const from = gesture.current;
    const last = pointers.current.get(event.pointerId);
    pointers.current.delete(event.pointerId);
    if (!cancelled && from?.fitted && from.fingers === 1 && last) {
      const dx = last.x - from.middle.x;
      if (Math.abs(dx) > 56 && Math.abs(dx) > Math.abs(last.y - from.middle.y) * 1.5) options.onSwipe?.(dx < 0 ? 1 : -1);
    }
    begin();
  };

  const own = (target: EventTarget) => target instanceof Element && target.closest("button, a, input, [data-zoom-ignore]") !== null;

  const handlers: ZoomControl["handlers"] = {
    onPointerDown(event) {
      if (event.button !== 0 || own(event.target) || pointers.current.size >= 2) return;
      pointers.current.set(event.pointerId, pointFromCentre(event.currentTarget, event));
      event.currentTarget.setPointerCapture(event.pointerId);
      begin();
    },
    onPointerMove(event) {
      if (!pointers.current.has(event.pointerId)) return;
      pointers.current.set(event.pointerId, pointFromCentre(event.currentTarget, event));
      const from = gesture.current;
      const now = measure();
      if (!from || !now) return;
      if (from.fingers === 1 && from.fitted) return;
      const least = live.current.floor;
      const zoom = from.fingers === 2 && from.spread > 0
        ? clamp(from.view.zoom * now.spread / from.spread, least, live.current.ceiling)
        : from.view.zoom;
      const base = zoomAt(from.view, zoom, from.middle);
      change({ zoom, x: base.x + now.middle.x - from.middle.x, y: base.y + now.middle.y - from.middle.y }, false);
    },
    onPointerUp: (event) => release(event, false),
    onPointerCancel: (event) => release(event, true),
    onDoubleClick(event) {
      if (own(event.target)) return;
      const { view: now, floor: least } = live.current;
      if (now.zoom > least * 1.001) fit();
      else zoomTo(least < 0.9 ? 1 : least * 2, pointFromCentre(event.currentTarget, event));
    },
  };

  const press = (key: string, shift = false): boolean => {
    const { view: now, floor: least } = live.current;
    const reach = shift ? 200 : 56;
    switch (key) {
      case "+": case "=": zoomTo(now.zoom * step); return true;
      case "-": case "_": zoomTo(now.zoom / step); return true;
      case "0": fit(); return true;
      case "1": zoomTo(1); return true;
      case "r": case "R": rotate(shift ? -1 : 1); return true;
      default:
    }
    if (now.zoom <= least * 1.001) return false;
    switch (key) {
      case "ArrowLeft": pan(reach, 0); return true;
      case "ArrowRight": pan(-reach, 0); return true;
      case "ArrowUp": pan(0, reach); return true;
      case "ArrowDown": pan(0, -reach); return true;
      default: return false;
    }
  };

  return {
    frame, frameSize, content, view, fitted, floor, ceiling, turns, held, handlers, panTo, fit, rotate, press,
    zoomTo: (zoom, point) => zoomTo(zoom, point),
    zoomIn: () => zoomTo(live.current.view.zoom * step),
    zoomOut: () => zoomTo(live.current.view.zoom / step),
    actual: () => zoomTo(1),
    layer: {
      width: natural?.width ?? 0,
      height: natural?.height ?? 0,
      transform: `translate(-50%, -50%) translate(${view.x}px, ${view.y}px) scale(${view.zoom}) rotate(${turns * 90}deg)`,
      transition: smooth && !held ? "transform var(--du-normal) var(--du-ease)" : "none",
      imageRendering: view.zoom >= 4 ? "pixelated" : "auto",
    },
  };
}
