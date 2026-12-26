/* 时间和数量的换算与写法。各处的说法可以不同，怎么算、怎么取整、哪天算昨天只有这一份。 */

export type Moment = Date | number | string;

export const MINUTE = 60_000;
export const HOUR = 60 * MINUTE;
export const DAY = 24 * HOUR;

/* ---------- 建一次、反复用的 Intl 对象 ---------- */

function kept<O extends object, F>(make: (locale: string, options: O) => F): (locale: string, options: O) => F {
  const known = new Map<string, F>();
  return (locale, options) => {
    const key = locale + JSON.stringify(options);
    let found = known.get(key);
    if (!found) known.set(key, found = make(locale, options));
    return found;
  };
}

export const dateFormat = kept((locale: string, options: Intl.DateTimeFormatOptions) => new Intl.DateTimeFormat(locale, options));
export const numberFormat = kept((locale: string, options: Intl.NumberFormatOptions) => new Intl.NumberFormat(locale, options));
export const relativeFormat = kept((locale: string, options: Intl.RelativeTimeFormatOptions) => new Intl.RelativeTimeFormat(locale, options));

/* ---------- 换算 ---------- */

/** 毫秒时间戳；读不懂时是 NaN。只有日期的字符串按本地零点理解，免得时区把它推到前一天。 */
export function toTime(at: Moment): number {
  if (typeof at === "number") return at;
  if (at instanceof Date) return at.getTime();
  const day = /^(\d{4})-(\d{2})-(\d{2})$/u.exec(at);
  return day ? new Date(Number(day[1]), Number(day[2]) - 1, Number(day[3])).getTime() : new Date(at).getTime();
}

/** 没写或读不懂都是 undefined。 */
export function momentOf(at: Moment | undefined): number | undefined {
  const time = at === undefined ? Number.NaN : toTime(at);
  return Number.isNaN(time) ? undefined : time;
}

export const startOfDay = (at: Moment): number => new Date(toTime(at)).setHours(0, 0, 0, 0);

/** 从 from 到 to 隔几个日历日：同一天 0，昨天到今天 1，反过来是负数。取整是因为换夏令时那天不是 24 小时。 */
export const daysBetween = (from: Moment, to: Moment): number => Math.round((startOfDay(to) - startOfDay(from)) / DAY);

const sameYear = (a: number, b: number) => new Date(a).getFullYear() === new Date(b).getFullYear();

/* ---------- 写法 ---------- */

