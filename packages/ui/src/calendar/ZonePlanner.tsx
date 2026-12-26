/* 几个城市排在一起，拖动选框找一个大家都方便的时间。 */
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useCalendarWords } from "./words.ts";
import { useMemo, useRef, type CSSProperties, type KeyboardEvent, type PointerEvent } from "react";
import { IconButton } from "../foundation/Button.tsx";
import {
  addDays, DAY_MINUTES, dateOf, formatDate, formatDuration, formatTime, minutesOf, relativeDay, timeOf, wallFrom, wallMinutes, weekdayOf,
  type Clock, type DateText,
} from "./core/dates.ts";
import { isWithinHours, OFFICE_HOURS, type Span, type WeekHours } from "./core/hours.ts";
import { offsetAt, offsetLabel, toInstant, toWall, zoneCity } from "./core/zones.ts";
import { isComposing, trackPointer, useControlled } from "./parts/hooks.ts";
import { useCalendarSettings, useNow } from "./parts/Settings.tsx";
import "./styles/base.css";
import "./styles/planning.css";

export type PlannerPlace = {
  zone: string;
  /** 默认写城市名 */
  name?: string;
  /** 谁在那里 */
  note?: string;
  /** 当地方便的时间，默认是周一至周五 09:00–18:00 */
  hours?: WeekHours;
};

export type ZonePlannerProps = {
  places: readonly PlannerPlace[];
  /** 看哪一天，按第一个城市算 */
  date: DateText;
  /** 选中的时段，写第一个城市的墙上时间 */
  value?: Span | null;
  defaultValue?: Span | null;
  onChange?: (span: Span) => void;
  /** 时段对齐到多少分钟，默认 30 */
  step?: number;
  /** 没有选过时点一下得到多长，默认 60 */
  length?: number;
  clock?: Clock;
  onRemove?: (zone: string) => void;
  label?: string;
} & Pick<RootProps, "className" | "style">;

type Comfort = "good" | "early" | "night";

function comfortOf(hours: WeekHours, wall: number): Comfort {
  const minute = ((wall % DAY_MINUTES) + DAY_MINUTES) % DAY_MINUTES;
  if (isWithinHours(hours, weekdayOf(dateOf(wallFrom(wall))), minute, minute + 1)) return "good";
  return minute >= 420 && minute < 1320 ? "early" : "night";
}

