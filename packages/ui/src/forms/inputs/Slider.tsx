import type { RootProps } from "../../foundation/utils.ts";
import { useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { clamp, cx, useControlled, useEvent } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import "../styles/base.css";
import "../styles/special.css";

export interface SliderMark {
  value: number;
  label?: ReactNode;
}

interface Shared extends ControlProps, RootProps {
  min?: number;
  max?: number;
  step?: number;
  marks?: readonly SliderMark[];
  /** 只能停在刻度上，刻度可以不等距 */
  snapToMarks?: boolean;
  format?: (value: number) => string;
}

export interface SliderProps extends Shared {
  value?: number;
  defaultValue?: number;
  onChange?: ValueChange<number>;
  /** 松手或松键时，适合落盘和请求 */
  onCommit?: (value: number) => void;
}

export interface RangeSliderProps extends Shared {
  value?: readonly [number, number];
  defaultValue?: readonly [number, number];
  onChange?: ValueChange<readonly [number, number]>;
  onCommit?: (value: readonly [number, number]) => void;
  /** 两端至少隔多远 */
  gap?: number;
}

export function Slider({ value, defaultValue, onChange: onValueChange, onCommit, ...rest }: SliderProps) {
  const [now, set] = useControlled<number, [ChangeMeta]>(value, defaultValue ?? rest.min ?? 0, onValueChange);
  return (
    <Track
      {...rest}
      values={[now]}
      onMove={([next], meta) => set(next!, meta)}
      onRest={([next]) => onCommit?.(next!)}
    />
  );
}

export function RangeSlider({ value, defaultValue, onChange: onValueChange, onCommit, gap = 0, ...rest }: RangeSliderProps) {
  const [now, set] = useControlled<readonly [number, number], [ChangeMeta]>(
    value, defaultValue ?? [rest.min ?? 0, rest.max ?? 100], onValueChange,
  );
  return (
    <Track
      {...rest}
      gap={gap}
      values={now}
      onMove={([low, high], meta) => set([low!, high!], meta)}
      onRest={([low, high]) => onCommit?.([low!, high!])}
    />
  );
}

interface TrackProps extends Shared {
  values: readonly number[];
  gap?: number;
  onMove: (values: number[], meta: ChangeMeta) => void;
  onRest: (values: number[]) => void;
}

function Track({ values, gap = 0, min = 0, max = 100, step = 1, marks, snapToMarks, format = String, onMove, onRest, className, style, ref, ...rest }: TrackProps) {
  const words = useWords();
  const control = useControl(rest);
  const rail = useRef<HTMLDivElement>(null);
  const [held, setHeld] = useState<number | null>(null);
  const latest = useRef(values);
  latest.current = values;
  const still = control.disabled || control.readOnly;
  const range = values.length > 1;
  const stops = snapToMarks && marks?.length ? marks.map((mark) => mark.value).sort((a, b) => a - b) : null;
  const share = (value: number) => (max === min ? 0 : ((clamp(value, min, max) - min) / (max - min)) * 100);

  const snap = (raw: number) => {
    if (stops) return stops.reduce((best, stop) => (Math.abs(stop - raw) < Math.abs(best - raw) ? stop : best));
    const digits = Math.max(...[step, min].map((part) => String(part).split(".")[1]?.length ?? 0));
    return clamp(Number((min + Math.round((raw - min) / step) * step).toFixed(digits)), min, max);
  };
  const put = (at: number, raw: number, reason: ChangeMeta["reason"]) => {
    const next = [...latest.current];
    const low = at === 0 ? min : next[0]! + gap;
    const high = range && at === 0 ? next[1]! - gap : max;
    next[at] = clamp(snap(raw), low, high);
    if (next[at] === latest.current[at]) return;
    latest.current = next;
    onMove(next, { reason });
  };
  const under = useEvent((clientX: number) => {
    const area = rail.current!.getBoundingClientRect();
    const portion = clamp((clientX - area.left) / (area.width || 1), 0, 1);
    return min + (getComputedStyle(rail.current!).direction === "rtl" ? 1 - portion : portion) * (max - min);
  });

  const key = (event: KeyboardEvent, at: number) => {
    if (still) return;
    const from = latest.current[at]!;
    const big = event.shiftKey || event.key.startsWith("Page");
    const steps: Record<string, 1 | -1> = { ArrowRight: 1, ArrowUp: 1, PageUp: 1, ArrowLeft: -1, ArrowDown: -1, PageDown: -1 };
    const way = steps[event.key];
    let to: number;
    if (way) {
      if (stops) to = stops[clamp(stops.indexOf(snap(from)) + way, 0, stops.length - 1)]!;
      else to = from + way * (big ? Math.max(step, snap(min + (max - min) / 10) - min) : step);
    } else if (event.key === "Home") to = min;
    else if (event.key === "End") to = max;
    else return;
    event.preventDefault();
    put(at, to, "step");
  };

  const from = range ? share(values[0]!) : 0;
  const to = share(values[values.length - 1]!);
  return (
    <div
      ref={ref}
      style={style}
      className={cx("du-forms-slider", still && "is-still", held !== null && "is-held", marks?.some((mark) => mark.label) && "has-labels", className)}
      data-size={control.size}
      data-tone={control.tone}
      role={range ? "group" : undefined}
      aria-label={range ? control.region["aria-label"] : undefined}
      aria-labelledby={range ? control.region["aria-labelledby"] : undefined}
      onPointerDown={(event) => {
        if (still || event.button !== 0) return;
        event.preventDefault();
        const raw = under(event.clientX);
        // 抓离得近的一头；两头叠在一起时，看往哪边拖
        const [low, high] = latest.current;
        const at = !range ? 0 : low === high ? (raw < low! ? 0 : 1) : Math.abs(raw - low!) <= Math.abs(raw - high!) ? 0 : 1;
        event.currentTarget.setPointerCapture(event.pointerId);
        setHeld(at);
        put(at, raw, "drag");
        event.currentTarget.querySelectorAll<HTMLElement>("[role=slider]")[at]?.focus({ preventScroll: true });
      }}
      onPointerMove={(event) => {
        if (held !== null) put(held, under(event.clientX), "drag");
      }}
      onLostPointerCapture={() => {
        if (held === null) return;
        setHeld(null);
        onRest([...latest.current]);
      }}
    >
      <div ref={rail} className="du-forms-rail">
        <div className="du-forms-rail-fill" style={{ insetInlineStart: `${from}%`, width: `${to - from}%` }} />
        {marks?.map((mark) => (
          <span
            key={mark.value}
            className={cx("du-forms-tick", share(mark.value) >= from && share(mark.value) <= to && "is-in")}
            style={{ insetInlineStart: `${share(mark.value)}%` }}
          >
            {mark.label ? <span className="du-forms-tick-label">{mark.label}</span> : null}
          </span>
        ))}
        {values.map((value, at) => (
          <div
            key={at}
            {...(range ? { "aria-label": at ? words.highEnd : words.lowEnd, "aria-describedby": control.region["aria-describedby"] } : control.region)}
            role="slider"
            tabIndex={control.disabled ? -1 : 0}
            aria-valuemin={range && at ? values[0]! + gap : min}
            aria-valuemax={range && !at ? values[1]! - gap : max}
            aria-valuenow={value}
            aria-valuetext={format(value)}
            aria-disabled={control.disabled || undefined}
            aria-readonly={control.readOnly || undefined}
            className={cx("du-forms-thumb", held === at && "is-held")}
            style={{ insetInlineStart: `${share(value)}%` }}
            onKeyDown={(event) => key(event, at)}
            onKeyUp={(event) => {
              if (/^(Arrow|Page|Home|End)/.test(event.key)) onRest([...latest.current]);
            }}
          >
            <output className="du-forms-bubble" aria-hidden="true">{format(value)}</output>
          </div>
        ))}
      </div>
    </div>
  );
}
