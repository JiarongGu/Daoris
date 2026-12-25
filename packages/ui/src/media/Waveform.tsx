import { useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent } from "react";
import type { MediaDeck } from "./core/deck.ts";
import { useTimeline } from "./core/deck.ts";
import { clamp } from "./core/geometry.ts";
import { cx, pointIn, useControlled, useDrag, useLatest, useSize } from "./core/hooks.ts";
import { resample, type Peaks } from "./core/peaks.ts";
import { formatTime } from "./core/time.ts";
import type { Marker, Span } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import "./styles/base.css";
import "./styles/wave.css";

export interface WaveformProps {
  /** 0 到 1 的峰值，用 peaksFrom、decodePeaks 或 usePeaks 得到。 */
  peaks: Peaks;
  /** 接上播放机后，时间、总长和跳转都由它负责。 */
  deck?: MediaDeck;
  time?: number;
  duration?: number;
  playing?: boolean;
  onSeek?: (time: number) => void;
  /** 高，像素。默认 72。 */
  height?: number;
  /** 一根柱子和间隙的宽，像素。 */
  bar?: number;
  gap?: number;
  markers?: readonly Marker[];
  onMarkerPick?: (marker: Marker) => void;
  /** 给了就可以拖动标记，也可以用 Alt 加方向键微调。 */
  onMarkerMove?: (marker: Marker, time: number) => void;
  /** 选中的一段。给了 onSelectionChange 就可以在波形上拖选。 */
  selection?: Span | null;
  onSelectionChange?: (selection: Span | null) => void;
  /** 横向放大几倍，1 是正好铺满。按住 Ctrl 滚动也能改。 */
  zoom?: number;
  defaultZoom?: number;
  maxZoom?: number;
  onZoomChange?: (zoom: number) => void;
  label?: string;
  disabled?: boolean;
  className?: string;
  style?: CSSProperties;
}

