/* 月视图。行高决定放得下几条，放不下的收进“还有几项”。 */
import { useCalendarWords } from "../words.ts";
import { useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent } from "react";
import {
  addDays, addMonths, DAY_MINUTES, datePart, dayNumber, formatDate, formatMonth, isoWeek, isWeekend, monthOf, monthWeeks, weekdayName, weekdayOf,
  type DateText, type MonthText, type Weekday,
} from "../core/dates.ts";
import { eventTitle, firstDay, isBanner, lastDay, type Occurrence } from "../core/events.ts";
import { laneCount, layoutLanes } from "../core/layout.ts";
import { dayNote } from "../core/lunar.ts";
import { isComposing, trackPointer, useSize } from "../parts/hooks.ts";
import { dismissedJustNow, Popover } from "../parts/Popover.tsx";
import { canMove, EventButton, useScheduleContext, type Draft } from "./Shared.tsx";
import "../styles/base.css";
import "../styles/schedule.css";

export type MonthGridProps = {
  month: MonthText;
  occurrences: readonly Occurrence[];
  weekStart: Weekday;
  weekNumbers?: boolean;
  /** 键盘走出这个月时翻页 */
  onMonthChange: (month: MonthText) => void;
};

const HEAD = 30;
const LANE = 23;
const MIN_ROW = 108;

