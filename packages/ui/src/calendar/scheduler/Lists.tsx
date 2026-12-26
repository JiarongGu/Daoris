/* 列表视图和全年视图。 */
import { useCalendarWords } from "../words.ts";
import { useMemo } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { Button } from "../../foundation/Button.tsx";
import {
  DAY_MINUTES, datePart, dayNumber, eachDate, formatDate, formatDuration, formatTime, monthOf, monthWeeks, relativeDay, timeOf, wallFrom, weekdayName, weekdayOrder,
  type DateRange, type DateText, type Weekday,
} from "../core/dates.ts";
import { eventTitle, firstDay, lastDay, type Occurrence } from "../core/events.ts";
import { dayNote } from "../core/lunar.ts";
import { spokenEvent, useEventKeys, useScheduleContext } from "./Shared.tsx";
import "../styles/base.css";
import "../styles/schedule.css";

export function Agenda({ range, occurrences, onLoadMore }: { range: DateRange; occurrences: readonly Occurrence[]; onLoadMore?: () => void }) {
  const w = useCalendarWords();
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
              <button type="button" onClick={() => onDay(date)}><strong>{relativeDay(w, date, today) ?? formatDate(w, date, "short")}</strong><span>{formatDate(w, date, "medium")}</span></button>
              {mark && <i data-kind={mark.kind}>{mark.kind === "rest" ? w.off : w.on}</i>}
              {note && note.kind !== "day" && <span>{note.text}</span>}
            </h3>
            {!items.length && <p className="du-calendar-agenda-none">{w.nothingToday}</p>}
            <ul>
              {items.map((item, index) => (
                <li key={item.key}>
                  {index === next && <span className="du-calendar-agenda-now" aria-hidden="true">{w.now}</span>}
                  <AgendaRow occurrence={item} date={date} />
                </li>
              ))}
            </ul>
          </section>
        );
      })}
      {!days.some(({ items }) => items.length) && <p className="du-calendar-empty">{formatDate(w, range.start, "short")}{w.noEventsUntil(formatDate(w, range.end, "short"))}</p>}
      {onLoadMore && <Button size="sm" onClick={onLoadMore} className="du-calendar-agenda-more">{w.next30Days}</Button>}
    </div>
  );
}

function AgendaRow({ occurrence, date }: { occurrence: Occurrence; date: DateText }) {
  const w = useCalendarWords();
  const { clock, nowAt, active, pending, onOpen, renderEvent } = useScheduleContext();
  const onKeyDown = useEventKeys(occurrence);
  const { event, from, to, allDay } = occurrence;
  const base = dayNumber(date) * DAY_MINUTES;
  const start = from >= base ? formatTime(w, timeOf(wallFrom(from)), clock) : w.fromDayBefore;
  const end = to <= base + DAY_MINUTES ? formatTime(w, timeOf(wallFrom(to)), clock) : w.toDayAfter;
  const going = !allDay && from <= nowAt && to > nowAt;
  return (
    <button type="button" className="du-calendar-agenda-row" data-occurrence={occurrence.key} data-hue={event.hue} data-status={event.status} data-past={to <= nowAt ? "" : undefined}
      data-active={active === occurrence.key ? "" : undefined} data-pending={pending.has(event.id) ? "" : undefined} aria-label={spokenEvent(w, occurrence, clock)}
      onClick={() => onOpen(occurrence)} onKeyDown={onKeyDown}>
      <span className="du-calendar-agenda-time">{allDay ? w.allDay : <>{start}<span>{end}</span></>}</span>
      <i aria-hidden="true" />
      {renderEvent?.(occurrence) ?? (
        <span className="du-calendar-agenda-main">
          <span className="du-calendar-event-title">{eventTitle(w, event)}{event.repeat && <Icon name="repeat" size="xs" />}{event.locked && <Icon name="lock" size="xs" />}</span>
          {(event.place || event.people?.length) && <span className="du-calendar-agenda-detail">{[event.place, event.people && w.list(event.people)].filter(Boolean).join("，")}</span>}
        </span>
      )}
      <span className="du-calendar-agenda-length">{going ? w.goingLeft(formatDuration(w, to - nowAt)) : allDay ? "" : formatDuration(w, to - from)}</span>
    </button>
  );
}

export function YearGrid({ year, occurrences, weekStart }: { year: number; occurrences: readonly Occurrence[]; weekStart: Weekday }) {
  const w = useCalendarWords();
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
          <section key={month} aria-label={w.monthShort(index + 1)} data-current={monthOf(today) === month ? "" : undefined}>
            <h3>{w.monthShort(index + 1)}</h3>
            <div className="du-calendar-year-days">
              {weekdayOrder(weekStart).map((weekday) => <span key={weekday} aria-hidden="true">{weekdayName(w, weekday, "narrow")}</span>)}
              {monthWeeks(month, weekStart, false).flat().map((date) => {
                if (monthOf(date) !== month) return <span key={date} />;
                const count = counts.get(dayNumber(date)) ?? 0;
                return (
                  <button key={date} type="button" data-level={Math.min(4, count)} data-today={date === today ? "" : undefined} data-mark={marks.get(date)?.kind}
                    aria-label={`${formatDate(w, date, "full")}，${count ? w.eventCount(count) : w.noEvents}`} title={count ? w.items(count) : undefined} onClick={() => onDay(date)}>{datePart(date).day}</button>
                );
              })}
            </div>
          </section>
        );
      })}
    </div>
  );
}
