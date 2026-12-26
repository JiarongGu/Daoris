/* 时刻、时段和时长的输入。 */
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useCalendarWords, type CalendarWords } from "./words.ts";
import { Chip } from "../foundation/chip.tsx";
import { useEffect, useLayoutEffect, useRef, useState, type FocusEvent, type KeyboardEvent, type ReactNode } from "react";
import { TextButton } from "../foundation/button.tsx";
import {
  DAY_MINUTES, formatDuration, formatTime, isTime, minutesOf, timeFrom, type Clock, type TimeRange, type TimeText,
} from "./core/dates.ts";
import { readDuration, readMoment, readTimeRange } from "./core/moments.ts";
import { toWall } from "./core/zones.ts";
import { isComposing, useControlled, useDraft } from "./parts/hooks.ts";
import { Popover } from "./parts/Popover.tsx";
import { DigitSegments, type Segment } from "./parts/Segments.tsx";
import { useCalendarSettings } from "./parts/settings.tsx";
import { Shell, useShellIds, type FieldProps } from "./parts/Shell.tsx";
import "./styles/base.css";

/* ---------- 草稿：时、分各自可以空着 ---------- */

export type TimeDraft = { hour: number | null; minute: number | null };

export function timeDraft(time: TimeText | null | undefined): TimeDraft {
  if (!time || !isTime(time)) return { hour: null, minute: null };
  const minutes = minutesOf(time) % DAY_MINUTES;
  return { hour: Math.floor(minutes / 60), minute: minutes % 60 };
}

export function draftTime({ hour, minute }: TimeDraft): TimeText | null {
  return hour === null || minute === null || hour > 23 || minute > 59 ? null : timeFrom(hour * 60 + minute);
}

export const isBlank = (draft: object): boolean => Object.values(draft).every((value) => value === null);

/** 一组时、分的格子。12 小时制多一格上午下午。prefix 用来区分区间的两头。 */
export function timeSegments(w: CalendarWords, draft: TimeDraft, clock: Clock, step: number, prefix = ""): Segment[] {
  const { hour, minute } = draft;
  const minutePart: Segment = {
    kind: "number", key: `${prefix}minute`, label: w.minute, value: minute, min: 0, max: 59, digits: 2, placeholder: w.minute, step, page: 15,
    initial: 0, spoken: w.minuteSpoken(minute ?? 0),
  };
  if (clock === 24) {
    return [
      { kind: "number", key: `${prefix}hour`, label: w.hour, value: hour, min: 0, max: 23, digits: 2, placeholder: w.hour, page: 6, initial: 9, spoken: w.hourSpoken(hour ?? 0) },
      { kind: "text", text: ":" }, minutePart,
    ];
  }
  return [
    {
      kind: "choice", key: `${prefix}half`, label: w.amOrPm, value: hour === null ? null : hour < 12 ? 0 : 1, options: [w.morning, w.afternoon],
      keys: { a: 0, p: 1, s: 0, x: 1 },
    },
    { kind: "text", text: " " },
    {
      kind: "number", key: `${prefix}hour12`, label: w.hour, value: hour === null ? null : hour % 12 || 12, min: 1, max: 12, digits: 2, plain: true,
      placeholder: w.hour, initial: 9, spoken: w.hourSpoken(hour === null ? 0 : hour % 12 || 12),
    },
    { kind: "text", text: ":" }, minutePart,
  ];
}

export function changeTime(draft: TimeDraft, key: string, value: number | null): TimeDraft {
  const { hour } = draft;
  if (key === "minute") return { ...draft, minute: value };
  if (key === "hour") return { ...draft, hour: value };
  if (key === "half") return value === null || hour === null ? { ...draft, hour: value === null ? null : value * 12 } : { ...draft, hour: (hour % 12) + value * 12 };
  // 十二小时制里 12 点就是 0 点；敲到一半的 0 当作还没敲。
  if (value === null || value === 0) return { ...draft, hour: null };
  return { ...draft, hour: (value % 12) + (hour !== null && hour >= 12 ? 12 : 0) };
}

/* ---------- 可以滚动点选的列 ---------- */

export type TimeColumnsProps = {
  value: TimeText | null;
  onChange: (time: TimeText) => void;
  step?: number;
  min?: TimeText;
  max?: TimeText;
  clock?: Clock;
  label?: string;
  /** 打开浮层时焦点先落在这里 */
  autoFocus?: boolean;
} & RootProps;

