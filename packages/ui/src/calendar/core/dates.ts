import { agoTime, dateFormat, relativeFormat } from "../../foundation/format.ts";
import type { CalendarWords } from "../words.ts";
/*
  日期与时刻的基本运算。

  整个目录只用三种文本，都是墙上时间，不带时区：
    DateText      2026-12-22
    TimeText      09:30（区间的结束可以写 24:00）
    DateTimeText  2026-12-22T09:30
  三种文本都可以直接按字符串比较先后，也可以直接存进 JSON。
  需要落到真实时刻时，用 zones.ts 把墙上时间和时区换成毫秒数。
  支持的年份是 1000 到 9999。
*/

export type DateText = string;
export type MonthText = string;
export type TimeText = string;
export type DateTimeText = string;
/** 0 是周日，6 是周六，与 Date.getDay 一致。 */
export type Weekday = 0 | 1 | 2 | 3 | 4 | 5 | 6;
/** 两端都包含。 */
export type DateRange = { start: DateText; end: DateText };
/** 不包含 end 那一刻。 */
export type TimeRange = { start: TimeText; end: TimeText };

const DAY = 86_400_000;
export const DAY_MINUTES = 1440;
export const FIRST_DATE: DateText = "1000-01-01";
export const LAST_DATE: DateText = "9999-12-31";

const pad = (value: number, width = 2) => String(value).padStart(width, "0");

/** 年月日凑不成真实日期时返回 null，不会把 2 月 30 日悄悄变成 3 月 2 日。 */
export function makeDate(year: number, month: number, day: number): DateText | null {
  if (!Number.isInteger(year) || !Number.isInteger(month) || !Number.isInteger(day)) return null;
  if (year < 1000 || year > 9999 || month < 1 || month > 12) return null;
  if (day < 1 || day > daysInMonth(year, month)) return null;
  return `${year}-${pad(month)}-${pad(day)}`;
}

export function isDate(text: unknown): text is DateText {
  if (typeof text !== "string") return false;
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text);
  return !!match && makeDate(Number(match[1]), Number(match[2]), Number(match[3])) !== null;
}

export function datePart(date: DateText): { year: number; month: number; day: number } {
  return { year: Number(date.slice(0, 4)), month: Number(date.slice(5, 7)), day: Number(date.slice(8, 10)) };
}

export function daysInMonth(year: number, month: number): number {
  return new Date(Date.UTC(year, month, 0)).getUTCDate();
}

/** 从 1970-01-01 起的第几天。日期相减、排版都用它。 */
export function dayNumber(date: DateText): number {
  const { year, month, day } = datePart(date);
  return Math.round(Date.UTC(year, month - 1, day) / DAY);
}

export function fromDayNumber(value: number): DateText {
  return new Date(value * DAY).toISOString().slice(0, 10);
}

export function addDays(date: DateText, count: number): DateText {
  return fromDayNumber(dayNumber(date) + count);
}

export function diffDays(from: DateText, to: DateText): number {
  return dayNumber(to) - dayNumber(from);
}

/** 目标月份没有这一天时停在当月最后一天：1 月 31 日加一个月是 2 月 28 日或 29 日。 */
export function addMonths(date: DateText, count: number): DateText {
  const { year, month, day } = datePart(date);
  const index = year * 12 + month - 1 + count;
  const nextYear = Math.floor(index / 12);
  const nextMonth = index - nextYear * 12 + 1;
  return `${pad(nextYear, 4)}-${pad(nextMonth)}-${pad(Math.min(day, daysInMonth(nextYear, nextMonth)))}`;
}

export const monthOf = (date: DateText): MonthText => date.slice(0, 7);
export const firstOfMonth = (month: MonthText): DateText => `${month.slice(0, 7)}-01`;

export function lastOfMonth(month: MonthText): DateText {
  const { year, month: index } = datePart(firstOfMonth(month));
  return `${month.slice(0, 7)}-${pad(daysInMonth(year, index))}`;
}

export function shiftMonth(month: MonthText, count: number): MonthText {
  return monthOf(addMonths(firstOfMonth(month), count));
}

export function diffMonths(from: MonthText, to: MonthText): number {
  const a = datePart(firstOfMonth(from));
  const b = datePart(firstOfMonth(to));
  return (b.year - a.year) * 12 + b.month - a.month;
}

