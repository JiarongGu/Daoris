/*
  日程的数据与变更。都是纯函数：界面给出一条变更，applyScheduleChange 算出新的列表。
  使用者可以直接用它，也可以把变更发给自己的服务。
*/
import { type CalendarWords } from "../words.ts";
import {
  addDays, addMinutes, DAY_MINUTES, dateOf, dayNumber, diffDays, fromDayNumber, timeOf, wallFrom, wallMinutes,
  type DateText, type DateTimeText,
} from "./dates.ts";
import { newId } from "../../foundation/utils.ts";
import { occurrences, rebaseRecurrence, type Recurrence } from "./recurrence.ts";
import { convertWall } from "./zones.ts";

/** 对应共享变量 --du-hue-1 到 --du-hue-8。 */
export type EventHue = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8;
export type EventStatus = "confirmed" | "tentative" | "cancelled" | "done";

export type CalendarEvent = {
  id: string;
  title: string;
  /** 有时刻的写 DateTimeText；全天的写 DateText */
  start: DateTimeText | DateText;
  /** 有时刻的不包含这一刻；全天的包含这一天 */
  end: DateTimeText | DateText;
  allDay?: boolean;
  /** start 和 end 是哪个时区的墙上时间。不写就跟着看的人走，在哪都是九点 */
  zone?: string;
  repeat?: Recurrence;
  /** 从哪个周期日程里单独拆出来的 */
  series?: string;
  hue?: EventHue;
  status?: EventStatus;
  place?: string;
  note?: string;
  link?: string;
  people?: string[];
  /** 所在的资源：会议室、人、设备 */
  resource?: string;
  /** 提前多少分钟提醒 */
  reminders?: number[];
  /** 不能移动和修改 */
  locked?: boolean;
  /** 不占用时间，不参与冲突判断 */
  free?: boolean;
};

/** 日程落在屏幕上的一次。from 和 to 是显示时区的墙上分钟序号。 */
export type Occurrence = {
  key: string;
  event: CalendarEvent;
  /** 周期日程里是哪一天那次（按日程自己的时区），不重复的是 null */
  at: DateText | null;
  allDay: boolean;
  from: number;
  to: number;
};

export type ChangeScope = "one" | "following" | "all";

export type ScheduleChange =
  | { kind: "create"; event: CalendarEvent }
  /** event 里的起止是这一次改过之后的起止，不是整个周期的第一次 */
  | { kind: "update"; scope: ChangeScope; at: DateText | null; before: CalendarEvent; event: CalendarEvent }
  | { kind: "remove"; scope: ChangeScope; at: DateText | null; before: CalendarEvent };

/** 周期日程某一次自己的起止。 */
export function occurrenceEvent(occurrence: Pick<Occurrence, "event" | "at">): CalendarEvent {
  const { event, at } = occurrence;
  if (!at || at === dateOf(event.start)) return event;
  const shift = diffDays(dateOf(event.start), at);
  if (event.allDay) return { ...event, start: addDays(event.start, shift), end: addDays(event.end, shift) };
  return {
    ...event,
    start: addMinutes(event.start, shift * DAY_MINUTES),
    end: addMinutes(event.end, shift * DAY_MINUTES),
  };
}

export type ExpandOptions = { from: DateText; to: DateText; zone: string };

/** 把日程展开成某段日期里要画的每一次。 */
export function expandEvents(events: readonly CalendarEvent[], { from, to, zone }: ExpandOptions): Occurrence[] {
  const first = dayNumber(from) * DAY_MINUTES;
  const last = (dayNumber(to) + 1) * DAY_MINUTES;
  const found: Occurrence[] = [];
  const place = (event: CalendarEvent, at: DateText | null) => {
    const own = occurrenceEvent({ event, at });
    let start: number;
    let end: number;
    if (event.allDay) {
      start = dayNumber(dateOf(own.start)) * DAY_MINUTES;
      end = (dayNumber(dateOf(own.end)) + 1) * DAY_MINUTES;
    } else {
      start = wallMinutes(event.zone ? convertWall(own.start, event.zone, zone) : own.start);
      end = wallMinutes(event.zone ? convertWall(own.end, event.zone, zone) : own.end);
    }
    // 拨慢时钟的那一小时里，结束的墙上时间可能不晚于开始，仍要画得出来。
    end = Math.max(end, start + 1);
    if (end <= first || start >= last) return;
    found.push({ key: at ? `${event.id}@${at}` : event.id, event, at, allDay: !!event.allDay, from: start, to: end });
  };
  for (const event of events) {
    if (!event.repeat) { place(event, null); continue; }
    const start = dateOf(event.start);
    const length = Math.max(0, diffDays(start, dateOf(event.end)));
    // 换时区最多差一天多，前后各多取两天，再由 place 筛掉。
    for (const at of occurrences(event.repeat, start, { from: addDays(from, -length - 2), to: addDays(to, 2) })) place(event, at);
  }
  return found.sort(compareOccurrences);
}