type Option = { value: number; text: string; off?: boolean };

/** 时、分两列。左右键换列，上下键换值，选中的一格总在中间。 */
export function TimeColumns({ value, onChange, step = 5, min = "00:00", max = "23:59", clock: given, label: ownLabel, autoFocus, className, style, ref }: TimeColumnsProps) {
  const w = useCalendarWords();
  const label = ownLabel ?? w.timeOfDay;
  const settings = useCalendarSettings();
  const clock = given ?? settings.clock;
  const minutes = value ? minutesOf(value) % DAY_MINUTES : null;
  const hour = minutes === null ? null : Math.floor(minutes / 60);
  const minute = minutes === null ? null : minutes % 60;
  const low = minutesOf(min);
  const high = minutesOf(max);
  const emit = (nextHour: number, nextMinute: number) => {
    // 换了小时之后若越过边界，分钟停在边界上，不让这一格点不动。
    const next = Math.max(low, Math.min(high, nextHour * 60 + nextMinute));
    onChange(timeFrom(next));
  };
  const hourOptions = (from: number, to: number): Option[] => Array.from({ length: to - from }, (_, index) => {
    const at = from + index;
    return { value: at, text: clock === 24 ? String(at).padStart(2, "0") : String(at % 12 || 12), off: at * 60 + 59 < low || at * 60 > high };
  });
  const half = hour !== null && hour >= 12 ? 1 : 0;
  const minuteOptions: Option[] = Array.from({ length: Math.ceil(60 / step) }, (_, index) => ({
    value: index * step, text: String(index * step).padStart(2, "0"),
    off: hour !== null && (hour * 60 + index * step < low || hour * 60 + index * step > high),
  }));
  // 现在的分钟不在步长上（例如 09:07）时也列出来，不然看着像没选。
  if (minute !== null && minute % step) {
    minuteOptions.push({ value: minute, text: String(minute).padStart(2, "0") });
    minuteOptions.sort((a, b) => a.value - b.value);
  }
  return (
    <div style={style} ref={ref} className={cx("du-calendar-columns", className)} role="group" aria-label={label}
      onKeyDown={(event) => {
        if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
        const lists = [...event.currentTarget.querySelectorAll<HTMLElement>("[role=listbox]")];
        const at = lists.findIndex((node) => node.contains(event.target as Node));
        const next = lists[at + (event.key === "ArrowLeft" ? -1 : 1)];
        if (next) { event.preventDefault(); next.querySelector<HTMLElement>("[tabindex='0']")?.focus(); }
      }}>
      {clock === 12 && (
        <Column label={w.amOrPm} value={hour === null ? null : half} options={[{ value: 0, text: w.morning, off: low >= 720 }, { value: 1, text: w.afternoon, off: high < 720 }]}
          onChange={(next) => emit(((hour ?? 9) % 12) + next * 12, minute ?? 0)} />
      )}
      <Column label={w.hour} value={hour} options={clock === 24 ? hourOptions(0, 24) : hourOptions(half * 12, half * 12 + 12)} autoFocus={autoFocus}
        onChange={(next) => emit(next, minute ?? 0)} />
      <Column label={w.minute} value={minute} options={minuteOptions} onChange={(next) => emit(hour ?? 9, next)} />
    </div>
  );
}

function Column({ label, value, options, onChange, autoFocus }: {
  label: string; value: number | null; options: Option[]; onChange: (value: number) => void; autoFocus?: boolean;
}) {
  const root = useRef<HTMLDivElement>(null);
  const focusNext = useRef(false);
  const target = value !== null && options.some((option) => option.value === value) ? value : options.find((option) => !option.off)?.value;
  useLayoutEffect(() => {
    const list = root.current!;
    const node = list.querySelector<HTMLElement>("[aria-selected=true]") ?? list.querySelector<HTMLElement>("[tabindex='0']");
    if (!node) return;
    const settle = () => { list.scrollTop = node.offsetTop - (list.clientHeight - node.offsetHeight) / 2; };
    settle();
    // 浮层刚插入时还没有高度，等它显示出来再对一次。
    const frame = list.clientHeight ? 0 : requestAnimationFrame(settle);
    if (focusNext.current) { focusNext.current = false; node.focus({ preventScroll: true }); }
    return () => cancelAnimationFrame(frame);
  }, [value, options.length]);
  const onKeyDown = (event: KeyboardEvent) => {
    const usable = options.filter((option) => !option.off);
    const at = usable.findIndex((option) => option.value === target);
    const next = event.key === "ArrowDown" ? usable[at + 1] : event.key === "ArrowUp" ? usable[at - 1]
      : event.key === "Home" ? usable[0] : event.key === "End" ? usable[usable.length - 1] : undefined;
    if (!["ArrowDown", "ArrowUp", "Home", "End"].includes(event.key)) return;
    event.preventDefault();
    if (next) { focusNext.current = true; onChange(next.value); }
  };
  return (
    <div ref={root} role="listbox" aria-label={label} className="du-calendar-column" onKeyDown={onKeyDown}>
      {options.map((option) => (
        <button key={option.value} type="button" role="option" aria-selected={option.value === value} aria-disabled={option.off || undefined}
          tabIndex={option.value === target ? 0 : -1} data-autofocus={autoFocus && option.value === target ? "" : undefined}
          onClick={() => { if (!option.off) onChange(option.value); }}>
          {option.text}
        </button>
      ))}
    </div>
  );
}