/** 声音的样子：点哪里播哪里，可以拖选一段、放大、拖动标记。 */
export function Waveform({
  peaks, deck, time: givenTime, duration: givenDuration, playing: givenPlaying, onSeek, height = 72, bar = 2, gap = 2,
  markers = [], onMarkerPick, onMarkerMove, selection = null, onSelectionChange, zoom, defaultZoom = 1, maxZoom = 24, onZoomChange,
  label, disabled = false, className, style,
}: WaveformProps) {
  const words = useMediaWords();
  const { time, duration, playing, seek } = useTimeline({ deck, time: givenTime, duration: givenDuration, playing: givenPlaying, onSeek });
  const frame = useSize<HTMLDivElement>();
  const [scale, setScale] = useControlled(zoom, defaultZoom, onZoomChange);
  const [hover, setHover] = useState<number | null>(null);
  const [scrubbing, setScrubbing] = useState(false);
  // 缩放前后，指针下的那一刻留在原处
  const anchor = useRef<{ time: number; x: number } | null>(null);

  const inner = Math.max(0, frame.size.width * scale);
  const usable = !disabled && duration > 0;
  const toX = (at: number) => (duration > 0 ? clamp(at / duration, 0, 1) * inner : 0);
  const toTime = (x: number) => (inner > 0 ? clamp(x / inner, 0, 1) * duration : 0);

  const path = useMemo(() => {
    // 柱子再多也看不清，到上限后把间距拉开，仍然铺满
    const count = Math.min(12000, Math.floor((inner + gap) / (bar + gap)));
    const pitch = (inner + gap) / Math.max(1, count);
    const reach = height / 2 - bar / 2 - 1;
    return resample(peaks, count).map((level, index) => {
      const half = Math.max(0.01, level * reach);
      return `M${(index * pitch + bar / 2).toFixed(1)} ${(height / 2 - half).toFixed(2)}v${(half * 2).toFixed(2)}`;
    }).join("");
  }, [peaks, inner, height, bar, gap]);

  useLayoutEffect(() => {
    const element = frame.node.current;
    const held = anchor.current;
    anchor.current = null;
    if (element && held && duration > 0) element.scrollLeft = held.time / duration * inner - held.x;
  }, [inner, duration, frame.node]);

  const zoomBy = (factor: number, x: number) => {
    const next = clamp(scale * factor, 1, maxZoom);
    if (next === scale) return;
    anchor.current = { time: toTime((frame.node.current?.scrollLeft ?? 0) + x), x };
    setScale(next);
  };
  const onWheel = useLatest((event: WheelEvent) => {
    const element = frame.node.current;
    if (!element || !(event.ctrlKey || event.metaKey) || !usable) return;
    event.preventDefault();
    zoomBy(Math.exp(-clamp(event.deltaY, -60, 60) * 0.006), pointIn(element, event).x);
  });
  useEffect(() => {
    const element = frame.node.current;
    if (!element) return;
    const roll = (event: WheelEvent) => onWheel.current(event);
    element.addEventListener("wheel", roll, { passive: false });
    return () => element.removeEventListener("wheel", roll);
  }, [frame.node, onWheel]);

  // 播到视野边上就翻一页；手正拖着时不抢
  const head = toX(time);
  useEffect(() => {
    const element = frame.node.current;
    if (!element || !playing || scrubbing || scale <= 1) return;
    const { scrollLeft, clientWidth } = element;
    if (head < scrollLeft || head > scrollLeft + clientWidth - 24) element.scrollLeft = head - clientWidth * 0.12;
  }, [head, playing, scrubbing, scale, frame.node]);

  const timeUnder = (event: { clientX: number; clientY: number }) => {
    const element = frame.node.current;
    return element ? toTime(pointIn(element, event).x + element.scrollLeft) : 0;
  };

  const surface = useDrag<number>({
    start: (event) => {
      if (!usable) return null;
      const at = timeUnder(event);
      if (!onSelectionChange) {
        setScrubbing(true);
        seek(at);
      }
      return at;
    },
    move: (from, _dx, _dy, event) => {
      const at = timeUnder(event);
      if (onSelectionChange) onSelectionChange({ start: Math.min(from, at), end: Math.max(from, at) });
      else seek(at);
    },
    end: (from, { moved, cancelled }) => {
      setScrubbing(false);
      if (onSelectionChange && !moved && !cancelled) seek(from);
    },
    slop: onSelectionChange ? 4 : 0,
  });
  const playhead = useDrag<true>({
    start: () => {
      if (!usable) return null;
      setScrubbing(true);
      return true;
    },
    move: (_from, _dx, _dy, event) => seek(timeUnder(event)),
    end: () => setScrubbing(false),
    slop: 0,
  });

  const keys = (event: KeyboardEvent) => {
    if (!usable || event.ctrlKey || event.metaKey || event.altKey) return;
    const by = event.shiftKey ? 1 : 5;
    const { key } = event;
    if (key === "ArrowLeft") seek(time - by);
    else if (key === "ArrowRight") seek(time + by);
    else if (key === "PageDown") seek(time - duration / 10);
    else if (key === "PageUp") seek(time + duration / 10);
    else if (key === "Home") seek(0);
    else if (key === "End") seek(duration);
    else if (key === "+" || key === "=" || key === "-") zoomBy(key === "-" ? 1 / 1.5 : 1.5, head - (frame.node.current?.scrollLeft ?? 0));
    else if (onSelectionChange && key === "[") onSelectionChange({ start: time, end: selection && selection.end > time ? selection.end : duration });
    else if (onSelectionChange && key === "]" && time > 0) onSelectionChange({ start: selection && selection.start < time ? selection.start : 0, end: time });
    else if (onSelectionChange && key === "Escape" && selection) onSelectionChange(null);
    else return;
    event.preventDefault();
    event.stopPropagation();
  };

  const strip = (tone: string) => (
    <svg width={inner} height={height} aria-hidden="true" data-tone={tone}><path d={path} strokeWidth={bar} strokeLinecap="round" /></svg>
  );

  return (
    <div className={cx("du-media-wave", className)} style={style} data-disabled={usable ? undefined : ""} data-marked={markers.length ? "" : undefined}>
      <div ref={frame.ref} className="du-media-wave-frame">
        <div className="du-media-wave-track" style={{ width: scale > 1 ? inner : "100%" }}>
          <div className="du-media-wave-surface" tabIndex={usable ? 0 : -1} role="slider" aria-label={label ?? words.waveform} aria-disabled={!usable || undefined}
            aria-valuemin={0} aria-valuemax={Math.round(duration)} aria-valuenow={Math.round(time)} aria-valuetext={words.spokenProgress(time, duration)}
            style={{ height }} onKeyDown={keys} {...surface}
            onPointerMove={(event) => {
              surface.onPointerMove(event);
              if (event.pointerType !== "touch" && usable) setHover(timeUnder(event));
            }}
            onPointerLeave={() => setHover(null)}>
            {strip("rest")}
            <div className="du-media-wave-played" style={{ width: head }}>{strip("played")}</div>
          </div>
          {selection && duration > 0 && (
            <div className="du-media-wave-selection" style={{ left: toX(selection.start), width: toX(selection.end) - toX(selection.start), height }}>
              {(["start", "end"] as const).map((side) => (
                <SelectionEdge key={side} side={side} selection={selection} duration={duration} timeUnder={timeUnder}
                  onChange={onSelectionChange} />
              ))}
            </div>
          )}
          {hover !== null && !scrubbing && (
            <div className="du-media-wave-hover" style={{ left: toX(hover), height }} aria-hidden="true">
              <span data-flip={toX(hover) - (frame.node.current?.scrollLeft ?? 0) > frame.size.width - 52 ? "" : undefined}>{formatTime(hover, { digits: 1 })}</span>
            </div>
          )}
          {usable && <div className="du-media-wave-head" style={{ left: head, height }} aria-hidden="true" {...playhead}><i /></div>}
          {duration > 0 && markers.map((marker) => (
            <MarkerPin key={marker.id} marker={marker} x={toX(marker.time)} width={marker.end === undefined ? 0 : toX(marker.end) - toX(marker.time)}
              flip={toX(marker.time) > inner - 150} duration={duration} timeUnder={timeUnder} onMove={onMarkerMove}
              onPick={() => (onMarkerPick ? onMarkerPick(marker) : seek(marker.time))} />
          ))}
        </div>
      </div>
    </div>
  );
}