export function compareOccurrences(a: Occurrence, b: Occurrence): number {
  return a.from - b.from || Number(b.allDay) - Number(a.allDay) || b.to - a.to || a.event.title.localeCompare(b.event.title, "zh");
}

/** 占了整天的地方来画：全天，或者长达一天以上。 */
export const isBanner = (occurrence: Occurrence) => occurrence.allDay || occurrence.to - occurrence.from >= DAY_MINUTES;

export const firstDay = (occurrence: Occurrence) => Math.floor(occurrence.from / DAY_MINUTES);
export const lastDay = (occurrence: Occurrence) => Math.floor((occurrence.to - 1) / DAY_MINUTES);

/** 把屏幕上移动后的位置换算回日程自己的时区。 */
export function moveOccurrence(occurrence: Occurrence, from: number, to: number, allDay: boolean, zone: string): CalendarEvent {
  const { event } = occurrence;
  if (allDay) {
    const first = Math.floor(from / DAY_MINUTES);
    return { ...event, allDay: true, start: fromDayNumber(first), end: fromDayNumber(Math.max(first, Math.ceil(to / DAY_MINUTES) - 1)) };
  }
  const start = wallFrom(from);
  const end = wallFrom(to);
  return {
    ...event, allDay: false,
    start: event.zone ? convertWall(start, zone, event.zone) : start,
    end: event.zone ? convertWall(end, zone, event.zone) : end,
  };
}

function startsAt(date: DateText, event: CalendarEvent, from: CalendarEvent): CalendarEvent {
  if (from.allDay) return { ...event, start: date, end: addDays(date, diffDays(from.start, from.end)) };
  const start = `${date}T${timeOf(from.start)}`;
  return { ...event, start, end: addMinutes(start, wallMinutes(from.end) - wallMinutes(from.start)) };
}

export function applyScheduleChange(events: readonly CalendarEvent[], change: ScheduleChange): CalendarEvent[] {
  if (change.kind === "create") return [...events, change.event];
  const { before, at } = change;
  const series = events.find((event) => event.id === before.id);
  if (!series) return [...events];
  // 从第一次开始的“这次及以后”就是全部。
  const scope = !at || !series.repeat ? "all" : change.scope === "following" && at <= dateOf(series.start) ? "all" : change.scope;
  const replace = (next: CalendarEvent | null, ...added: CalendarEvent[]) =>
    [...events.flatMap((event) => (event.id !== series.id ? [event] : next ? [next] : [])), ...added];
  const repeat = series.repeat!;

  if (change.kind === "remove") {
    if (scope === "all") return replace(null);
    if (scope === "one") return replace({ ...series, repeat: { ...repeat, except: [...(repeat.except ?? []), at!] } });
    return replace({ ...series, repeat: { ...repeat, end: { kind: "until", date: addDays(at!, -1) } } });
  }

  const { event } = change;
  if (scope === "one") {
    return replace(
      { ...series, repeat: { ...repeat, except: [...(repeat.except ?? []), at!] } },
      { ...event, id: `${series.id}@${at}`, series: series.series ?? series.id, repeat: undefined },
    );
  }
  const moved = dateOf(event.start);
  if (scope === "following") {
    let next = event.repeat;
    if (next && at) {
      next = rebaseRecurrence(next, at, moved);
      if (next.end?.kind === "count" && repeat.end?.kind === "count" && next.end.count === repeat.end.count) {
        const passed = occurrences({ ...repeat, except: undefined }, dateOf(series.start), { to: addDays(at, -1) }).length;
        next = { ...next, end: { kind: "count", count: Math.max(1, next.end.count - passed) } };
      }
    }
    return replace(
      { ...series, repeat: { ...repeat, end: { kind: "until", date: addDays(at!, -1) } } },
      { ...event, id: `${series.id}@${at}+`, series: series.series ?? series.id, repeat: next },
    );
  }
  if (!at) return replace(event);
  // 改全部：整个周期跟着这一次挪动同样的天数，时刻和长度取改过之后的。
  const start = addDays(dateOf(series.start), diffDays(at, moved));
  const next = startsAt(start, event, event);
  return replace({ ...next, repeat: event.repeat && rebaseRecurrence(event.repeat, at, moved) });
}

/** 与这段时间冲突的日程。不占用时间的和已取消的不算。 */
export function conflictsWith(occurrences: readonly Occurrence[], from: number, to: number, ignore?: string, resource?: string): Occurrence[] {
  return occurrences.filter((item) => !item.allDay && !item.event.free && item.event.status !== "cancelled"
    && item.event.id !== ignore && (resource === undefined || item.event.resource === resource)
    && item.from < to && item.to > from);
}

/** 输入了一半的标题也要能看：没写标题时统一叫法。 */
export const eventTitle = (w: CalendarWords, event: Pick<CalendarEvent, "title">): string => event.title.trim() || w.noTitle;

export const newEventId = (): string => newId("event");
