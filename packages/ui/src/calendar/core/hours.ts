/* 每周可用时间，以及在其中找空档。 */
import { type CalendarWords } from "../words.ts";
import {
  DAY_MINUTES, dayNumber, eachDate, minutesOf, timeFrom, wallFrom, wallMinutes,
  weekdayName, weekdayOf, weekdayOrder, type DateText, type DateTimeText, type TimeRange, type Weekday,
} from "./dates.ts";

/** 没写的那天就是不可用。 */
export type WeekHours = Partial<Record<Weekday, TimeRange[]>>;

export const OFFICE_HOURS: WeekHours = {
  1: [{ start: "09:00", end: "18:00" }], 2: [{ start: "09:00", end: "18:00" }], 3: [{ start: "09:00", end: "18:00" }],
  4: [{ start: "09:00", end: "18:00" }], 5: [{ start: "09:00", end: "18:00" }],
};

/** 排好先后，把重叠和相接的合成一段，丢掉空的。 */
export function mergeTimeRanges(ranges: TimeRange[]): TimeRange[] {
  const sorted = ranges.map((range) => [minutesOf(range.start), minutesOf(range.end)] as [number, number])
    .filter(([start, end]) => end > start).sort((a, b) => a[0] - b[0]);
  const merged: [number, number][] = [];
  for (const [start, end] of sorted) {
    const last = merged[merged.length - 1];
    if (last && start <= last[1]) last[1] = Math.max(last[1], end);
    else merged.push([start, end]);
  }
  return merged.map(([start, end]) => ({ start: timeFrom(start), end: timeFrom(end) }));
}

/** 在一天里加上或挖掉一段。 */
export function paintTimeRange(ranges: TimeRange[], range: TimeRange, available: boolean): TimeRange[] {
  if (available) return mergeTimeRanges([...ranges, range]);
  const from = minutesOf(range.start);
  const to = minutesOf(range.end);
  return mergeTimeRanges(ranges.flatMap((item) => {
    const start = minutesOf(item.start);
    const end = minutesOf(item.end);
    if (end <= from || start >= to) return [item];
    return [
      { start: timeFrom(start), end: timeFrom(Math.max(start, from)) },
      { start: timeFrom(Math.min(end, to)), end: timeFrom(end) },
    ];
  }));
}

export function isWithinHours(hours: WeekHours, weekday: Weekday, from: number, to: number): boolean {
  return mergeTimeRanges(hours[weekday] ?? []).some((range) => minutesOf(range.start) <= from && minutesOf(range.end) >= to);
}

export function weekMinutes(hours: WeekHours): number {
  return weekdayOrder(1).reduce<number>((total, weekday) => total + mergeTimeRanges(hours[weekday] ?? [])
    .reduce((sum, range) => sum + minutesOf(range.end) - minutesOf(range.start), 0), 0);
}

/** “周一至周五 09:00–18:00；周六 10:00–12:00”。时间相同的连续几天合在一起。 */
export function describeHours(w: CalendarWords, hours: WeekHours): string {
  const groups: { from: Weekday; to: Weekday; text: string }[] = [];
  let previous: Weekday | null = null;
  for (const weekday of weekdayOrder(1)) {
    const text = w.list(mergeTimeRanges(hours[weekday] ?? []).map((range) => `${range.start}–${range.end}`));
    if (!text) { previous = null; continue; }
    const last = groups[groups.length - 1];
    if (last && previous === last.to && last.text === text) last.to = weekday;
    else groups.push({ from: weekday, to: weekday, text });
    previous = weekday;
  }
  if (!groups.length) return w.noHours;
  return groups.map(({ from, to, text }) =>
    `${from === to ? weekdayName(w, from) : w.fromTo(weekdayName(w, from), weekdayName(w, to))} ${text}`).join(w.between);
}

/** “每周 45 小时 30 分钟”。按小时累计，不折成天。 */
export function describeWeekTotal(w: CalendarWords, hours: WeekHours): string {
  const total = weekMinutes(hours);
  if (!total) return w.noHours;
  const rest = total % 60;
  return w.perWeek(Math.floor(total / 60), rest ? w.andMinutes(rest) : "");
}

/** 不包含 end 那一刻的一段墙上时间。 */
export type Span = { start: DateTimeText; end: DateTimeText };

export type FindSlotsOptions = {
  from: DateText;
  to: DateText;
  hours: WeekHours;
  /** 已经占用的时间，须与 hours 在同一个时区 */
  busy?: Span[];
  /** 每个空档多长 */
  minutes: number;
  /** 起点对齐到多少分钟，默认 30 */
  step?: number;
  /** 占用的前后各留多久 */
  before?: number;
  after?: number;
  /** 早于这一刻的不要 */
  notBefore?: DateTimeText;
  limit?: number;
};

export function findSlots(options: FindSlotsOptions): Span[] {
  const { hours, minutes, step = 30, before = 0, after = 0, limit = 500 } = options;
  if (minutes <= 0 || step <= 0) return [];
  const floor = options.notBefore ? wallMinutes(options.notBefore) : -Infinity;
  const busy = (options.busy ?? []).map((span) => [wallMinutes(span.start) - before, wallMinutes(span.end) + after] as const);
  const found: Span[] = [];
  for (const date of eachDate({ start: options.from, end: options.to })) {
    const base = dayNumber(date) * DAY_MINUTES;
    for (const range of mergeTimeRanges(hours[weekdayOf(date)] ?? [])) {
      const close = minutesOf(range.end);
      for (let at = Math.ceil(minutesOf(range.start) / step) * step; at + minutes <= close; at += step) {
        const start = base + at;
        const end = start + minutes;
        if (start < floor || busy.some(([from, to]) => start < to && end > from)) continue;
        found.push({ start: wallFrom(start), end: wallFrom(end) });
        if (found.length >= limit) return found;
      }
    }
  }
  return found;
}
