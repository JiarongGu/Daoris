/* 每周可用时间。WeeklyHours 用写的，HoursGrid 用刷的，两者的值一样，可以放在一起互相换。 */
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useCalendarWords } from "./words.ts";
import { Switch, Checkbox } from "../forms/choice/Choice.tsx";
import { useRef, useState, type KeyboardEvent, type PointerEvent } from "react";
import { Button, IconButton, TextButton } from "../foundation/button.tsx";
import {
  DAY_MINUTES, formatTime, minutesOf, timeFrom, weekdayName, weekdayOrder, type Clock, type TimeRange, type Weekday,
} from "./core/dates.ts";
import { describeHours, describeWeekTotal, isWithinHours, mergeTimeRanges, paintTimeRange, type WeekHours } from "./core/hours.ts";
import { trackPointer, useControlled } from "./parts/hooks.ts";
import { Popover } from "./parts/Popover.tsx";
import { useCalendarSettings } from "./parts/settings.tsx";
import { TimeRangeField } from "./TimeField.tsx";
import "./styles/base.css";
import "./styles/month.css";

type HoursValue = {
  value?: WeekHours;
  defaultValue?: WeekHours;
  onChange?: (hours: WeekHours) => void;
  disabled?: boolean;
  label?: string;
  clock?: Clock;
};

export type WeeklyHoursProps = HoursValue & { /** 新加一段时的默认值 */ fresh?: TimeRange } & RootProps;

export function WeeklyHours(props: WeeklyHoursProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const { disabled, label = w.weeklyHours, fresh = { start: "09:00", end: "18:00" }, clock = settings.clock } = props;
  const [value, setValue] = useControlled<WeekHours>(props.value, props.defaultValue ?? {}, props.onChange);
  const [copying, setCopying] = useState<Weekday | null>(null);
  const setDay = (weekday: Weekday, ranges: TimeRange[]) => {
    const next = { ...value };
    if (ranges.length) next[weekday] = ranges; else delete next[weekday];
    setValue(next);
  };
  const add = (weekday: Weekday) => {
    const ranges = value[weekday] ?? [];
    if (!ranges.length) { setDay(weekday, [fresh]); return; }
    // 接在最后一段后面，留出一小时；放不下就补在最前面。
    const last = Math.max(...ranges.map((range) => minutesOf(range.end)));
    const first = Math.min(...ranges.map((range) => minutesOf(range.start)));
    const range = last + 120 <= DAY_MINUTES ? { start: timeFrom(last + 60), end: timeFrom(last + 120) }
      : first >= 120 ? { start: timeFrom(first - 120), end: timeFrom(first - 60) } : null;
    if (range) setDay(weekday, [...ranges, range].sort((a, b) => a.start.localeCompare(b.start)));
  };
  return (
    <div style={props.style} ref={props.ref} className={cx("du-calendar-hours", props.className)} role="group" aria-label={label}>
      {weekdayOrder(settings.weekStart).map((weekday) => {
        const ranges = value[weekday] ?? [];
        const overlapped = mergeTimeRanges(ranges).length < ranges.length;
        return (
          <div key={weekday} className="du-calendar-hours-day" data-off={ranges.length ? undefined : ""}>
            <Switch size="sm" checked={!!ranges.length} disabled={disabled} onChange={(on) => setDay(weekday, on ? [fresh] : [])} label={weekdayName(w, weekday)} />
            <div className="du-calendar-hours-ranges">
              {!ranges.length && <span className="du-calendar-hours-none">{w.notFree}</span>}
              {ranges.map((range, index) => (
                <div key={index} className="du-calendar-hours-range">
                  <TimeRangeField label={w.partOf(weekdayName(w, weekday), index + 1)} hideLabel size="sm" required showLength={false} clock={clock} value={range} disabled={disabled}
                    onChange={(next) => { if (next) setDay(weekday, ranges.map((item, at) => (at === index ? next : item))); }} />
                  <IconButton size="sm" icon="close" label={w.deletePartOf(weekdayName(w, weekday), index + 1)} hint={w.deletePart} disabled={disabled} onClick={() => setDay(weekday, ranges.filter((_, at) => at !== index))} />
                </div>
              ))}
              {overlapped && (
                <span className="du-calendar-note" data-tone="notice">{w.partsTouch}
                  <TextButton disabled={disabled} onClick={() => setDay(weekday, mergeTimeRanges(ranges))}>{w.merge}</TextButton>
                </span>
              )}
            </div>
            <span className="du-calendar-hours-acts">
              <IconButton size="sm" icon="plus" label={w.addPartTo(weekdayName(w, weekday))} hint={w.addPart} disabled={disabled} onClick={() => add(weekday)} />
              <CopyDay weekday={weekday} open={copying === weekday} disabled={disabled || !ranges.length} onOpen={() => setCopying(weekday)} onClose={() => setCopying(null)}
                onCopy={(targets) => { const next = { ...value }; for (const target of targets) next[target] = ranges; setValue(next); setCopying(null); }} />
            </span>
          </div>
        );
      })}
      <p className="du-calendar-hours-total" aria-live="polite">{describeWeekTotal(w, value)}</p>
    </div>
  );
}