export function MonthGrid({ month, occurrences, weekStart, weekNumbers, onMonthChange }: MonthGridProps) {
  const w = useCalendarWords();
  const context = useScheduleContext();
  const { today, readOnly, lunar, marks, draft } = context;
  const weeks = useMemo(() => monthWeeks(month, weekStart, false), [month, weekStart]);
  const [measure, size] = useSize<HTMLDivElement>();
  const grid = useRef<HTMLDivElement>(null);
  const [ghost, setGhost] = useState<(Draft & { key: string | null }) | null>(null);
  const [cursor, setCursor] = useState<DateText>(monthOf(today) === month ? today : `${month}-01`);
  const [more, setMore] = useState<DateText | null>(null);
  const shownCursor = weeks.some((week) => week.includes(cursor)) ? cursor : `${month}-01`;
  const rowHeight = Math.max(MIN_ROW, size.height / weeks.length || MIN_ROW);
  const capacity = Math.max(2, Math.floor((rowHeight - HEAD - 4) / LANE));

  const rows = useMemo(() => weeks.map((week) => {
    const start = dayNumber(week[0]);
    const items = occurrences.flatMap((occurrence) => {
      const from = firstDay(occurrence);
      // 过了零点才散场的聚会只写在开始那天。
      const to = isBanner(occurrence) ? lastDay(occurrence) : from;
      return to < start || from > start + 6 ? [] : [{
        key: occurrence.key, occurrence, first: Math.max(0, from - start), last: Math.min(6, to - start), before: from < start, after: to > start + 6,
      }];
    });
    return { week, start, items, lanes: layoutLanes(items) };
  }), [weeks, occurrences]);

  /* ---------- 指针 ---------- */

  const dayFrom = (x: number, y: number): number => {
    const box = grid.current!.getBoundingClientRect();
    const column = Math.max(0, Math.min(6, Math.floor(((x - box.left) / box.width) * 7)));
    const row = Math.max(0, Math.min(weeks.length - 1, Math.floor(((y - box.top) / box.height) * weeks.length)));
    return dayNumber(weeks[row][column]);
  };
  const create = (event: PointerEvent) => {
    if (event.button !== 0 || readOnly || dismissedJustNow()) return;
    const start = dayFrom(event.clientX, event.clientY);
    const make = (day: number) => ({ key: null, allDay: true, from: Math.min(start, day) * DAY_MINUTES, to: (Math.max(start, day) + 1) * DAY_MINUTES });
    let last = make(start);
    trackPointer(event.nativeEvent, {
      onMove: ({ x, y }) => { last = make(dayFrom(x, y)); setGhost(last); },
      onEnd: () => { setGhost(null); context.onCreate(last); },
      onCancel: () => setGhost(null),
    });
  };
  const drag = (event: PointerEvent, occurrence: Occurrence, side?: "start" | "end") => {
    if (event.button !== 0) return;
    const start = dayFrom(event.clientX, event.clientY);
    const movable = canMove(occurrence, readOnly);
    const base = { key: occurrence.key, allDay: occurrence.allDay, from: occurrence.from, to: occurrence.to, resource: occurrence.event.resource, hue: occurrence.event.hue, title: eventTitle(w, occurrence.event) };
    let last = base;
    let copy = false;
    trackPointer(event.nativeEvent, {
      onMove: ({ x, y, altKey }) => {
        if (!movable) return;
        const shift = (dayFrom(x, y) - start) * DAY_MINUTES;
        copy = altKey && !side;
        last = side === "end" ? { ...base, to: Math.max(base.from + DAY_MINUTES, base.to + shift) }
          : side === "start" ? { ...base, from: Math.min(base.to - DAY_MINUTES, base.from + shift) }
            : { ...base, from: base.from + shift, to: base.to + shift };
        setGhost(last);
      },
      onEnd: (moved) => {
        setGhost(null);
        if (!moved) { if (!side) context.onOpen(occurrence); return; }
        if (copy) context.onCopy(occurrence, last);
        else if (last.from !== base.from || last.to !== base.to) context.onMove(occurrence, last);
      },
      onCancel: () => setGhost(null),
    });
  };

  /* ---------- 键盘 ---------- */

  const onKeyDown = (event: KeyboardEvent<HTMLElement>, date: DateText) => {
    if (event.target !== event.currentTarget || isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
    const moves: Record<string, () => DateText> = {
      ArrowLeft: () => addDays(date, -1), ArrowRight: () => addDays(date, 1), ArrowUp: () => addDays(date, -7), ArrowDown: () => addDays(date, 7),
      PageUp: () => addMonths(date, -1), PageDown: () => addMonths(date, 1),
    };
    if (moves[event.key]) {
      event.preventDefault();
      const next = moves[event.key]();
      setCursor(next);
      if (!weeks.some((week) => week.includes(next)) || event.key.startsWith("Page")) onMonthChange(monthOf(next));
      requestAnimationFrame(() => grid.current?.querySelector<HTMLElement>(`[data-cell="${next}"]`)?.focus());
    } else if (event.key === "Enter" && !readOnly) {
      event.preventDefault();
      const day = dayNumber(date);
      context.onCreate({ from: day * DAY_MINUTES, to: (day + 1) * DAY_MINUTES, allDay: true });
    }
  };

  const floating = ghost ?? draft;
  const floatingDays = floating && [Math.floor(floating.from / DAY_MINUTES), Math.floor((floating.to - 1) / DAY_MINUTES)];
  const moreItems = more ? occurrences.filter((item) => firstDay(item) <= dayNumber(more) && (isBanner(item) ? lastDay(item) : firstDay(item)) >= dayNumber(more)) : [];

  return (
    <div className="du-calendar-monthview" data-weeknumbers={weekNumbers ? "" : undefined} data-dragging={ghost ? "" : undefined}>
      <div className="du-calendar-monthview-head" aria-hidden="true">
        {weeks[0].map((date) => <span key={date} data-weekend={isWeekend(date) ? "" : undefined}>{weekdayName(w, weekdayOf(date))}</span>)}
      </div>
      <div ref={measure} className="du-calendar-monthview-scroll">
        {weekNumbers && <div className="du-calendar-monthview-weeks" aria-hidden="true">{weeks.map((week) => <span key={week[0]}>{isoWeek(week[3]).week}</span>)}</div>}
        <div ref={grid} role="grid" aria-label={w.eventsOn(formatMonth(w, month))} className="du-calendar-monthview-grid" style={{ "--_rows": weeks.length, "--_row": `${MIN_ROW}px` } as CSSProperties}>
          {rows.map(({ week, start, items, lanes }) => {
            const overflow = laneCount(lanes) > capacity;
            const visible = overflow ? capacity - 1 : capacity;
            const marker = floatingDays && floatingDays[1] >= start && floatingDays[0] <= start + 6
              ? { first: Math.max(0, floatingDays[0] - start), last: Math.min(6, floatingDays[1] - start), start: floatingDays[0] >= start } : null;
            return (
              <div key={week[0]} role="row" className="du-calendar-monthview-row">
                {week.map((date, column) => {
                  const mark = marks.get(date);
                  const note = lunar ? dayNote(date) : null;
                  const hidden = items.filter((item) => item.first <= column && item.last >= column && lanes.get(item.key)! >= visible).length;
                  const count = items.filter((item) => item.first <= column && item.last >= column).length;
                  return (
                    <div key={date} role="gridcell" data-cell={date} className="du-calendar-monthview-cell" tabIndex={date === shownCursor ? 0 : -1} style={{ gridColumn: column + 1 }}
                      data-today={date === today ? "" : undefined} data-outside={monthOf(date) !== month ? "" : undefined} data-weekend={isWeekend(date) ? "" : undefined}
                      aria-label={`${formatDate(w, date, "full")}，${count ? w.eventCount(count) : w.noEvents}`} aria-current={date === today ? "date" : undefined}
                      onPointerDown={create} onKeyDown={(event) => onKeyDown(event, date)}>
                      <span className="du-calendar-monthview-day">
                        <button type="button" tabIndex={-1} aria-label={w.seeDay(formatDate(w, date))} onPointerDown={(event) => event.stopPropagation()} onClick={() => context.onDay(date)}>
                          {datePart(date).day === 1 ? formatDate(w, date, "short") : datePart(date).day}
                        </button>
                        {mark && <i data-kind={mark.kind}>{mark.kind === "rest" ? w.off : w.on}</i>}
                        {note && <span data-kind={note.kind}>{note.text}</span>}
                      </span>
                      {hidden > 0 && (
                        <button type="button" className="du-calendar-more" data-more={date} style={{ top: HEAD + visible * LANE }} aria-expanded={more === date}
                          onPointerDown={(event) => event.stopPropagation()} onClick={() => setMore(more === date ? null : date)}>{w.hiddenMore(hidden)}</button>
                      )}
                    </div>
                  );
                })}
                <div className="du-calendar-monthview-items" style={{ top: HEAD }}>
                  {items.map(({ key, occurrence, first, last, before, after }) => {
                    const lane = lanes.get(key)!;
                    if (lane >= visible) return null;
                    const banner = isBanner(occurrence);
                    return (
                      <EventButton key={key} occurrence={occurrence} shape={banner ? "bar" : "line"} dragging={ghost?.key === key} before={before} after={after}
                        style={{ left: `calc(${(first / 7) * 100}% + 3px)`, width: `calc(${((last - first + 1) / 7) * 100}% - 7px)`, top: lane * LANE, height: LANE - 3 }}
                        onPress={(event) => drag(event, occurrence)} onResize={banner ? (event, side) => drag(event, occurrence, side) : undefined} />
                    );
                  })}
                </div>
                {marker && (
                  <span className="du-calendar-monthview-marker" data-draft={marker.start ? "" : undefined} data-hue={floating!.hue}
                    style={{ left: `${(marker.first / 7) * 100}%`, width: `${((marker.last - marker.first + 1) / 7) * 100}%` }} />
                )}
              </div>
            );
          })}
        </div>
      </div>
      <Popover open={!!more} anchor={() => grid.current?.querySelector(`[data-more="${more}"]`)} onClose={() => setMore(null)}
        label={more ? w.eventsOn(formatDate(w, more)) : ""} placement="right-start">
        {more && (
          <div className="du-calendar-daylist">
            <strong>{formatDate(w, more, "full")}</strong>
            {moreItems.map((occurrence) => <EventButton key={occurrence.key} occurrence={occurrence} shape={isBanner(occurrence) ? "bar" : "line"} />)}
          </div>
        )}
      </Popover>
    </div>
  );
}