/* ---------- 时刻 ---------- */

export type TimeFieldProps = FieldProps & {
  value?: TimeText | null;
  defaultValue?: TimeText | null;
  onChange?: (time: TimeText | null) => void;
  min?: TimeText;
  max?: TimeText;
  /** 上下键和列里每格多少分钟，默认 5。直接敲数字不受它限制 */
  step?: number;
  clock?: Clock;
} & Pick<RootProps, "style" | "ref">;

export function timeProblem(w: CalendarWords, draft: TimeDraft, left: boolean, min?: TimeText, max?: TimeText, clock: Clock = 24): string | null {
  const time = draftTime(draft);
  if (!time) return left && !isBlank(draft) ? w.timeOfDayUnfinished : null;
  if (min && time < min) return w.notBefore(formatTime(w, min, clock));
  if (max && time > max) return w.notAfter(formatTime(w, max, clock));
  return null;
}

/** 焦点整个离开之后才说“没写完”，正在写的时候不打扰。 */
export function useLeft(): { left: boolean; watch: { onFocusCapture: () => void; onBlurCapture: (event: FocusEvent<HTMLElement>) => void } } {
  const [left, setLeft] = useState(false);
  return {
    left,
    watch: {
      onFocusCapture: () => setLeft(false),
      onBlurCapture: (event) => { if (!event.currentTarget.contains(event.relatedTarget)) setLeft(true); },
    },
  };
}

export function TimeField(props: TimeFieldProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const { min, max, step = 5, clock = settings.clock, disabled, readOnly, label = w.timeOfDay } = props;
  const ids = useShellIds();
  const box = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const { left, watch } = useLeft();
  const [value, setValue] = useControlled<TimeText | null>(props.value, props.defaultValue ?? null, props.onChange);
  const allowed = (time: TimeText | null) => (time && (!min || time >= min) && (!max || time <= max) ? time : null);
  const [draft, change] = useDraft<TimeDraft, TimeText | null>(value, timeDraft, (next) => allowed(draftTime(next)), setValue);
  const problem = timeProblem(w, draft, left, min, max, clock);
  return (
    <div style={props.style} ref={props.ref} {...watch}>
      <Shell {...props} label={label} hideLabel={props.hideLabel ?? !props.label} ids={ids} boxRef={box} icon="clock" found={problem} filled={!isBlank(draft)}
        onClear={() => change({ hour: null, minute: null })} formValue={value}
        trigger={{ label: w.openList(label), open, onToggle: () => setOpen(!open) }}
        popover={(
          <Popover open={open} anchor={box} onClose={() => setOpen(false)} label={label}>
            <TimeColumns value={draftTime(draft)} onChange={(time) => change(timeDraft(time))} step={step} min={min} max={max} clock={clock} autoFocus />
          </Popover>
        )}>
        <DigitSegments segments={timeSegments(w, draft, clock, step)} label={label} disabled={disabled} readOnly={readOnly} required={props.required}
          invalid={!!(props.error ?? problem)} describedBy={ids.note} copyText={value ? formatTime(w, value, clock) : undefined} onOpen={() => setOpen(true)}
          onInput={(key, next) => change(changeTime(draft, key, next))}
          onPaste={(text) => {
            const time = readMoment(text, { now: toWall(settings.now(), settings.timeZone) })?.time;
            if (time) change(timeDraft(time));
            return !!time;
          }} />
      </Shell>
    </div>
  );
}