export function weekdayOf(date: DateText): Weekday {
  return ((((dayNumber(date) + 4) % 7) + 7) % 7) as Weekday;
}

export function isWeekend(date: DateText): boolean {
  const weekday = weekdayOf(date);
  return weekday === 0 || weekday === 6;
}

export function startOfWeek(date: DateText, weekStart: Weekday = 1): DateText {
  return addDays(date, -((weekdayOf(date) - weekStart + 7) % 7));
}

export function weekDates(date: DateText, weekStart: Weekday = 1): DateText[] {
  const first = dayNumber(startOfWeek(date, weekStart));
  return Array.from({ length: 7 }, (_, index) => fromDayNumber(first + index));
}

/** 从 weekStart 开始排好的七个星期。 */
export function weekdayOrder(weekStart: Weekday = 1): Weekday[] {
  return Array.from({ length: 7 }, (_, index) => ((weekStart + index) % 7) as Weekday);
}

/** 一个月铺成整周。fixed 为真时总是六行，翻月时高度不变。 */
export function monthWeeks(month: MonthText, weekStart: Weekday = 1, fixed = true): DateText[][] {
  const first = dayNumber(startOfWeek(firstOfMonth(month), weekStart));
  const rows = fixed ? 6 : Math.ceil((dayNumber(lastOfMonth(month)) - first + 1) / 7);
  return Array.from({ length: rows }, (_, row) =>
    Array.from({ length: 7 }, (_, column) => fromDayNumber(first + row * 7 + column)));
}

/** ISO 8601 周次：周一开始，含当年第一个周四的那周是第 1 周。 */
export function isoWeek(date: DateText): { year: number; week: number } {
  const thursday = addDays(startOfWeek(date, 1), 3);
  const year = datePart(thursday).year;
  return { year, week: Math.floor(diffDays(`${year}-01-01`, thursday) / 7) + 1 };
}

export function clampDate(date: DateText, min?: DateText, max?: DateText): DateText {
  if (min && date < min) return min;
  if (max && date > max) return max;
  return date;
}

export function orderRange(a: DateText, b: DateText): DateRange {
  return a <= b ? { start: a, end: b } : { start: b, end: a };
}

export function eachDate(range: DateRange): DateText[] {
  const first = dayNumber(range.start);
  const count = Math.max(0, dayNumber(range.end) - first + 1);
  return Array.from({ length: count }, (_, index) => fromDayNumber(first + index));
}

/* ---------- 时刻 ---------- */

export function isTime(text: unknown): text is TimeText {
  return typeof text === "string" && (/^([01]\d|2[0-3]):[0-5]\d$/.test(text) || text === "24:00");
}

export function minutesOf(time: TimeText): number {
  return Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5));
}

/** 0 到 1440 之间的分钟数。1440 写成 24:00，只用作结束。 */
export function timeFrom(minutes: number): TimeText {
  const value = Math.max(0, Math.min(DAY_MINUTES, Math.round(minutes)));
  return `${pad(Math.floor(value / 60))}:${pad(value % 60)}`;
}

/* ---------- 日期加时刻 ---------- */

export function isDateTime(text: unknown): text is DateTimeText {
  return typeof text === "string" && text.length === 16 && text[10] === "T"
    && isDate(text.slice(0, 10)) && /^([01]\d|2[0-3]):[0-5]\d$/.test(text.slice(11));
}

export const dateOf = (text: DateText | DateTimeText): DateText => text.slice(0, 10);
export const timeOf = (text: DateTimeText): TimeText => text.slice(11, 16) || "00:00";

/** 24:00 会落到第二天的 00:00。 */
export function joinDateTime(date: DateText, time: TimeText): DateTimeText {
  return wallFrom(dayNumber(date) * DAY_MINUTES + minutesOf(time));
}

/** 墙上时间的分钟序号，只用来相减和排版，不是真实时刻。 */
export function wallMinutes(text: DateText | DateTimeText): number {
  return dayNumber(dateOf(text)) * DAY_MINUTES + (text.length > 10 ? minutesOf(timeOf(text)) : 0);
}