function CopyDay({ weekday, open, disabled, onOpen, onClose, onCopy }: {
  weekday: Weekday; open: boolean; disabled?: boolean; onOpen: () => void; onClose: () => void; onCopy: (targets: Weekday[]) => void;
}) {
  const w = useCalendarWords();
  const button = useRef<HTMLButtonElement>(null);
  const [targets, setTargets] = useState<Weekday[]>([]);
  const others = weekdayOrder(1).filter((item) => item !== weekday);
  return (
    <>
      <IconButton size="sm" icon="copy" label={w.copyDayTo(weekdayName(w, weekday))} hint={w.copyToOthers} ref={button} disabled={disabled} aria-expanded={open} onClick={() => { setTargets(others.filter((item) => item >= 1 && item <= 5)); if (open) onClose(); else onOpen(); }} />
      <Popover open={open} anchor={button} onClose={onClose} label={w.copyTo} placement="bottom-end">
        <div className="du-calendar-copy">
          <span className="du-calendar-caption">{w.copyHoursOf(weekdayName(w, weekday))}</span>
          {others.map((item) => (
            <Checkbox key={item} size="sm" checked={targets.includes(item)} onChange={(on) => setTargets(on ? [...targets, item] : targets.filter((other) => other !== item))} label={weekdayName(w, item, "long")} />
          ))}
          <Button size="sm" variant="solid" disabled={!targets.length} onClick={() => onCopy(targets)}>{w.copy}</Button>
        </div>
      </Popover>
    </>
  );
}

/* ---------- 刷格子 ---------- */

export type HoursGridProps = HoursValue & {
  /** 一格多少分钟，默认 30 */
  step?: 15 | 30 | 60;
  /** 显示哪几个小时 */
  from?: number;
  to?: number;
} & RootProps;

type Cell = { column: number; row: number };

/**
 * 按住拖出一块，起点原来是空的就涂上，是满的就擦掉。
 * 键盘：方向键走，空格改一格，Shift 加方向键连着改。
 */