/* ---------- 时段 ---------- */

export type TimeRangeFieldProps = FieldProps & {
  value?: TimeRange | null;
  defaultValue?: TimeRange | null;
  onChange?: (range: TimeRange | null) => void;
  step?: number;
  clock?: Clock;
  /** 结束可以早于开始，算到第二天。夜班用 */
  overnight?: boolean;
  min?: TimeText;
  max?: TimeText;
  /** 显示时长，默认显示 */
  showLength?: boolean;
} & Pick<RootProps, "style" | "ref">;

type TimeRangeDraft = { start: TimeDraft; end: TimeDraft };

export function rangeLength(range: TimeRange): number {
  const length = minutesOf(range.end) - minutesOf(range.start);
  return length > 0 ? length : length + DAY_MINUTES;
}

export function TimeRangeField(props: TimeRangeFieldProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const { step = 15, clock = settings.clock, overnight, min, max, showLength = true, disabled, readOnly, label = w.timeRange } = props;
  const ids = useShellIds();
  const box = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const { left, watch } = useLeft();
  const [value, setValue] = useControlled<TimeRange | null>(props.value, props.defaultValue ?? null, props.onChange);
  const write = (next: TimeRangeDraft): TimeRange | null => {
    const start = draftTime(next.start);
    // 结束写 00:00 就是当天的末尾。
    const end = draftTime(next.end) === "00:00" ? "24:00" : draftTime(next.end);
    if (!start || !end || start === end || (end < start && !overnight)) return null;
    if ((min && start < min) || (max && end > max)) return null;
    return { start, end };
  };
  const [draft, change] = useDraft<TimeRangeDraft, TimeRange | null>(value, (next) => ({ start: timeDraft(next?.start), end: timeDraft(next?.end) }), write, setValue);
  const start = draftTime(draft.start);
  const end = draftTime(draft.end) === "00:00" ? "24:00" : draftTime(draft.end);
  const swapped = !!start && !!end && end < start && !overnight;
  const problem: ReactNode = timeProblem(w, draft.start, left, min, max, clock) ?? timeProblem(w, draft.end, left)
    ?? (start && start === end ? w.sameEnds : swapped ? (
      <>{w.endBeforeStart}{!disabled && !readOnly && <TextButton onClick={() => change({ start: draft.end, end: draft.start })}>{w.swap}</TextButton>}</>
    ) : max && end && end > max ? w.notAfter(formatTime(w, max, clock)) : null);
  return (
    <div style={props.style} ref={props.ref} {...watch}>
      <Shell {...props} label={label} hideLabel={props.hideLabel ?? !props.label} ids={ids} boxRef={box} icon="clock" found={problem}
        filled={!isBlank(draft.start) || !isBlank(draft.end)} onClear={() => change({ start: timeDraft(null), end: timeDraft(null) })}
        formValue={value ? `${value.start}/${value.end}` : null}
        trigger={{ label: w.openList(label), open, onToggle: () => setOpen(!open) }}
        popover={(
          <Popover open={open} anchor={box} onClose={() => setOpen(false)} label={label}>
            <div className="du-calendar-columns-pair">
              <div><span className="du-calendar-caption">{w.start}</span>
                <TimeColumns label={w.start} value={start} step={step} clock={clock} min={min} autoFocus
                  onChange={(time) => {
                    // 改开始时让时长不变，和人挪动一场会的想法一致。
                    const next = value ? timeFrom(Math.min(DAY_MINUTES - 1, minutesOf(time) + rangeLength(value))) : null;
                    change({ start: timeDraft(time), end: next && next > time ? timeDraft(next) : draft.end });
                  }} /></div>
              <div><span className="du-calendar-caption">{w.end}</span>
                <TimeColumns label={w.end} value={end === "24:00" ? "00:00" : end} step={step} clock={clock} onChange={(time) => change({ ...draft, end: timeDraft(time) })} /></div>
            </div>
          </Popover>
        )}>
        <DigitSegments segments={timeSegments(w, draft.start, clock, step, "start-")} label={w.start} disabled={disabled} readOnly={readOnly} required={props.required}
          invalid={!!(props.error ?? problem)} describedBy={ids.note} onOpen={() => setOpen(true)} copyText={value ? `${value.start} – ${value.end}` : undefined}
          onInput={(key, next) => change({ ...draft, start: changeTime(draft.start, key.slice(6), next) })}
          onPaste={(text) => {
            const range = readTimeRange(text, { now: toWall(settings.now(), settings.timeZone) });
            const one = range ? null : readMoment(text, { now: toWall(settings.now(), settings.timeZone) })?.time;
            if (range) change({ start: timeDraft(range.start), end: timeDraft(range.end) });
            else if (one) change({ ...draft, start: timeDraft(one) });
            return !!(range ?? one);
          }} />
        <span className="du-calendar-dash" aria-hidden="true">–</span>
        <DigitSegments segments={timeSegments(w, draft.end, clock, step, "end-")} label={w.end} disabled={disabled} readOnly={readOnly}
          invalid={!!(props.error ?? problem)} describedBy={ids.note} onOpen={() => setOpen(true)}
          onInput={(key, next) => change({ ...draft, end: changeTime(draft.end, key.slice(4), next) })} />
        {showLength && value && (
          <span className="du-calendar-box-tag">{value.end < value.start && w.nextDayIs}{formatDuration(w, rangeLength(value))}</span>
        )}
      </Shell>
    </div>
  );
}

