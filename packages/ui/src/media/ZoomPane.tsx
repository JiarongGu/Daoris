import { Icon } from "./core/icons.tsx";
import { useImperativeHandle, useState, type CSSProperties, type KeyboardEvent, type ReactNode, type Ref } from "react";
import { Button, IconButton } from "../foundation/button.tsx";
import { Waiting } from "./controls.tsx";
import { cx, isTyping, pointIn, useDrag } from "./core/hooks.ts";
import type { Size } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import { useZoom, type ZoomControl } from "./core/zoom.ts";
import "./styles/base.css";
import { Empty } from "../foundation/empty.tsx";
import "./styles/zoom.css";

export interface ZoomPaneHandle {
  zoomIn: () => void;
  zoomOut: () => void;
  fit: () => void;
  actual: () => void;
  rotate: (step?: 1 | -1) => void;
  /** 交给它一个按键，认得就返回 true。灯箱这类外壳用它转发快捷键。 */
  press: (key: string, shift?: boolean) => boolean;
}

export interface ZoomPaneProps {
  src?: string;
  alt: string;
  /** 原始宽高；不给就等图到了再量。 */
  width?: number;
  height?: number;
  /** 最多放大到几倍，1 是原大。默认 8。 */
  maxZoom?: number;
  /** zoom：滚轮直接缩放；modified：按住 Ctrl 或双指捏合才缩放；off：不接滚轮。默认 modified。 */
  wheel?: "zoom" | "modified" | "off";
  /** 适合窗口时四周留多少像素。默认 16。 */
  inset?: number;
  /** 显示缩放和旋转按钮。默认显示。 */
  toolbar?: boolean;
  /** 放大后显示缩略图。默认显示。 */
  overview?: boolean;
  /** 放在工具条末尾的按钮。 */
  actions?: ReactNode;
  /** 盖在图上的内容，坐标就是图片像素，跟着一起缩放。zoom 用来把线宽和字号除回去。 */
  overlay?: (state: { zoom: number; size: Size }) => ReactNode;
  /** 没放大时左右一划：-1 上一张，1 下一张。 */
  onSwipe?: (step: 1 | -1) => void;
  onZoomChange?: (zoom: number, fitted: boolean) => void;
  /** stage：深色底，专心看图；plain：跟随页面底色。 */
  variant?: "stage" | "plain";
  ref?: Ref<ZoomPaneHandle>;
  className?: string;
  style?: CSSProperties;
}

/** 看一张图的细节：滚轮、捏合、拖动、双击、键盘都能用。高度由外面给。 */
export function ZoomPane({
  src, alt, width, height, maxZoom, wheel, inset = 16, toolbar = true, overview = true, actions, overlay, onSwipe,
  onZoomChange, variant = "plain", ref, className, style,
}: ZoomPaneProps) {
  const words = useMediaWords();
  const [attempt, setAttempt] = useState(0);
  const token = `${attempt}:${src ?? ""}`;
  const [settled, setSettled] = useState<{ token: string; size?: Size }>();
  const arrived = settled?.token === token ? settled : undefined;
  const failed = arrived !== undefined && !arrived.size;
  const natural = width && height ? { width, height } : arrived?.size;
  const zoom = useZoom({ natural, maxZoom, wheel, inset, onSwipe, onZoomChange });

  useImperativeHandle(ref, () => ({
    zoomIn: zoom.zoomIn, zoomOut: zoom.zoomOut, fit: zoom.fit, actual: zoom.actual, rotate: zoom.rotate, press: zoom.press,
  }));

  const keys = (event: KeyboardEvent) => {
    if (event.ctrlKey || event.metaKey || event.altKey || isTyping(event.target)) return;
    if (zoom.press(event.key, event.shiftKey)) event.preventDefault();
  };

  return (
    <div className={cx("du-media-zoom", className)} data-tone={variant} data-theme={variant === "stage" ? "dark" : undefined} style={style} onKeyDown={keys}>
      <div ref={zoom.frame} className="du-media-zoom-frame" tabIndex={0} role="group" aria-label={alt} aria-description={words.zoomKeys}
        data-grab={zoom.fitted ? undefined : ""} data-held={zoom.held ? "" : undefined} {...zoom.handlers}
        style={{ touchAction: zoom.fitted && wheel !== "zoom" ? "pan-x pan-y" : "none" }}>
        {src && !failed && (
          <div className="du-media-zoom-layer" style={zoom.layer}>
            <img key={token} src={src} alt={alt} draggable={false} data-ready={arrived ? "" : undefined}
              onLoad={({ currentTarget: image }) => setSettled({
                token, size: { width: image.naturalWidth || width || 800, height: image.naturalHeight || height || 600 },
              })}
              onError={() => setSettled({ token })} />
            {arrived && overlay && natural && <div className="du-media-zoom-overlay">{overlay({ zoom: zoom.view.zoom, size: natural })}</div>}
          </div>
        )}
        {!src && <Empty icon="image" title={words.picturePending} />}
        {src && !arrived && <Waiting label={words.loading} />}
        {failed && (
          <Empty icon={<Icon name="broken" size="xl" />} tone="danger" actions={<Button size="sm" onClick={() => setAttempt((old) => old + 1)}>{words.retry}</Button>} title={words.pictureFailed} />
        )}
        {overview && arrived && !failed && src && !zoom.fitted && <Overview src={src} zoom={zoom} />}
      </div>
      {toolbar && <ZoomTools zoom={zoom} disabled={!arrived || failed}>{actions}</ZoomTools>}
    </div>
  );
}

