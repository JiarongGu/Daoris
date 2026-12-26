import type { RootProps } from "../foundation/utils.ts";
import { useState, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import type { MediaDeck } from "./core/deck.ts";
import { useTimeline } from "./core/deck.ts";
import { clamp } from "./core/geometry.ts";
import { cx, pointIn, useDrag, useSize } from "./core/hooks.ts";
import { formatTime } from "./core/time.ts";
import type { Chapter, Marker, Span } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import "./styles/base.css";
import "./styles/seek.css";
import "./styles/wave.css";

export interface SeekBarProps extends Pick<RootProps, "className" | "style"> {
  /** 接上播放机后，时间、总长、缓冲和跳转都由它负责。 */
  deck?: MediaDeck;
  time?: number;
  duration?: number;
  buffered?: readonly Span[];
  onSeek?: (time: number) => void;
  /** 按章节断开，悬停时显示章节名。 */
  chapters?: readonly Chapter[];
  /** 小刻度；指针靠近时吸过去。 */
  markers?: readonly Marker[];
  /** 悬停时浮出的画面。 */
  preview?: (time: number) => ReactNode;
  disabled?: boolean;
  label?: string;
}

/** 进度条：缓冲、章节、标记和悬停预览。 */
export function SeekBar({ deck, time: givenTime, duration: givenDuration, buffered: givenBuffered, onSeek, chapters = [], markers = [], preview, disabled = false, label, className, style }: SeekBarProps) {
  const words = useMediaWords();
  const { time, duration, buffered, seek } = useTimeline({ deck, time: givenTime, duration: givenDuration, buffered: givenBuffered, onSeek });
  const bar = useSize<HTMLDivElement>();
  const [hover, setHover] = useState<number | null>(null);
  const [scrubbing, setScrubbing] = useState(false);
  const usable = !disabled && duration > 0;
  const share = (at: number) => (duration > 0 ? clamp(at / duration, 0, 1) * 100 : 0);

  const timeUnder = (event: { clientX: number; clientY: number }) => {
    const element = bar.node.current;
    if (!element || !element.clientWidth) return 0;
    const x = clamp(pointIn(element, event).x, 0, element.clientWidth);
    const at = x / element.clientWidth * duration;
    // 六个像素以内的标记吸过去，不必对得那么准
    const near = markers.find((marker) => Math.abs(marker.time - at) / duration * element.clientWidth < 6);
    return near ? near.time : at;
  };

  const drag = useDrag<true>({
    start: (event) => {
      if (!usable) return null;
      setScrubbing(true);
      seek(timeUnder(event));
      return true;
    },
    move: (_from, _dx, _dy, event) => {
      const at = timeUnder(event);
      setHover(at);
      seek(at);
    },
    end: (_from, _result, event) => {
      setScrubbing(false);
      if (event.pointerType === "touch") setHover(null);
    },
    slop: 0,
  });

  const keys = (event: KeyboardEvent) => {
    if (!usable || event.ctrlKey || event.metaKey || event.altKey) return;
    const by = event.shiftKey ? 1 : 5;
    const steps: Record<string, number | undefined> = {
      ArrowLeft: time - by, ArrowRight: time + by, PageDown: time - duration / 10, PageUp: time + duration / 10, Home: 0, End: duration,
    };
    const next = steps[event.key];
    if (next === undefined) return;
    event.preventDefault();
    event.stopPropagation();
    seek(next);
  };

  // 没有章节就是完整的一段；第一章不从零开始时，前面补一段
  const cuts = [...new Set([0, ...chapters.map((chapter) => chapter.start)])].filter((at) => at < duration || at === 0).sort((a, b) => a - b);
  const parts = cuts.map((start, index) => ({ start, end: cuts[index + 1] ?? duration }));
  const within = (part: Span, at: number) => (part.end > part.start ? clamp((at - part.start) / (part.end - part.start), 0, 1) * 100 : 0);

  const chapter = hover === null ? undefined : chapters.findLast((item) => item.start <= hover);
  const marker = hover === null ? undefined : markers.find((item) => item.time === hover);
  const half = preview ? 88 : 60;
  const left = hover === null ? 0 : clamp(share(hover) / 100 * bar.size.width, Math.min(half, bar.size.width / 2), Math.max(bar.size.width - half, bar.size.width / 2));

  return (
    <div style={style} ref={bar.ref} className={cx("du-media-seek", className)} tabIndex={usable ? 0 : -1} role="slider" aria-label={label ?? words.progress}
      aria-disabled={!usable || undefined} aria-valuemin={0} aria-valuemax={Math.round(duration)} aria-valuenow={Math.round(time)}
      aria-valuetext={words.spokenProgress(time, duration)} data-disabled={usable ? undefined : ""} data-scrubbing={scrubbing ? "" : undefined}
      onKeyDown={keys} {...drag}
      onPointerMove={(event) => {
        drag.onPointerMove(event);
        if (event.pointerType !== "touch" && usable) setHover(timeUnder(event));
      }}
      onPointerLeave={() => setHover(null)}>
      <div className="du-media-seek-rail">
        {parts.map((part) => (
          <span key={part.start} style={{ flexGrow: Math.max(0.001, part.end - part.start) }} data-current={hover !== null && hover >= part.start && hover < part.end ? "" : undefined}>
            {buffered.map((span) => {
              const [from, to] = [within(part, span.start), within(part, span.end)];
              return to > from && <i key={span.start} data-kind="buffered" style={{ left: `${from}%`, width: `${to - from}%` }} />;
            })}
            <i data-kind="played" style={{ width: `${within(part, time)}%` }} />
          </span>
        ))}
      </div>
      {duration > 0 && markers.map((item) => (
        <i key={item.id} className="du-media-seek-tick" data-tone={item.tone ?? "accent"} data-near={item === marker ? "" : undefined} style={{ left: `${share(item.time)}%` }} />
      ))}
      {usable && <i className="du-media-seek-knob" style={{ left: `${share(time)}%` }} />}
      {hover !== null && (
        <div className="du-media-seek-tip" aria-hidden="true" style={{ "--du-media-tip": `${left}px` } as CSSProperties}>
          {preview?.(hover)}
          {(marker || chapter) && <span>{marker?.label ?? chapter?.title}</span>}
          <time>{formatTime(hover)}</time>
        </div>
      )}
    </div>
  );
}
