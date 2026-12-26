/* 几种日程视图共用的约定：上下文、日程块、时间的写法。 */
import { useCalendarWords, type CalendarWords } from "../words.ts";
import { createContext, useContext, type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { DAY_MINUTES, dateOf, dayNumber, formatDate, formatRange, formatTime, fromDayNumber, timeOf, wallFrom, type Clock, type DateText } from "../core/dates.ts";
import { eventTitle, isBanner, type EventHue, type Occurrence } from "../core/events.ts";
import type { WeekHours } from "../core/hours.ts";
import type { DayMark } from "../core/lunar.ts";
import { isComposing } from "../parts/hooks.ts";
import "../styles/base.css";
import "../styles/schedule.css";

export type Resource = { id: string; name: string; note?: string; hue?: EventHue };

/** 还没存下来的一段：正在拖的，或者编辑框打开时占着的位置。 */
export type Draft = { from: number; to: number; allDay: boolean; resource?: string; hue?: EventHue; title?: string };

export type ScheduleContextValue = {
  zone: string;
  clock: Clock;
  today: DateText;
  /** 现在，显示时区的墙上分钟序号 */
  nowAt: number;
  step: number;
  readOnly: boolean;
  lunar: boolean;
  marks: ReadonlyMap<DateText, DayMark>;
  hours?: WeekHours;
  active: string | null;
  pending: ReadonlySet<string>;
  draft: Draft | null;
  renderEvent?: (occurrence: Occurrence) => ReactNode;
  onOpen: (occurrence: Occurrence) => void;
  onCreate: (draft: Draft) => void;
  onMove: (occurrence: Occurrence, target: Draft) => void;
  onCopy: (occurrence: Occurrence, target: Draft) => void;
  onRemove: (occurrence: Occurrence) => void;
  onDay: (date: DateText) => void;
  say: (text: string) => void;
};

export const ScheduleContext = createContext<ScheduleContextValue | null>(null);

export function useScheduleContext(): ScheduleContextValue {
  const value = useContext(ScheduleContext);
  if (!value) throw new Error("A schedule view needs a Scheduler around it");
  return value;
}

export const dayAt = (minutes: number): DateText => fromDayNumber(Math.floor(minutes / DAY_MINUTES));
export const canMove = (occurrence: Occurrence, readOnly: boolean) => !readOnly && !occurrence.event.locked;

/** 12月22日 周二 09:00 – 10:00；全天的只写日子；跨天的两头都写。 */
export function spanText(w: CalendarWords, span: { from: number; to: number; allDay: boolean }, clock: Clock = 24): string {
  const start = wallFrom(span.from);
  const end = wallFrom(span.to);
  if (span.allDay) {
    const last = dayAt(span.to - 1);
    return dateOf(start) === last ? w.allDayOf(formatDate(w, last, "medium")) : w.allDayOf(formatRange(w, { start: dateOf(start), end: last }));
  }
  const same = dateOf(start) === dateOf(end) || (timeOf(end) === "00:00" && span.to - span.from <= DAY_MINUTES);
  return `${formatDate(w, dateOf(start), "medium")} ${formatTime(w, timeOf(start), clock)} – ${same ? "" : `${formatDate(w, dateOf(end), "medium")} `}${formatTime(w, timeOf(end), clock)}`;
}

const STATUS_WORDS = (w: CalendarWords) => ({ confirmed: "", tentative: w.tentative, cancelled: w.cancelled, done: w.done } as const);

export function spokenEvent(w: CalendarWords, occurrence: Occurrence, clock: Clock): string {
  const { event } = occurrence;
  return [
    eventTitle(w, event), spanText(w, occurrence, clock), event.place, STATUS_WORDS(w)[event.status ?? "confirmed"], event.repeat && w.repeat, event.locked && w.cannotEdit,
  ].filter(Boolean).join("，");
}

/** 所有视图里的日程都用同一组按键：回车看详情，Alt 加方向键移动，再加 Shift 改结束，Delete 删除，方向键换到前后一个。 */
export function useEventKeys(occurrence: Occurrence) {
  const w = useCalendarWords();
  const context = useScheduleContext();
  const { step, readOnly, clock } = context;
  return (event: KeyboardEvent<HTMLElement>) => {
    if (isComposing(event) || event.ctrlKey || event.metaKey) return;
    const arrows: Record<string, [number, number]> = { ArrowUp: [0, -1], ArrowDown: [0, 1], ArrowLeft: [-1, 0], ArrowRight: [1, 0] };
    const arrow = arrows[event.key];
    if (arrow && event.altKey) {
      event.preventDefault();
      event.stopPropagation();
      if (!canMove(occurrence, readOnly)) { context.say(w.cannotMove); return; }
      const [days, steps] = arrow;
      const shift = isBanner(occurrence) ? (days || steps) * DAY_MINUTES : days * DAY_MINUTES + steps * step;
      const target: Draft = { from: occurrence.from, to: occurrence.to + shift, allDay: occurrence.allDay, resource: occurrence.event.resource };
      if (!event.shiftKey) target.from += shift;
      if (target.to - target.from < (occurrence.allDay ? DAY_MINUTES : step)) return;
      context.onMove(occurrence, target);
      context.say(`${eventTitle(w, occurrence.event)}，${spanText(w, target, clock)}`);
      return;
    }
    if (event.altKey) return;
    if ((event.key === "Delete" || event.key === "Backspace") && canMove(occurrence, readOnly)) {
      event.preventDefault();
      context.onRemove(occurrence);
    }
    if (arrow) {
      event.preventDefault();
      event.stopPropagation();
      const nodes = [...(event.currentTarget.closest("[data-schedule]")?.querySelectorAll<HTMLElement>("[data-occurrence]") ?? [])];
      nodes[nodes.indexOf(event.currentTarget) + (arrow[0] || arrow[1])]?.focus();
    }
  };
}

export type EventButtonProps = {
  occurrence: Occurrence;
  shape: "block" | "bar" | "line";
  className?: string;
  style?: CSSProperties;
  dragging?: boolean;
  /** 前面或后面被裁掉了 */
  before?: boolean;
  after?: boolean;
  size?: "tiny" | "short" | "tall";
  onPress?: (event: PointerEvent<HTMLElement>) => void;
  onResize?: (event: PointerEvent<HTMLElement>, side: "start" | "end") => void;
};

/** 日程在画面上的样子。按下由外面的视图接手，好区分点一下和拖动。 */
export function EventButton({ occurrence, shape, className = "", style, dragging, before, after, size = "tall", onPress, onResize }: EventButtonProps) {
  const w = useCalendarWords();
  const context = useScheduleContext();
  const { clock, active, pending, nowAt, readOnly, renderEvent } = context;
  const onKeyDown = useEventKeys(occurrence);
  const { event } = occurrence;
  const movable = canMove(occurrence, readOnly);
  const time = occurrence.allDay ? "" : formatTime(w, timeOf(wallFrom(occurrence.from)), clock);
  const until = occurrence.allDay ? "" : formatTime(w, timeOf(wallFrom(occurrence.to)), clock);
  return (
    <div role="button" tabIndex={0} className={`du-calendar-event ${className}`} style={style} data-occurrence={occurrence.key} data-shape={shape} data-size={size}
      data-hue={event.hue} data-status={event.status} data-free={event.free ? "" : undefined} data-past={occurrence.to <= nowAt ? "" : undefined}
      data-active={active === occurrence.key ? "" : undefined} data-pending={pending.has(event.id) ? "" : undefined} data-dragging={dragging ? "" : undefined}
      data-before={before ? "" : undefined} data-after={after ? "" : undefined} data-movable={movable ? "" : undefined}
      aria-label={spokenEvent(w, occurrence, clock)} aria-haspopup="dialog"
      onPointerDown={(pointer) => { pointer.stopPropagation(); if (pointer.button === 0) onPress?.(pointer); }}
      onClick={(click) => { click.stopPropagation(); if (!onPress) context.onOpen(occurrence); }}
      onKeyDown={(key) => {
        if (key.key === "Enter" || key.key === " ") { key.preventDefault(); context.onOpen(occurrence); return; }
        onKeyDown(key);
      }}>
      {movable && onResize && !before && <span className="du-calendar-event-grip" data-side="start" onPointerDown={(pointer) => { pointer.stopPropagation(); onResize(pointer, "start"); }} />}
      <span className="du-calendar-event-body">
        {renderEvent?.(occurrence) ?? (
          <>
            {shape !== "block" && time && <span className="du-calendar-event-time">{time}</span>}
            <span className="du-calendar-event-title">{eventTitle(w, event)}</span>
            {shape === "block" && size !== "tiny" && <span className="du-calendar-event-time">{size === "short" ? time : `${time} – ${until}`}</span>}
            {shape === "block" && size === "tall" && event.place && <span className="du-calendar-event-place">{event.place}</span>}
          </>
        )}
      </span>
      {(event.repeat || event.locked) && <span className="du-calendar-event-mark"><Icon name={event.locked ? "lock" : "repeat"} size="xs" /></span>}
      {movable && onResize && !after && <span className="du-calendar-event-grip" data-side="end" onPointerDown={(pointer) => { pointer.stopPropagation(); onResize(pointer, "end"); }} />}
    </div>
  );
}

/** 横条占哪几列。没有落在这些列里返回 null。 */
export function columnsOf(span: { from: number; to: number; resource?: string }, columns: readonly { date: DateText; resource?: Resource }[]): { first: number; last: number } | null {
  const start = Math.floor(span.from / DAY_MINUTES);
  const end = Math.floor((span.to - 1) / DAY_MINUTES);
  let first = -1;
  let last = -1;
  columns.forEach((column, index) => {
    const day = dayNumber(column.date);
    if (day < start || day > end || (column.resource && column.resource.id !== span.resource)) return;
    if (first < 0) first = index;
    last = index;
  });
  return first < 0 ? null : { first, last };
}