/** 缩放、适合窗口、旋转。中间的百分数在“适合”和“原大”之间切换。 */
export function ZoomTools({ zoom, disabled, rotate = true, children }: {
  zoom: ZoomControl; disabled?: boolean; rotate?: boolean; children?: ReactNode;
}) {
  const words = useMediaWords();
  const percent = Math.round(zoom.view.zoom * 100);
  return (
    <div className="du-media-bar du-media-zoom-tools" role="toolbar" aria-label={words.zoomLevel(percent)}>
      <IconButton size="sm" icon="minus" label={words.zoomOut} shortcut="-" disabled={disabled || zoom.fitted} onClick={zoom.zoomOut} />
      <Button size="sm" variant="ghost" aria-label={words.zoomLevel(percent)} hint={zoom.fitted ? words.zoomActual : words.zoomFit} className="du-media-zoom-percent" disabled={disabled} onClick={zoom.fitted ? zoom.actual : zoom.fit}>
        {percent}%
      </Button>
      <IconButton size="sm" icon="plus" label={words.zoomIn} shortcut="plus" disabled={disabled || zoom.view.zoom >= zoom.ceiling * 0.999} onClick={zoom.zoomIn} />
      <IconButton size="sm" icon="fit" label={words.zoomFit} shortcut="0" disabled={disabled || zoom.fitted} onClick={zoom.fit} />
      {rotate && <>
        <span className="du-media-pipe" />
        <IconButton size="sm" icon="rotateLeft" label={words.rotateLeft} shortcut="Shift+R" disabled={disabled} onClick={() => zoom.rotate(-1)} />
        <IconButton size="sm" icon="rotateRight" label={words.rotateRight} shortcut="R" disabled={disabled} onClick={() => zoom.rotate(1)} />
      </>}
      {children && <><span className="du-media-pipe" />{children}</>}
    </div>
  );
}

const overviewSide = 132;

function Overview({ src, zoom }: { src: string; zoom: ZoomControl }) {
  const words = useMediaWords();
  const { content, view, frameSize, turns } = zoom;
  const scale = overviewSide / Math.max(content.width, content.height);
  const seen = {
    width: Math.min(content.width, frameSize.width / view.zoom),
    height: Math.min(content.height, frameSize.height / view.zoom),
  };
  const go = (element: HTMLElement, event: { clientX: number; clientY: number }) => {
    const at = pointIn(element, event);
    zoom.panTo((content.width / 2 - at.x / scale) * view.zoom, (content.height / 2 - at.y / scale) * view.zoom);
  };
  const drag = useDrag<HTMLElement>({
    start: (event) => {
      go(event.currentTarget, event);
      return event.currentTarget;
    },
    move: (element, _dx, _dy, event) => go(element, event),
    slop: 0,
  });
  const sideways = turns % 2 !== 0;
  return (
    <div className="du-media-overview" data-zoom-ignore="" title={words.overview} aria-hidden="true" {...drag}
      style={{ width: content.width * scale, height: content.height * scale }}>
      <img src={src} alt="" draggable={false} style={{
        width: (sideways ? content.height : content.width) * scale,
        height: (sideways ? content.width : content.height) * scale,
        transform: `translate(-50%, -50%) rotate(${turns * 90}deg)`,
      }} />
      <span style={{
        width: seen.width * scale,
        height: seen.height * scale,
        left: ((content.width - seen.width) / 2 - view.x / view.zoom) * scale,
        top: ((content.height - seen.height) / 2 - view.y / view.zoom) * scale,
      }} />
    </div>
  );
}