type TimeUnder = (event: { clientX: number; clientY: number }) => number;

function SelectionEdge({ side, selection, duration, timeUnder, onChange }: {
  side: "start" | "end"; selection: Span; duration: number; timeUnder: TimeUnder; onChange?: (selection: Span) => void;
}) {
  const words = useMediaWords();
  const least = Math.min(0.1, duration);
  const set = (at: number) => onChange?.(side === "start"
    ? { start: clamp(at, 0, selection.end - least), end: selection.end }
    : { start: selection.start, end: clamp(at, selection.start + least, duration) });
  const drag = useDrag<true>({ start: () => (onChange ? true : null), move: (_from, _dx, _dy, event) => set(timeUnder(event)), slop: 0 });
  if (!onChange) return null;
  return (
    <div className="du-media-wave-edge" data-side={side} tabIndex={0} role="slider" aria-label={side === "start" ? words.sectionStart : words.sectionEnd}
      aria-valuemin={0} aria-valuemax={duration} aria-valuenow={Number(selection[side].toFixed(1))} aria-valuetext={formatTime(selection[side], { digits: 1 })}
      {...drag}
      onKeyDown={(event) => {
        const by = event.shiftKey ? 1 : 0.1;
        const step = event.key === "ArrowLeft" ? -by : event.key === "ArrowRight" ? by : 0;
        if (!step) return;
        event.preventDefault();
        event.stopPropagation();
        set(selection[side] + step);
      }} />
  );
}

function MarkerPin({ marker, x, width, flip, duration, timeUnder, onPick, onMove }: {
  marker: Marker; x: number; width: number; flip: boolean; duration: number; timeUnder: TimeUnder; onPick: () => void; onMove?: (marker: Marker, time: number) => void;
}) {
  const dragged = useRef(false);
  const drag = useDrag<true>({
    start: () => {
      dragged.current = false;
      return onMove ? true : null;
    },
    move: (_from, _dx, _dy, event) => {
      dragged.current = true;
      onMove?.(marker, timeUnder(event));
    },
    slop: 4,
  });
  return (
    <>
      {width > 0 && <span className="du-media-pin-span" data-tone={marker.tone ?? "accent"} style={{ left: x, width }} aria-hidden="true" />}
      <button type="button" className="du-media-pin" data-tone={marker.tone ?? "accent"} data-movable={onMove ? "" : undefined} data-flip={flip ? "" : undefined} style={{ left: x }}
        aria-label={`${formatTime(marker.time)} ${marker.label}`} {...drag}
        onClick={() => {
          // 拖完松手也会来一次 click，那不是点它
          if (!dragged.current) onPick();
          dragged.current = false;
        }}
        onKeyDown={(event) => {
          if (!onMove || !event.altKey) return;
          const by = event.shiftKey ? 1 : 0.1;
          const step = event.key === "ArrowLeft" ? -by : event.key === "ArrowRight" ? by : 0;
          if (!step) return;
          event.preventDefault();
          event.stopPropagation();
          onMove(marker, clamp(marker.time + step, 0, duration));
        }}>
        <i /><span>{marker.label}</span>
      </button>
    </>
  );
}
