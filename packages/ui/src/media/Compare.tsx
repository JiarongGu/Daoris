import type { RootProps } from "../foundation/utils.ts";
import { Badge } from "../foundation/status.tsx";
import { Icon } from "./core/icons.tsx";
import { useState, type CSSProperties, type KeyboardEvent } from "react";
import { Button } from "../foundation/button.tsx";
import { Range, Waiting } from "./controls.tsx";
import { clamp } from "./core/geometry.ts";
import { cx, isTyping, pointIn, useControlled, useDrag } from "./core/hooks.ts";
import type { Size } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import { useZoom } from "./core/zoom.ts";
import { ZoomTools } from "./ZoomPane.tsx";
import "./styles/base.css";
import "./styles/compare.css";
import { Segments, type SegmentOption } from "../foundation/segments.tsx";
import { Empty } from "../foundation/empty.tsx";
import "./styles/zoom.css";

/** slide：拉开分界线；side：左右并排；fade：叠在一起调浓淡；difference：只亮出不同的地方。 */
export type CompareMode = "slide" | "side" | "fade" | "difference";

export interface ComparePicture {
  src: string;
  alt: string;
  /** 角上的字；默认“之前”“之后”。 */
  label?: string;
}

export interface CompareProps extends RootProps {
  before: ComparePicture;
  after: ComparePicture;
  mode?: CompareMode;
  defaultMode?: CompareMode;
  onModeChange?: (mode: CompareMode) => void;
  /** 允许哪几种方式；只给一种就不显示切换。 */
  modes?: readonly CompareMode[];
  /** 分界线或浓度，0 到 100。 */
  position?: number;
  defaultPosition?: number;
  onPositionChange?: (position: number) => void;
  /** 画面的宽高比；默认跟随“之前”那张。 */
  ratio?: number;
  maxZoom?: number;
}

const icons = { slide: "slide", side: "columns", fade: "layers", difference: "difference" } as const;
const every: readonly CompareMode[] = ["slide", "side", "fade", "difference"];

