/* 日、三日、工作周、周视图，以及按人或会议室并排的一天。 */
import { useCalendarWords } from "../words.ts";
import { useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent } from "react";
import { TextButton } from "../../foundation/button.tsx";
import {
  DAY_MINUTES, datePart, dayNumber, formatDate, formatTime, isWeekend, minutesOf, timeFrom, timeOf, weekdayName, weekdayOf, type DateText,
} from "../core/dates.ts";
import { eventTitle, isBanner, type Occurrence } from "../core/events.ts";
import { mergeTimeRanges } from "../core/hours.ts";
import { laneCount, layoutColumns, layoutLanes } from "../core/layout.ts";
import { dayNote } from "../core/lunar.ts";
import { offsetAt, offsetLabel, toInstant, toWall, zoneCity } from "../core/zones.ts";
import { isComposing, trackPointer, useLatest } from "../parts/hooks.ts";
import { dismissedJustNow } from "../parts/Popover.tsx";
import { canMove, columnsOf, EventButton, spanText, useScheduleContext, type Draft, type Resource } from "./shared.tsx";
import "../styles/base.css";
import "../styles/schedule.css";

export type GridColumn = { key: string; date: DateText; resource?: Resource };

export type TimeGridProps = {
  columns: readonly GridColumn[];
  occurrences: readonly Occurrence[];
  /** 左侧再列出的时区 */
  extraZones?: readonly string[];
  /** 打开时滚到几点，默认是现在前一小时，不是今天就是 8 点 */
  startHour?: number;
};

type Ghost = Draft & { key: string | null; column: number; copy?: boolean };

const HEIGHT = { min: 32, start: 52, max: 132 };
const LANE = 26;
const snapTo = (value: number, step: number) => Math.round(value / step) * step;

