/* 列表视图和全年视图。 */
import { useMemo } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { Button } from "../../foundation/button.tsx";
import {
  DAY_MINUTES, datePart, dayNumber, eachDate, formatDate, formatDuration, formatTime, monthOf, monthWeeks, relativeDay, timeOf, wallFrom, weekdayName, weekdayOrder,
  type DateRange, type DateText, type Weekday,
} from "../core/dates.ts";
import { eventTitle, firstDay, lastDay, type Occurrence } from "../core/events.ts";
import { dayNote } from "../core/lunar.ts";
import { spokenEvent, useEventKeys, useScheduleContext } from "./shared.tsx";
import "../styles/base.css";
import "../styles/schedule.css";

export function Agenda({ range, occurrences, onMore }: { range: DateRange; occurrences: readonly Occurrence[]; onMore?: () => void }) {
  const { today, lunar, marks, nowAt, onDay } = useScheduleContext();
  const days = useMemo(() => eachDate(range).map((date) => {
    const day = dayNumber(date);
    return { date, items: occurrences.filter((item) => firstDay(item) <= day && lastDay(item) >= day) };
  }).filter(({ date, items }) => items.length || date === today), [range.start, range.end, occurrences, today]);
  return (
    <div className="du-calendar-agenda">
      {days.map(({ date, items }) => {
        const next = date === today ? items.findIndex((item) => !item.allDay && item.from > nowAt) : -1;
        const mark = marks.get(date);
        const note = lunar ? dayNote(date) : null;
        return (
          <section key={date} className="du-calendar-agenda-day" data-today={date === today ? "" : undefined}>
            <h3>
              <button type="button" onClick={() => onDay(date)}><strong>{relativeDay(date, today) ?? formatDate(date, "short")}</strong><span>{formatDate(date, "medium")}</span></button>
              {mark && <i data-kind={mark.kind}>{mark.kind === "rest" ? "休" : "班"}</i>}
              {note && note.kind !== "day" && <span>{note.text}</span>}
            </h3>
            {!items.length && <p className="du-calendar-agenda-none">今天没有安排。</p>}
            <ul>
              {items.map((item, index) => (
                <li key={item.key}>
                  {index === next && <span className="du-calendar-agenda-now" aria-hidden="true">现在</span>}
                  <AgendaRow occurrence={item} date={date} />
                </li>
              ))}
            </ul>
          </section>
        );
      })}
      {!days.some(({ items }) => items.length) && <p className="du-calendar-empty">{formatDate(range.start, "short")}到{formatDate(range.end, "short")}没有日程。</p>}
      {onMore && <Button size="sm" onClick={onMore} className="du-calendar-agenda-more">再看后面三十天</Button>}
    </div>
  );
}

function AgendaRow({ occurrence, date }: { occurrence: Occurrence; date: DateText }) {
  const { clock, nowAt, active, pending, onOpen, renderEvent } = useScheduleContext();
  const onKeyDown = useEventKeys(occurrence);
  const { event, from, to, allDay } = occurrence;
  const base = dayNumber(date) * DAY_MINUTES;
  const start = from >= base ? formatTime(timeOf(wallFrom(from)), clock) : "接前一天";
  const end = to <= base + DAY_MINUTES ? formatTime(timeOf(wallFrom(to)), clock) : "到第二天";
  const going = !allDay && from <= nowAt && to > nowAt;
  return (
    <button type="button" className="du-calendar-agenda-row" data-occurrence={occurrence.key} data-hue={event.hue} data-status={event.status} data-past={to <= nowAt ? "" : undefined}
      data-active={active === occurrence.key ? "" : undefined} data-pending={pending.has(event.id) ? "" : undefined} aria-label={spokenEvent(occurrence, clock)}
      onClick={() => onOpen(occurrence)} onKeyDown={onKeyDown}>
      <span className="du-calendar-agenda-time">{allDay ? "全天" : <>{start}<span>{end}</span></>}</span>
      <i aria-hidden="true" />
      {renderEvent?.(occurrence) ?? (
        <span className="du-calendar-agenda-main">
          <span className="du-calendar-event-title">{eventTitle(event)}{event.repeat && <Icon name="repeat" size="xs" />}{event.locked && <Icon name="lock" size="xs" />}</span>
          {(event.place || event.people?.length) && <span className="du-calendar-agenda-detail">{[event.place, event.people?.join("、")].filter(Boolean).join("，")}</span>}
        </span>
      )}
      <span className="du-calendar-agenda-length">{going ? `进行中，还剩 ${formatDuration(to - nowAt)}` : allDay ? "" : formatDuration(to - from)}</span>
    </button>
  );
}

export function YearGrid({ year, occurrences, weekStart }: { year: number; occurrences: readonly Occurrence[]; weekStart: Weekday }) {
  const { today, marks, onDay } = useScheduleContext();
  const counts = useMemo(() => {
    const map = new Map<number, number>();
    for (const item of occurrences) for (let day = firstDay(item); day <= lastDay(item); day += 1) map.set(day, (map.get(day) ?? 0) + 1);
    return map;
  }, [occurrences]);
  return (
    <div className="du-calendar-year">
      {Array.from({ length: 12 }, (_, index) => {
        const month = `${year}-${String(index + 1).padStart(2, "0")}`;
        return (
          <section key={month} aria-label={`${index + 1}月`} data-current={monthOf(today) === month ? "" : undefined}>
            <h3>{index + 1}月</h3>
            <div className="du-calendar-year-days">
              {weekdayOrder(weekStart).map((weekday) => <span key={weekday} aria-hidden="true">{weekdayName(weekday, "narrow")}</span>)}
              {monthWeeks(month, weekStart, false).flat().map((date) => {
                if (monthOf(date) !== month) return <span key={date} />;
                const count = counts.get(dayNumber(date)) ?? 0;
                return (
                  <button key={date} type="button" data-level={Math.min(4, count)} data-today={date === today ? "" : undefined} data-mark={marks.get(date)?.kind}
                    aria-label={`${formatDate(date, "full")}，${count ? `${count} 项日程` : "没有日程"}`} title={count ? `${count} 项` : undefined} onClick={() => onDay(date)}>{datePart(date).day}</button>
                );
              })}
            </div>
          </section>
        );
      })}
    </div>
  );
}