/** 一天里的钟点：09:05。 */
export const clockTime = (at: Moment, locale: string): string =>
  dateFormat(locale, { hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(toTime(at));

/** 完整的日期和钟点，用在提示和明细里。读不懂时是空的。 */
export function fullTime(at: Moment, locale: string): string {
  const time = toTime(at);
  return Number.isNaN(time) ? "" : dateFormat(locale, { dateStyle: "long", timeStyle: "short" }).format(time);
}

/** 几月几日；不是今年的带上年份。 */
export const shortDate = (at: Moment, now: number, locale: string): string => {
  const time = toTime(at);
  return dateFormat(locale, { ...(!sameYear(time, now) && { year: "numeric" }), month: "short", day: "numeric" }).format(time);
};

/** 同一天之内离现在多远：刚刚、几分钟、几小时。跨了日子就不归它说，返回 undefined。 */
export function nearTime(at: Moment, now: number, locale: string, justNow: string): string | undefined {
  const gap = toTime(at) - now;
  const size = Math.abs(gap);
  const say = (unit: "minute" | "hour", length: number) =>
    relativeFormat(locale, { numeric: "auto" }).format(Math.sign(gap) * Math.floor(size / length), unit);
  if (size < MINUTE) return justNow;
  if (size < HOUR) return say("minute", MINUTE);
  return daysBetween(at, now) === 0 ? say("hour", HOUR) : undefined;
}

/** 一周之内说多久以前，再远写日期。要写出昨天几点、星期几的用 relativeTime。 */
export function agoTime(at: Moment, now: number, locale: string, justNow: string): string {
  if (Number.isNaN(toTime(at))) return "";
  const days = daysBetween(at, now);
  return nearTime(at, now, locale, justNow)
    ?? (Math.abs(days) < 7 ? relativeFormat(locale, { numeric: "auto" }).format(-days, "day") : shortDate(at, now, locale));
}

export interface ClockFormat {
  /** 总是写出小时。同一行里两个时间要对齐时，用总长决定。 */
  hours?: boolean;
  /** 秒后保留几位，标记和字幕用 1。 */
  digits?: 0 | 1 | 2 | 3;
}

/** 走动的表，按秒：“3:05”“1:03:05”“3:05.2”。 */
export function formatClock(seconds: number, { hours = false, digits = 0 }: ClockFormat = {}): string {
  const two = (value: number) => String(value).padStart(2, "0");
  const unit = 10 ** digits;
  // 先取整再拆，免得 59.97 写成 0:60.0
  const total = Math.floor(Math.max(0, Number.isFinite(seconds) ? seconds : 0) * unit + 1e-6);
  const whole = Math.floor(total / unit);
  const part = digits ? "." + String(total % unit).padStart(digits, "0") : "";
  const h = Math.floor(whole / 3600);
  const m = Math.floor(whole / 60) % 60;
  return (h || hours ? `${h}:${two(m)}` : `${m}`) + `:${two(whole % 60)}${part}`;
}

/** 同 formatClock，按毫秒给。 */
export const formatTimer = (ms: number): string => formatClock(ms / 1000);

const units = ["B", "KB", "MB", "GB", "TB", "PB"];

/** 文件大小：1536 写成 1.5 KB。一百以内留一位小数，多余的零不写，也不出现四位数。不知道多大时用 empty。 */
export function formatBytes(bytes: number | null | undefined, locale = "zh-Hans-CN", empty = "—"): string {
  if (bytes === null || bytes === undefined || !Number.isFinite(bytes) || bytes < 0) return empty;
  let value = bytes;
  let unit = 0;
  while (value >= 999.5 && unit < units.length - 1) { value /= 1024; unit += 1; }
  return `${numberFormat(locale, { maximumFractionDigits: unit === 0 || value >= 99.95 ? 0 : 1 }).format(value)} ${units[unit]}`;
}

/** 占了几成，写成百分数。没到全部不写成 100%，不是零不写成 0%，取整会说错时多写一位；超过全部照实写。不知道时用 empty。 */
export function formatShare(share: number | null | undefined, locale = "zh-Hans-CN", { digits = 0, empty = "—" }: { digits?: 0 | 1; empty?: string } = {}): string {
  if (share === null || share === undefined || !Number.isFinite(share)) return empty;
  if (share > 0 && share < 0.0005) return "<0.1%";
  const rounded = Math.round(share * 100);
  const near = (rounded === 0 && share !== 0) || (rounded === 100 && share !== 1);
  return numberFormat(locale, { style: "percent", maximumFractionDigits: near ? 1 : digits }).format(share < 1 ? Math.min(0.999, share) : share);
}

/** 哪一天，用来分段：2026-12-26。 */
export function dayKey(value: Moment): string {
  const date = new Date(toTime(value));
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}

/** 一段的日子：今天、昨天后面跟着日期，再往前只写日期和星期几，不是今年的带年份。 */
export function dayTitle(at: Moment, now: Moment, locale: string): string {
  const time = toTime(at), base = toTime(now), days = daysBetween(time, base);
  const date = dateFormat(locale, { ...(!sameYear(time, base) && { year: "numeric" }), month: "long", day: "numeric", weekday: "short" }).format(time);
  return Math.abs(days) <= 1 ? `${relativeFormat(locale, { numeric: "auto" }).format(-days, "day")} · ${date}` : date;
}