export function ZonePlanner(props: ZonePlannerProps) {
  const w = useCalendarWords();
  const { places, date, step = 30, length = 60, onRemove, label = w.findAcross } = props;
  const settings = useCalendarSettings();
  const clock = props.clock ?? settings.clock;
  const now = useNow();
  const track = useRef<HTMLDivElement>(null);
  const [value, setValue] = useControlled<Span | null>(props.value, props.defaultValue ?? null, (next) => { if (next) props.onChange?.(next); });
  const home = places[0]?.zone ?? settings.timeZone;
  const base = wallMinutes(date);
  const dayStart = toInstant(`${date}T00:00`, home);

  // 每个城市一天里的 24 格。一格是半小时起步也看得清的一小时，按那一刻的真实偏移换算。
  const rows = useMemo(() => places.map((place) => ({
    place,
    offset: offsetAt(dayStart, place.zone),
    cells: Array.from({ length: 24 }, (_, hour) => {
      const wall = wallMinutes(toWall(dayStart + hour * 3_600_000, place.zone));
      return { wall, comfort: comfortOf(place.hours ?? OFFICE_HOURS, wall) };
    }),
  })), [places, dayStart]);

  const from = value ? wallMinutes(value.start) - base : null;
  const to = value ? wallMinutes(value.end) - base : null;
  const set = (start: number, end: number) => {
    const size = Math.max(step, end - start);
    const first = Math.max(0, Math.min(DAY_MINUTES - size, start));
    setValue({ start: wallFrom(base + first), end: wallFrom(base + first + size) });
  };
  const minuteAt = (x: number) => {
    const box = track.current!.getBoundingClientRect();
    return Math.max(0, Math.min(DAY_MINUTES, ((x - box.left) / box.width) * DAY_MINUTES));
  };
  const snap = (minutes: number) => Math.round(minutes / step) * step;

  const begin = (event: PointerEvent, mode: "new" | "move" | "start" | "end") => {
    if (event.button !== 0) return;
    event.stopPropagation();
    const at = minuteAt(event.clientX);
    const first = from ?? 0;
    const last = to ?? 0;
    trackPointer(event.nativeEvent, {
      threshold: 3,
      onMove: ({ x }) => {
        const here = minuteAt(x);
        if (mode === "new") set(snap(Math.min(at, here)), snap(Math.max(at, here)));
        else if (mode === "move") set(snap(first + here - at), snap(first + here - at) + last - first);
        else if (mode === "start") set(Math.min(snap(here), last - step), last);
        else set(first, Math.min(DAY_MINUTES, Math.max(snap(here), first + step)));
      },
      onEnd: (moved) => {
        if (moved || mode !== "new") return;
        const start = Math.floor(at / step) * step;
        set(start, start + (value ? last - first : length));
      },
      onCancel: () => { if (value) setValue(value); },
    });
  };

  const onKeyDown = (event: KeyboardEvent) => {
    if (isComposing(event) || from === null || to === null) return;
    const move = event.key === "ArrowLeft" ? -step : event.key === "ArrowRight" ? step : 0;
    if (move) { event.preventDefault(); if (event.shiftKey) set(from, Math.min(DAY_MINUTES, to + move)); else set(from + move, to + move); }
    if (event.key === "Home") { event.preventDefault(); set(0, to - from); }
    if (event.key === "End") { event.preventDefault(); set(DAY_MINUTES - (to - from), DAY_MINUTES); }
  };

  const summary = value && rows.map(({ place }) => {
    const start = toWall(toInstant(value.start, home), place.zone);
    const end = toWall(toInstant(value.end, home), place.zone);
    const minutes = wallMinutes(end) - wallMinutes(start);
    const hours = place.hours ?? OFFICE_HOURS;
    const good = isWithinHours(hours, weekdayOf(dateOf(start)), minutesOf(timeOf(start)), minutesOf(timeOf(start)) + minutes);
    return { place, start, end, good, comfort: good ? "good" as const : comfortOf(hours, wallMinutes(start)) };
  });
  const nowAt = (now - dayStart) / 60_000;

  if (!places.length) return <p style={props.style} className={cx("du-calendar-empty", props.className)}>{w.addCityFirst}</p>;
  return (
    <div style={props.style} className={cx("du-calendar-planner", props.className)} role="group" aria-label={label}>
      <div className="du-calendar-planner-grid">
        <div className="du-calendar-planner-names">
          {rows.map(({ place, offset }, index) => {
            const picked = summary?.[index];
            return (
              <div key={place.zone} className="du-calendar-planner-name">
                <span className="du-calendar-planner-place"><strong>{place.name ?? zoneCity(w, place.zone)}</strong><span>{place.note ?? offsetLabel(offset)}</span></span>
                {picked && (
                  <span className="du-calendar-planner-time" data-comfort={picked.comfort}>
                    {formatTime(w, timeOf(picked.start), clock)}
                    {dateOf(picked.start) !== date && <span>{relativeDay(w, dateOf(picked.start), date) === w.tomorrow ? w.dayAfter : relativeDay(w, dateOf(picked.start), date) === w.yesterday ? w.dayBefore : formatDate(w, dateOf(picked.start), "short")}</span>}
                  </span>
                )}
                {onRemove && index > 0 && (
                  <IconButton size="sm" icon="close" label={w.remove(place.name ?? zoneCity(w, place.zone))} onClick={() => onRemove(place.zone)} />
                )}
              </div>
            );
          })}
        </div>
        <div className="du-calendar-planner-scroll">
          <div ref={track} className="du-calendar-planner-track" onPointerDown={(event) => begin(event, "new")}>
            {rows.map(({ place, cells }) => (
              <div key={place.zone} className="du-calendar-planner-row" aria-hidden="true">
                {cells.map(({ wall, comfort }, hour) => {
                  const minute = ((wall % DAY_MINUTES) + DAY_MINUTES) % DAY_MINUTES;
                  const midnight = minute < 60;
                  return (
                    <span key={hour} data-comfort={comfort} data-midnight={midnight ? "" : undefined}>
                      {midnight ? <b>{formatDate(w, dateOf(wallFrom(wall)), "short")}</b> : clock === 24 ? Math.floor(minute / 60) : Math.floor(minute / 60) % 12 || 12}
                      {minute % 60 !== 0 && !midnight && <i>:{minute % 60}</i>}
                    </span>
                  );
                })}
              </div>
            ))}
            {nowAt >= 0 && nowAt < DAY_MINUTES && <span className="du-calendar-planner-now" style={{ left: `${(nowAt / DAY_MINUTES) * 100}%` }} aria-hidden="true" />}
            {from !== null && to !== null && to > 0 && from < DAY_MINUTES && (
              <div className="du-calendar-planner-pick" role="slider" tabIndex={0} aria-label={w.chosenSpan} aria-valuemin={0} aria-valuemax={DAY_MINUTES} aria-valuenow={from}
                aria-valuetext={summary?.map(({ place, start, end }) => w.spanIn(place.name ?? zoneCity(w, place.zone), formatTime(w, timeOf(start), clock), formatTime(w, timeOf(end), clock))).join("，")}
                style={{ left: `${(from / DAY_MINUTES) * 100}%`, width: `${((to - from) / DAY_MINUTES) * 100}%` } as CSSProperties}
                onPointerDown={(event) => begin(event, "move")} onKeyDown={onKeyDown}>
                <span data-side="start" onPointerDown={(event) => begin(event, "start")} /><span data-side="end" onPointerDown={(event) => begin(event, "end")} />
              </div>
            )}
          </div>
        </div>
      </div>
      <p className="du-calendar-planner-summary" aria-live="polite">
        {!summary || !value ? w.clickOrDrag : (
          <>
            {formatDuration(w, wallMinutes(value.end) - wallMinutes(value.start))}，
            {summary.every((item) => item.good) ? w.goodForAll
              : `${summary.filter((item) => !item.good).map((item) => `${item.place.name ?? zoneCity(w, item.place.zone)}${item.comfort === "night" ? w.isRest : w.outsideHours}`).join("，")}。`}
          </>
        )}
      </p>
    </div>
  );
}

/** 找出大家都方便的时段，写第一个城市的墙上时间。 */
export function commonTimes(places: readonly PlannerPlace[], from: DateText, days: number, minutes: number, step = 30): Span[] {
  const home = places[0]?.zone;
  if (!home) return [];
  const found: Span[] = [];
  for (let at = wallMinutes(from); at < wallMinutes(addDays(from, days)); at += step) {
    const span = { start: wallFrom(at), end: wallFrom(at + minutes) };
    const instant = toInstant(span.start, home);
    const fits = places.every((place) => {
      const wall = toWall(instant, place.zone);
      const minute = minutesOf(timeOf(wall));
      return isWithinHours(place.hours ?? OFFICE_HOURS, weekdayOf(dateOf(wall)), minute, minute + minutes);
    });
    if (fits) found.push(span);
  }
  return found;
}