export function HoursGrid(props: HoursGridProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const { step = 30, from = 7, to = 22, disabled, label = w.weeklyHours, clock = settings.clock } = props;
  const [value, setValue] = useControlled<WeekHours>(props.value, props.defaultValue ?? {}, props.onChange);
  const [drag, setDrag] = useState<{ start: Cell; end: Cell; on: boolean } | null>(null);
  const [cursor, setCursor] = useState<Cell>({ column: 0, row: 0 });
  const grid = useRef<HTMLDivElement>(null);
  const days = weekdayOrder(settings.weekStart);
  const rows = Math.round(((to - from) * 60) / step);
  const minuteOf = (row: number) => from * 60 + row * step;
  const isOn = ({ column, row }: Cell) => isWithinHours(value, days[column], minuteOf(row), minuteOf(row) + step);

  const paint = (a: Cell, b: Cell, on: boolean) => {
    const next = { ...value };
    const top = Math.min(a.row, b.row);
    const bottom = Math.max(a.row, b.row);
    for (let column = Math.min(a.column, b.column); column <= Math.max(a.column, b.column); column += 1) {
      const ranges = paintTimeRange(next[days[column]] ?? [], { start: timeFrom(minuteOf(top)), end: timeFrom(minuteOf(bottom) + step) }, on);
      if (ranges.length) next[days[column]] = ranges; else delete next[days[column]];
    }
    setValue(next);
  };
  const cellAt = (x: number, y: number): Cell => {
    const box = grid.current!.getBoundingClientRect();
    const clamp = (at: number, size: number) => Math.max(0, Math.min(size - 1, Math.floor(at)));
    return { column: clamp(((x - box.left) / box.width) * 7, 7), row: clamp(((y - box.top) / box.height) * rows, rows) };
  };
  const begin = (event: PointerEvent) => {
    if (disabled || event.button !== 0) return;
    const start = cellAt(event.clientX, event.clientY);
    const on = !isOn(start);
    let end = start;
    setCursor(start);
    trackPointer(event.nativeEvent, {
      threshold: 0,
      onStart: () => setDrag({ start, end, on }),
      onMove: ({ x, y }) => { end = cellAt(x, y); setDrag({ start, end, on }); },
      onEnd: () => { setDrag(null); paint(start, end, on); },
      onCancel: () => setDrag(null),
    });
  };
  const onKeyDown = (event: KeyboardEvent) => {
    const moves: Record<string, [number, number]> = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };
    const move = moves[event.key];
    if (move) {
      event.preventDefault();
      const next = { column: Math.max(0, Math.min(6, cursor.column + move[0])), row: Math.max(0, Math.min(rows - 1, cursor.row + move[1])) };
      if (event.shiftKey && !disabled) paint(cursor, next, isOn(cursor));
      setCursor(next);
      grid.current?.querySelector<HTMLElement>(`[data-cell="${next.column}-${next.row}"]`)?.focus();
    }
    if ((event.key === " " || event.key === "Enter") && !disabled) { event.preventDefault(); paint(cursor, cursor, !isOn(cursor)); }
  };
  const covered = ({ column, row }: Cell) => !!drag
    && column >= Math.min(drag.start.column, drag.end.column) && column <= Math.max(drag.start.column, drag.end.column)
    && row >= Math.min(drag.start.row, drag.end.row) && row <= Math.max(drag.start.row, drag.end.row);
  return (
    <div style={props.style} ref={props.ref} className={cx("du-calendar-paint", props.className)} data-disabled={disabled ? "" : undefined}>
      <div className="du-calendar-paint-head" aria-hidden="true"><span />{days.map((weekday) => <span key={weekday}>{weekdayName(w, weekday)}</span>)}</div>
      <div className="du-calendar-paint-body">
        <div className="du-calendar-paint-hours" aria-hidden="true">
          {Array.from({ length: to - from }, (_, index) => <span key={index}>{formatTime(w, timeFrom((from + index) * 60), clock)}</span>)}
        </div>
        <div ref={grid} role="grid" aria-label={label} aria-multiselectable="true" className="du-calendar-paint-grid" onPointerDown={begin} onKeyDown={onKeyDown}>
          {Array.from({ length: rows }, (_, row) => (
            <div key={row} role="row" className="du-calendar-paint-row" data-hour={minuteOf(row) % 60 === 0 ? "" : undefined}>
              {days.map((weekday, column) => {
                const cell = { column, row };
                const on = covered(cell) ? drag!.on : isOn(cell);
                return (
                  <span key={weekday} role="gridcell" data-cell={`${column}-${row}`} aria-selected={on} data-covered={covered(cell) ? "" : undefined}
                    tabIndex={cursor.column === column && cursor.row === row ? 0 : -1} aria-disabled={disabled || undefined}
                    aria-label={`${weekdayName(w, weekday)} ${formatTime(w, timeFrom(minuteOf(row)), clock)}，${on ? w.free : w.notFree}`} />
                );
              })}
            </div>
          ))}
        </div>
      </div>
      <p className="du-calendar-hours-total" aria-live="polite">{describeHours(w, value)}</p>
    </div>
  );
}