export function wallFrom(minutes: number): DateTimeText {
  const day = Math.floor(minutes / DAY_MINUTES);
  return `${fromDayNumber(day)}T${timeFrom(minutes - day * DAY_MINUTES)}`;
}

export function addMinutes(text: DateTimeText, count: number): DateTimeText {
  return wallFrom(wallMinutes(text) + count);
}

/* ---------- 说出来 ---------- */

const write = (w: { locale: string }, date: DateText, options: Intl.DateTimeFormatOptions) => dateFormat(w.locale, { timeZone: "UTC", ...options }).format(dayNumber(date) * DAY);
const isChinese = (w: { locale: string }) => w.locale.toLowerCase().startsWith("zh");

/** 1970-01-04 是周日。 */
export const weekdayName = (w: CalendarWords, weekday: Weekday, style: "narrow" | "short" | "long" = "short"): string => write(w, fromDayNumber(3 + weekday), { weekday: style });

export type DateStyle = "full" | "long" | "medium" | "short" | "numeric";

/**
 * full 2026年12月22日 星期二；long 2026年12月22日；medium 12月22日 周二；
 * short 12月22日；numeric 2026/12/22。
 */
export function formatDate(w: CalendarWords, date: DateText, style: DateStyle = "long"): string {
  if (style === "numeric") return date.replaceAll("-", "/");
  const own: Intl.DateTimeFormatOptions = style === "full" || style === "long" ? { year: "numeric", month: "long", day: "numeric" } : { month: "short", day: "numeric" };
  const weekday = style === "full" ? "long" : style === "medium" ? "short" : undefined;
  if (!weekday) return write(w, date, own);
  return isChinese(w) ? `${write(w, date, own)} ${write(w, date, { weekday })}` : write(w, date, { ...own, weekday });
}

export const formatMonth = (w: CalendarWords, month: MonthText): string => write(w, firstOfMonth(month), { year: "numeric", month: "long" });

/** 相同的年、月只说一次。 */
export function formatRange(w: CalendarWords, range: DateRange): string {
  if (range.start === range.end) return formatDate(w, range.start);
  if (!isChinese(w)) return dateFormat(w.locale, { timeZone: "UTC", year: "numeric", month: "short", day: "numeric" }).formatRange(dayNumber(range.start) * DAY, dayNumber(range.end) * DAY);
  const a = datePart(range.start), b = datePart(range.end);
  return `${formatDate(w, range.start)} – ${a.year !== b.year ? formatDate(w, range.end) : a.month !== b.month ? formatDate(w, range.end, "short") : write(w, range.end, { day: "numeric" })}`;
}

export type Clock = 24 | 12;

export function formatTime(w: CalendarWords, time: TimeText, clock: Clock = 24): string {
  if (clock === 24) return time;
  const minutes = minutesOf(time) % DAY_MINUTES;
  const hour = Math.floor(minutes / 60);
  return w.clock12(`${hour % 12 === 0 ? 12 : hour % 12}:${pad(minutes % 60)}`, hour >= 12);
}

export function formatDateTime(w: CalendarWords, text: DateTimeText, style: DateStyle = "medium", clock: Clock = 24): string {
  return `${formatDate(w, dateOf(text), style)} ${formatTime(w, timeOf(text), clock)}`;
}

/** 把分钟数说成“1 小时 30 分钟”。 */
export function formatDuration(w: CalendarWords, minutes: number): string {
  const total = Math.max(0, Math.round(minutes));
  const days = Math.floor(total / DAY_MINUTES);
  const hours = Math.floor((total % DAY_MINUTES) / 60);
  const rest = total % 60;
  const words = [days && w.durationDays(days), hours && w.durationHours(hours), rest && w.minutes(rest)].filter(Boolean);
  return words.length ? words.join(" ") : w.noMinutes;
}

/** 前后三天内给出口语说法，再远返回 null。 */
export function relativeDay(w: CalendarWords, date: DateText, today: DateText): string | null {
  const days = diffDays(today, date);
  return Math.abs(days) <= 2 ? relativeFormat(w.locale, { numeric: "auto" }).format(days, "day") : null;
}

/** “3 分钟前”“2 小时后”，再远写日期。 */
export const relativeTime = (w: CalendarWords, instant: number, now: number): string => agoTime(instant, now, w.locale, w.justNow);