export function TimeGrid({ columns, occurrences, extraZones = [], startHour }: TimeGridProps) {
  const w = useCalendarWords();
  const context = useScheduleContext();
  const { zone, clock, today, nowAt, step, readOnly, lunar, marks, hours, draft } = context;
  const scroller = useRef<HTMLDivElement>(null);
  const body = useRef<HTMLDivElement>(null);
  const lane = useRef<HTMLDivElement>(null);
  const [hourHeight, setHourHeight] = useState(HEIGHT.start);
  const [ghost, setGhost] = useState<Ghost | null>(null);
  const [expanded, setExpanded] = useState(false);
  const [cursor, setCursor] = useState<{ column: number; from: number; to: number } | null>(null);
  const [keyboard, setKeyboard] = useState(false);
  const size = columns.length;
  const byResource = !!columns[0]?.resource;
  const nowMinute = nowAt - dayNumber(today) * DAY_MINUTES;

  /* ---------- 排版 ---------- */

  const banners = useMemo(() => {
    const items = occurrences.filter(isBanner).flatMap((occurrence) => {
      const place = columnsOf({ ...occurrence, resource: occurrence.event.resource }, columns);
      return place ? [{ key: occurrence.key, occurrence, ...place }] : [];
    });
    return { items, lanes: layoutLanes(items) };
  }, [occurrences, columns]);

  const timed = useMemo(() => columns.map((column) => {
    const start = dayNumber(column.date) * DAY_MINUTES;
    const items = occurrences
      .filter((occurrence) => !isBanner(occurrence) && occurrence.from < start + DAY_MINUTES && occurrence.to > start
        && (!column.resource || occurrence.event.resource === column.resource.id))
      .map((occurrence) => ({ key: occurrence.key, occurrence, from: Math.max(0, occurrence.from - start), to: Math.min(DAY_MINUTES, occurrence.to - start) }));
    return { items, placed: layoutColumns(items, (20 / hourHeight) * 60) };
  }), [occurrences, columns, hourHeight]);

  const lanes = laneCount(banners.lanes);
  const shownLanes = expanded || lanes <= 3 ? lanes : 2;
  const hiddenIn = (column: number) => banners.items.filter((item) => item.first <= column && item.last >= column && banners.lanes.get(item.key)! >= shownLanes).length;

  /* ---------- 滚动与缩放 ---------- */

  const scrollKey = `${columns[0]?.date}|${size}`;
  useLayoutEffect(() => {
    const hour = startHour ?? (columns.some((column) => column.date === today) ? Math.max(0, nowMinute / 60 - 1.5) : 7.5);
    scroller.current!.scrollTop = hour * hourHeight;
    // 只在换了日子时回到开头，走时和缩放不动画面。
  }, [scrollKey, startHour]);

  const height = useLatest(hourHeight);
  useEffect(() => {
    const node = scroller.current!;
    const wheel = (event: WheelEvent) => {
      if (!event.ctrlKey && !event.metaKey) return;
      event.preventDefault();
      const before = height.current;
      const next = Math.max(HEIGHT.min, Math.min(HEIGHT.max, before * (event.deltaY < 0 ? 1.12 : 1 / 1.12)));
      // 指针下面的那一刻停在原处。
      const offset = event.clientY - body.current!.getBoundingClientRect().top;
      setHourHeight(next);
      requestAnimationFrame(() => { node.scrollTop += offset * (next / before - 1); });
    };
    node.addEventListener("wheel", wheel, { passive: false });
    return () => node.removeEventListener("wheel", wheel);
  }, [height]);

  /* ---------- 指针 ---------- */

  const locate = (x: number, y: number) => {
    const box = body.current!.getBoundingClientRect();
    const column = Math.max(0, Math.min(size - 1, Math.floor(((x - box.left) / box.width) * size)));
    const minute = Math.max(0, Math.min(DAY_MINUTES, ((y - box.top) / hourHeight) * 60));
    const strip = lane.current?.getBoundingClientRect();
    return { column, minute, at: dayNumber(columns[column].date) * DAY_MINUTES + minute, day: dayNumber(columns[column].date), inLane: !!strip && y < strip.bottom };
  };
  const resourceOf = (column: number) => columns[column].resource?.id;

  const begin = (event: PointerEvent, first: Ghost, move: (point: ReturnType<typeof locate>, keys: { altKey: boolean }) => Ghost, finish: (last: Ghost, moved: boolean) => void) => {
    let last = first;
    trackPointer(event.nativeEvent, {
      scroller: scroller.current,
      onMove: ({ x, y, altKey }) => { last = move(locate(x, y), { altKey }); setGhost(last); },
      onEnd: (moved) => { setGhost(null); finish(last, moved); },
      onCancel: () => setGhost(null),
    });
  };

  const createTimed = (event: PointerEvent) => {
    if (event.button !== 0 || readOnly || dismissedJustNow()) return;
    const start = locate(event.clientX, event.clientY);
    const base = start.day * DAY_MINUTES;
    const from = base + Math.min(DAY_MINUTES - step, Math.floor(start.minute / step) * step);
    const resource = resourceOf(start.column);
    const half = base + Math.min(DAY_MINUTES - 60, Math.floor(start.minute / 30) * 30);
    begin(event, { key: null, column: start.column, from: half, to: half + 60, allDay: false, resource },
      ({ minute }) => {
        const here = base + snapTo(minute, step);
        return { key: null, column: start.column, resource, allDay: false, from: Math.min(from, here), to: Math.max(from + step, here) };
      },
      (last) => context.onCreate(last));
  };

  const createBanner = (event: PointerEvent) => {
    if (event.button !== 0 || readOnly || dismissedJustNow()) return;
    const start = locate(event.clientX, event.clientY);
    const resource = resourceOf(start.column);
    const make = (day: number): Ghost => ({
      key: null, column: start.column, resource, allDay: true,
      from: Math.min(start.day, day) * DAY_MINUTES, to: (Math.max(start.day, day) + 1) * DAY_MINUTES,
    });
    begin(event, make(start.day), ({ day }) => make(byResource ? start.day : day), (last) => context.onCreate(last));
  };

  const press = (event: PointerEvent, occurrence: Occurrence) => {
    const banner = isBanner(occurrence);
    const start = locate(event.clientX, event.clientY);
    const length = occurrence.to - occurrence.from;
    const still: Ghost = { key: occurrence.key, column: start.column, from: occurrence.from, to: occurrence.to, allDay: occurrence.allDay, resource: occurrence.event.resource, hue: occurrence.event.hue };
    if (!canMove(occurrence, readOnly)) {
      trackPointer(event.nativeEvent, { onMove: () => {}, onEnd: (moved) => { if (!moved) context.onOpen(occurrence); } });
      return;
    }
    begin(event, still, (point, native) => {
      const target: Ghost = { ...still, column: point.column, resource: resourceOf(point.column) ?? still.resource, title: eventTitle(w, occurrence.event), copy: native.altKey };
      if (point.inLane) {
        if (banner) {
          const shift = (point.day - start.day) * DAY_MINUTES;
          return { ...target, from: occurrence.from + shift, to: occurrence.to + shift };
        }
        return { ...target, allDay: true, from: point.day * DAY_MINUTES, to: (point.day + 1) * DAY_MINUTES };
      }
      // 从全天区拖下来，先给一小时。
      const from = banner ? snapTo(point.at, step) : snapTo(point.at - (start.at - occurrence.from), step);
      return { ...target, allDay: false, from, to: from + (banner ? 60 : length) };
    }, (last, moved) => {
      if (!moved) { context.onOpen(occurrence); return; }
      if (last.copy) { context.onCopy(occurrence, last); return; }
      if (last.from !== still.from || last.to !== still.to || last.allDay !== still.allDay || last.resource !== still.resource) context.onMove(occurrence, last);
    });
  };

  const resize = (event: PointerEvent, occurrence: Occurrence, side: "start" | "end") => {
    if (event.button !== 0) return;
    const banner = isBanner(occurrence);
    const start = locate(event.clientX, event.clientY);
    const still: Ghost = { key: occurrence.key, column: start.column, from: occurrence.from, to: occurrence.to, allDay: occurrence.allDay, resource: occurrence.event.resource, hue: occurrence.event.hue, title: eventTitle(w, occurrence.event) };
    begin(event, still, ({ day, at }) => {
      if (banner) {
        const shift = (day - start.day) * DAY_MINUTES;
        return side === "end" ? { ...still, to: Math.max(still.from + DAY_MINUTES, still.to + shift) } : { ...still, from: Math.min(still.to - DAY_MINUTES, still.from + shift) };
      }
      return side === "end" ? { ...still, to: Math.max(still.from + step, snapTo(at, step)) } : { ...still, from: Math.min(still.to - step, snapTo(at, step)) };
    }, (last, moved) => { if (moved && (last.from !== still.from || last.to !== still.to)) context.onMove(occurrence, last); });
  };

  /* ---------- 键盘：在空格子里走，回车新建 ---------- */

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.target !== event.currentTarget || !cursor || isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
    const { column, from, to } = cursor;
    const length = to - from;
    let next = cursor;
    if (event.key === "ArrowUp" || event.key === "ArrowDown") {
      const by = event.key === "ArrowDown" ? 30 : -30;
      next = event.shiftKey ? { ...cursor, to: Math.max(from + 30, Math.min(DAY_MINUTES, to + by)) }
        : { ...cursor, from: Math.max(0, Math.min(DAY_MINUTES - length, from + by)), to: Math.max(length, Math.min(DAY_MINUTES, to + by)) };
    } else if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      next = { ...cursor, column: Math.max(0, Math.min(size - 1, column + (event.key === "ArrowRight" ? 1 : -1))) };
    } else if (event.key === "Home") next = { ...cursor, from: 480, to: 480 + length };
    else if ((event.key === "Enter" || event.key === " ") && !readOnly) {
      event.preventDefault();
      const base = dayNumber(columns[column].date) * DAY_MINUTES;
      context.onCreate({ from: base + from, to: base + to, allDay: false, resource: resourceOf(column) });
      return;
    } else return;
    event.preventDefault();
    setCursor(next);
    const node = scroller.current!;
    const top = (next.from / 60) * hourHeight;
    const head = node.clientHeight - 160;
    if (top < node.scrollTop) node.scrollTop = top - 20;
    else if (top > node.scrollTop + head) node.scrollTop = top - head;
    const base = dayNumber(columns[next.column].date) * DAY_MINUTES;
    context.say(`${columns[next.column].resource?.name ?? ""} ${spanText(w, { from: base + next.from, to: base + next.to, allDay: false }, clock)}`.trim());
  };

  /* ---------- 画出来 ---------- */

  const floating = ghost ?? (draft && { ...draft, key: null, column: -1 });
  const floatingPieces = floating && !floating.allDay ? columns.flatMap((column, index) => {
    const base = dayNumber(column.date) * DAY_MINUTES;
    const from = Math.max(0, floating.from - base);
    const to = Math.min(DAY_MINUTES, floating.to - base);
    return to > from && (!column.resource || column.resource.id === floating.resource) ? [{ index, from, to }] : [];
  }) : [];
  const floatingBanner = floating?.allDay ? columnsOf(floating, columns) : null;
  const firstDate = columns[0].date;
  const gutters = [...extraZones, zone];
  const laneRows = Math.max(1, shownLanes + (floatingBanner ? 1 : 0) + (lanes > shownLanes ? 1 : 0));
  const style = { "--columns": size, "--hour": `${hourHeight}px`, "--gutters": gutters.length } as CSSProperties;

  return (
    <div ref={scroller} className="du-calendar-grid" style={style} data-dragging={ghost ? "" : undefined}>
      <div className="du-calendar-grid-inner">
        <div className="du-calendar-grid-head">
          <div className="du-calendar-grid-corner">
            {gutters.map((item) => {
              const label = offsetLabel(offsetAt(toInstant(`${firstDate}T12:00`, zone), item));
              return <span key={item} title={`${zoneCity(w, item)}，${label}`}>{gutters.length > 1 ? zoneCity(w, item) : label}</span>;
            })}
          </div>
          <div className="du-calendar-grid-days">
            {columns.map((column) => {
              const mark = marks.get(column.date);
              const note = lunar ? dayNote(column.date) : null;
              return (
                <div key={column.key} className="du-calendar-grid-day" data-today={column.date === today ? "" : undefined} data-weekend={isWeekend(column.date) ? "" : undefined}>
                  {column.resource ? (
                    <span className="du-calendar-grid-resource" data-hue={column.resource.hue}><strong>{column.resource.name}</strong>{column.resource.note && <span>{column.resource.note}</span>}</span>
                  ) : (
                    <button type="button" aria-label={w.seeThisDay(formatDate(w, column.date, "full"))} aria-current={column.date === today ? "date" : undefined} onClick={() => context.onDay(column.date)}>
                      <span>{weekdayName(w, weekdayOf(column.date))}</span><strong>{datePart(column.date).day}</strong>
                      {(mark || note) && <span className="du-calendar-grid-note" data-kind={mark?.kind ?? note?.kind}>{mark ? `${mark.kind === "rest" ? w.off : w.on}${mark.name ? ` ${mark.name}` : ""}` : note!.text}</span>}
                    </button>
                  )}
                </div>
              );
            })}
          </div>
          <div className="du-calendar-grid-lane-name">
            {lanes > 3 ? (
              <TextButton trailing={expanded ? "chevronUp" : "chevronDown"} aria-expanded={expanded} onClick={() => setExpanded(!expanded)}>{w.allDay}</TextButton>
            ) : w.allDay}
          </div>
          <div ref={lane} className="du-calendar-grid-lanes" style={{ gridTemplateRows: `repeat(${laneRows}, ${LANE}px)` }} onPointerDown={createBanner}>
            {columns.map((column, index) => <span key={column.key} className="du-calendar-grid-lane-day" style={{ gridColumn: index + 1, gridRow: `1 / span ${laneRows}` }} />)}
            {banners.items.map(({ key, occurrence, first, last }) => {
              const row = banners.lanes.get(key)!;
              if (row >= shownLanes) return null;
              const from = dayNumber(columns[first].date) * DAY_MINUTES;
              const to = (dayNumber(columns[last].date) + 1) * DAY_MINUTES;
              return (
                <EventButton key={key} occurrence={occurrence} shape="bar" dragging={ghost?.key === key} before={occurrence.from < from} after={occurrence.to > to}
                  style={{ gridColumn: `${first + 1} / ${last + 2}`, gridRow: row + 1 }} onPress={(event) => press(event, occurrence)} onResize={byResource ? undefined : (event, side) => resize(event, occurrence, side)} />
              );
            })}
            {floatingBanner && (
              <span className="du-calendar-event du-calendar-ghost" data-shape="bar" data-draft="" data-hue={floating!.hue}
                style={{ gridColumn: `${floatingBanner.first + 1} / ${floatingBanner.last + 2}`, gridRow: shownLanes + 1 }}>{floating!.title || w.newEvent}</span>
            )}
            {lanes > shownLanes && columns.map((column, index) => {
              const count = hiddenIn(index);
              return count > 0 && (
                <button key={`more-${column.key}`} type="button" className="du-calendar-more" style={{ gridColumn: index + 1, gridRow: laneRows }}
                  onPointerDown={(event) => event.stopPropagation()} onClick={() => setExpanded(true)}>{w.hiddenMore(count)}</button>
              );
            })}
          </div>
        </div>
        <div className="du-calendar-grid-main" style={{ height: hourHeight * 24 }}>
          <div className="du-calendar-grid-gutter" aria-hidden="true">
            {gutters.map((item) => (
              <div key={item} data-main={item === zone ? "" : undefined}>
                {Array.from({ length: 23 }, (_, index) => {
                  const time = timeFrom((index + 1) * 60);
                  const local = item === zone ? time : timeOf(toWall(toInstant(`${firstDate}T${time}`, zone), item));
                  const covered = item === zone && columns.some((column) => column.date === today) && Math.abs(nowMinute - (index + 1) * 60) < (12 / hourHeight) * 60;
                  return <span key={time} style={{ top: (index + 1) * hourHeight }}>{covered ? "" : formatTime(w, local, clock)}</span>;
                })}
              </div>
            ))}
            {columns.some((column) => column.date === today) && <b style={{ top: (nowMinute / 60) * hourHeight }}>{formatTime(w, timeFrom(nowMinute), clock)}</b>}
          </div>
          <div ref={body} className="du-calendar-grid-columns" role="application" aria-roledescription={w.eventGrid} tabIndex={0} data-keyboard={keyboard ? "" : undefined}
            aria-label={w.gridHelp} onKeyDown={onKeyDown}
            onFocus={(event) => {
              if (event.target !== event.currentTarget) return;
              setKeyboard(event.currentTarget.matches(":focus-visible"));
              if (!cursor || cursor.column >= size) setCursor({ column: Math.max(0, columns.findIndex((column) => column.date === today)), from: 540, to: 600 });
            }}
            onBlur={() => setKeyboard(false)}>
            {columns.map((column, index) => (
              <div key={column.key} className="du-calendar-grid-column" data-today={column.date === today ? "" : undefined} data-weekend={isWeekend(column.date) ? "" : undefined}
                onPointerDown={createTimed}>
                {hours && offHours(mergeTimeRanges(hours[weekdayOf(column.date)] ?? []).map((range) => [minutesOf(range.start), minutesOf(range.end)])).map(([from, to]) => (
                  <span key={from} className="du-calendar-grid-off" style={{ top: (from / 60) * hourHeight, height: ((to - from) / 60) * hourHeight }} />
                ))}
                {timed[index].items.map(({ key, occurrence, from, to }) => {
                  const place = timed[index].placed.get(key)!;
                  const pixels = Math.max(18, ((to - from) / 60) * hourHeight);
                  const base = dayNumber(column.date) * DAY_MINUTES;
                  return (
                    <EventButton key={key} occurrence={occurrence} shape="block" dragging={ghost?.key === key} size={pixels < 34 ? "tiny" : pixels < 52 ? "short" : "tall"}
                      before={occurrence.from < base} after={occurrence.to > base + DAY_MINUTES}
                      style={{ top: (from / 60) * hourHeight + 1, height: pixels - 2, left: `calc(${(place.column / place.columns) * 100}% + 1px)`, width: `calc(${(place.span / place.columns) * 100}% - 3px)` }}
                      onPress={(event) => press(event, occurrence)} onResize={(event, side) => resize(event, occurrence, side)} />
                  );
                })}
                {floatingPieces.filter((piece) => piece.index === index).map((piece, order) => (
                  <div key="ghost" className="du-calendar-event du-calendar-ghost" data-shape="block" data-draft={order === 0 ? "" : undefined} data-hue={floating!.hue}
                    style={{ top: (piece.from / 60) * hourHeight, height: Math.max(16, ((piece.to - piece.from) / 60) * hourHeight - 2) }}>
                    <span className="du-calendar-event-title">{floating!.title || w.newEvent}{ghost?.copy && w.copying}</span>
                    <span className="du-calendar-event-time">{formatTime(w, timeFrom(piece.from), clock)} – {formatTime(w, timeFrom(piece.to), clock)}</span>
                  </div>
                ))}
                {keyboard && cursor?.column === index && <span className="du-calendar-grid-cursor" style={{ top: (cursor.from / 60) * hourHeight, height: ((cursor.to - cursor.from) / 60) * hourHeight }} />}
                {column.date === today && <span className="du-calendar-grid-now" style={{ top: (nowMinute / 60) * hourHeight }} aria-hidden="true" />}
              </div>
            ))}
          </div>
        </div>
      </div>
    </div>
  );
}

/** 工作时间以外的几段。 */
function offHours(ranges: number[][]): [number, number][] {
  const off: [number, number][] = [];
  let at = 0;
  for (const [from, to] of ranges) {
    if (from > at) off.push([at, from]);
    at = to;
  }
  if (at < DAY_MINUTES) off.push([at, DAY_MINUTES]);
  return off;
}