/* ---------- 时长 ---------- */

export type DurationFieldProps = FieldProps & {
  /** 分钟数 */
  value?: number | null;
  defaultValue?: number | null;
  onChange?: (minutes: number | null) => void;
  min?: number;
  max?: number;
  /** 输入框旁边的快捷选项 */
  presets?: readonly number[];
  placeholder?: string;
};

/** 直接写“90 分钟”“1.5 小时”“1:30”，离开时整理成统一的写法。上下键每次 5 分钟，加 Shift 每次 1 小时。 */
export function DurationField(props: DurationFieldProps) {
  const w = useCalendarWords();
  const { min = 0, max = Infinity, presets = [15, 30, 45, 60, 90], placeholder = w.durationHint, disabled, readOnly, label = w.duration } = props;
  const ids = useShellIds();
  const input = useRef<HTMLInputElement>(null);
  const [value, setValue] = useControlled<number | null>(props.value, props.defaultValue ?? null, props.onChange);
  const [text, setText] = useState(value === null ? "" : formatDuration(w, value));
  const editing = useRef(false);
  useEffect(() => { if (!editing.current) setText(value === null ? "" : formatDuration(w, value)); }, [value]);
  const read = text.trim() ? readDuration(text) : null;
  const problem = !text.trim() ? null : read === null ? w.durationUnread
    : read < min ? w.atLeast(formatDuration(w, min)) : read > max ? w.atMost(formatDuration(w, max)) : null;
  const accept = (next: string) => {
    setText(next);
    const minutes = next.trim() ? readDuration(next) : null;
    const good = minutes !== null && minutes >= min && minutes <= max ? minutes : null;
    if (good !== value) setValue(good);
  };
  const set = (minutes: number) => { const next = Math.max(min, Math.min(max, minutes)); setText(formatDuration(w, next)); setValue(next); };
  return (
    <Shell {...props} label={label} hideLabel={props.hideLabel ?? !props.label} ids={ids} icon="clock" found={problem} filled={!!text}
      onClear={() => { setText(""); setValue(null); }} formValue={value === null ? null : String(value)}
      after={presets.length > 0 && !readOnly && (
        <span className="du-calendar-chips" role="group" aria-label={w.usualDurations}>
          {presets.filter((minutes) => minutes >= min && minutes <= max).map((minutes) => (
            <Chip key={minutes} size="xs" selected={value === minutes} disabled={disabled} onClick={() => set(minutes)}>
              {formatDuration(w, minutes)}
            </Chip>
          ))}
        </span>
      )}>
      <input ref={input} className="du-calendar-input" value={text} placeholder={placeholder} disabled={disabled} readOnly={readOnly} required={props.required}
        aria-label={label} aria-invalid={!!(props.error ?? problem) || undefined} aria-describedby={ids.note} autoComplete="off"
        onFocus={() => { editing.current = true; }}
        onBlur={() => { editing.current = false; if (value !== null) setText(formatDuration(w, value)); }}
        onChange={(event) => accept(event.target.value)}
        onKeyDown={(event) => {
          if (isComposing(event) || readOnly || (event.key !== "ArrowUp" && event.key !== "ArrowDown")) return;
          event.preventDefault();
          const size = event.shiftKey ? 60 : 5;
          set((value ?? 0) + (event.key === "ArrowUp" ? size : -size));
        }} />
    </Shell>
  );
}