/** 两张图对着看。缩放和平移两边同步。 */
export function Compare({
  before, after, mode, defaultMode = "slide", onModeChange, modes = every, position, defaultPosition = 50, onPositionChange,
  ratio, maxZoom, className, style, ref,
}: CompareProps) {
  const words = useMediaWords();
  const [way, setWay] = useControlled<CompareMode>(mode, modes.includes(defaultMode) ? defaultMode : modes[0], onModeChange);
  const [share, setShare] = useControlled(position, defaultPosition, onPositionChange);
  const [attempt, setAttempt] = useState(0);
  const [sizes, setSizes] = useState<Record<string, Size | null>>({});
  const token = (picture: ComparePicture) => `${attempt}:${picture.src}`;
  const first = sizes[token(before)];
  const second = sizes[token(after)];
  const natural = first ?? undefined;
  const failed = first === null || second === null;
  const ready = Boolean(first && second);
  const zoom = useZoom({ natural, maxZoom, enlarge: true });
  const names = [before.label ?? words.before, after.label ?? words.after];
  const labels: Record<CompareMode, string> = {
    slide: words.compareSlide, side: words.compareSide, fade: words.compareFade, difference: words.compareDifference,
  };

  const slide = (value: number) => setShare(clamp(value, 0, 100));
  const follow = (element: Element, clientX: number) => {
    const box = element.getBoundingClientRect();
    if (box.width) slide((clientX - box.left) / box.width * 100);
  };
  const stageDrag = useDrag<Element>({
    start: (event) => {
      follow(event.currentTarget, event.clientX);
      return event.currentTarget;
    },
    move: (element, _dx, _dy, event) => follow(element, event.clientX),
    slop: 0,
  });
  // 抓在分界线的哪里就从哪里拖，不让它跳到指针下面
  const lineDrag = useDrag<{ stage: Element; grip: number }>({
    start: (event) => {
      const stage = event.currentTarget.parentElement;
      return stage && { stage, grip: pointIn(event.currentTarget, event).x - event.currentTarget.clientWidth / 2 };
    },
    move: ({ stage, grip }, _dx, _dy, event) => follow(stage, event.clientX - grip),
    slop: 0,
  });

  const lineKeys = (event: KeyboardEvent) => {
    const by = event.shiftKey ? 10 : 2;
    const next = event.key === "ArrowLeft" ? share - by : event.key === "ArrowRight" ? share + by
      : event.key === "Home" ? 0 : event.key === "End" ? 100 : null;
    if (next === null) return;
    event.preventDefault();
    event.stopPropagation();
    slide(next);
  };
  const keys = (event: KeyboardEvent) => {
    if (event.ctrlKey || event.metaKey || event.altKey || isTyping(event.target)) return;
    if (event.key.toLowerCase() !== "r" && zoom.press(event.key, event.shiftKey)) event.preventDefault();
  };

  const layer = (picture: ComparePicture) => (
    <div className="du-media-zoom-layer" style={natural ? zoom.layer : undefined}>
      <img key={token(picture)} src={picture.src} alt={picture.alt} draggable={false} data-ready={ready ? "" : undefined}
        onLoad={({ currentTarget: image }) => {
          const size = { width: image.naturalWidth || 800, height: image.naturalHeight || 600 };
          setSizes((old) => ({ ...old, [token(picture)]: size }));
        }}
        onError={() => setSizes((old) => ({ ...old, [token(picture)]: null }))} />
    </div>
  );
  const sliding = way === "slide";
  // 没放大时整个画面都能拖分界线；放大后拖的是图，分界线自己留着把手
  const hand = sliding && zoom.fitted
    ? { ...stageDrag, onDoubleClick: zoom.handlers.onDoubleClick }
    : zoom.handlers;
  const upper: CSSProperties = sliding ? { clipPath: `inset(0 0 0 ${share}%)` }
    : way === "fade" ? { opacity: share / 100 }
      : { mixBlendMode: "difference" };
  const percent = `${Math.round(share)}%`;

  return (
    <div ref={ref} className={cx("du-media-compare", className)} style={style} onKeyDown={keys}>
      <div className="du-media-compare-stage" data-mode={way} data-theme="dark" data-grab={zoom.fitted ? undefined : ""} data-held={zoom.held ? "" : undefined}
        style={{ aspectRatio: ratio ?? (natural ? natural.width / natural.height : 3 / 2) }}>
        {!failed && (way === "side" ? (
          <>
            <div ref={zoom.frame} className="du-media-compare-half" tabIndex={0} role="group" aria-label={names[0]} {...zoom.handlers}>
              {layer(before)}<Badge variant="media" className="du-media-badge" data-corner="start">{names[0]}</Badge>
            </div>
            <div ref={zoom.frame} className="du-media-compare-half" tabIndex={0} role="group" aria-label={names[1]} {...zoom.handlers}>
              {layer(after)}<Badge variant="media" className="du-media-badge" data-corner="end">{names[1]}</Badge>
            </div>
          </>
        ) : (
          <div ref={zoom.frame} className="du-media-compare-whole" tabIndex={0} role="group" aria-label={`${names[0]}，${names[1]}`} aria-description={words.zoomKeys} {...hand}>
            {layer(before)}
            <div className="du-media-compare-upper" style={upper}>{layer(after)}</div>
            {way !== "difference" && <>
              <Badge variant="media" className="du-media-badge" data-corner="start" style={{ opacity: sliding ? (share < 8 ? 0 : 1) : 1 - share / 100 }}>{names[0]}</Badge>
              <Badge variant="media" className="du-media-badge" data-corner="end" style={{ opacity: sliding ? (share > 92 ? 0 : 1) : share / 100 }}>{names[1]}</Badge>
            </>}
            {sliding && ready && (
              <div className="du-media-compare-line" data-zoom-ignore="" tabIndex={0} role="slider" aria-label={words.divider} aria-orientation="horizontal"
                aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(share)} aria-valuetext={`${names[0]} ${percent}`}
                style={{ left: `${share}%` }} onKeyDown={lineKeys} {...lineDrag}
                onPointerDown={(event) => {
                  // 外面的画面也在听，别让它再把线拉到指针下
                  event.stopPropagation();
                  lineDrag.onPointerDown(event);
                }}
                onDoubleClick={(event) => {
                  event.stopPropagation();
                  slide(50);
                }}>
                <span aria-hidden="true" />
              </div>
            )}
          </div>
        ))}
        {!ready && !failed && <Waiting label={words.loading} />}
        {failed && (
          <Empty icon={<Icon name="broken" size="xl" />} tone="danger" actions={<Button size="sm" onClick={() => setAttempt((old) => old + 1)}>{words.retry}</Button>} title={words.pictureFailed} />
        )}
      </div>
      <div className="du-media-compare-tools">
        {modes.length > 1 && (
          <Segments size="sm" label={words.compare} value={way} onChange={setWay}
            options={modes.map((item): SegmentOption<CompareMode> => ({ value: item, label: labels[item], icon: <Icon name={icons[item]} /> }))} />
        )}
        {way === "fade" && (
          <span className="du-media-compare-blend">
            <span aria-hidden="true">{names[0]}</span>
            <Range label={words.blend} min={0} max={100} step={1} rest={50} value={share} text={percent} onChange={slide} />
            <span aria-hidden="true">{names[1]}</span>
          </span>
        )}
        <ZoomTools zoom={zoom} rotate={false} disabled={!ready} />
      </div>
    </div>
  );
}
