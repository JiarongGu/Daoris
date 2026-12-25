/** 数据展示共用的写法：数字、金额、比例、时长、日期。体积和相对时间在 foundation。全部可以指定语言，默认简体中文。 */

import { DAY, HOUR, MINUTE, dateFormat, numberFormat, toTime, type Moment } from "../../foundation/format.ts";

export const defaultLocale = "zh-Hans-CN";

const isChinese = (locale: string) => locale.toLowerCase().startsWith("zh");

/** 没有数值时统一画这一个字符，和零区分开。 */
export const blank = "–";

export interface NumberStyle {
  /** 最多几位小数。 */
  digits?: number;
  /** 补齐到固定位数，成列的小数点才对得上。 */
  fixed?: boolean;
  /** 长数字缩成 1.2 万、3.4 亿。 */
  compact?: boolean;
  /** 正数也写出加号，用于变化量。 */
  signed?: boolean;
}

export function formatNumber(value: number | null | undefined, style: NumberStyle = {}, locale = defaultLocale): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return blank;
  const digits = style.digits ?? (style.compact ? 1 : 2);
  return numberFormat(locale, {
    maximumFractionDigits: digits,
    ...(style.fixed && { minimumFractionDigits: digits }),
    ...(style.compact && { notation: "compact" as const }),
    ...(style.signed && { signDisplay: "exceptZero" as const }),
  }).format(value);
}

export function formatMoney(value: number | null | undefined, currency = "CNY", style: NumberStyle = {}, locale = defaultLocale): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return blank;
  const digits = style.digits ?? 2;
  return numberFormat(locale, {
    style: "currency", currency, currencyDisplay: "narrowSymbol", maximumFractionDigits: digits, minimumFractionDigits: style.compact ? 0 : digits,
    ...(style.compact && { notation: "compact" as const }),
    ...(style.signed && { signDisplay: "exceptZero" as const }),
  }).format(value);
}

/** 传比例本身：0.126 写成 12.6%。 */
export function formatPercent(value: number | null | undefined, style: NumberStyle = {}, locale = defaultLocale): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return blank;
  const digits = style.digits ?? 1;
  return numberFormat(locale, {
    style: "percent", maximumFractionDigits: digits,
    ...(style.fixed && { minimumFractionDigits: digits }),
    ...(style.signed && { signDisplay: "exceptZero" as const }),
  }).format(value);
}

const spans = [["天", "d", DAY], ["小时", "h", HOUR], ["分", "m", MINUTE], ["秒", "s", 1000]] as const;

/** 毫秒写成最多两级：1 小时 20 分、42 秒、840 毫秒。图表要看清不足一秒和超过一天的，foundation 的 spokenDuration 不管这两头。 */
export function formatDuration(ms: number | null | undefined, locale = defaultLocale): string {
  if (ms === null || ms === undefined || !Number.isFinite(ms)) return blank;
  const chinese = isChinese(locale);
  if (ms < 0) return "−" + formatDuration(-ms, locale);
  if (ms < 1000) return chinese ? `${Math.round(ms)} 毫秒` : `${Math.round(ms)}ms`;
  if (ms < 10_000) return formatNumber(ms / 1000, { digits: 1 }, locale) + (chinese ? " 秒" : "s");
  let rest = Math.round(ms / 1000) * 1000;
  const first = spans.findIndex(([, , size]) => rest >= size);
  const parts: string[] = [];
  for (const [han, latin, size] of spans.slice(first, first + 2)) {
    const count = Math.floor(rest / size);
    rest -= count * size;
    if (count) parts.push(chinese ? `${count} ${han}` : `${count}${latin}`);
  }
  return parts.join(" ");
}

export type DateShape = "date" | "day" | "weekday" | "month" | "time" | "second" | "minute" | "full";

const shapes: Record<DateShape, Intl.DateTimeFormatOptions> = {
  date: { year: "numeric", month: "long", day: "numeric" },
  day: { month: "long", day: "numeric" },
  weekday: { month: "long", day: "numeric", weekday: "short" },
  month: { year: "numeric", month: "long" },
  time: { hour: "2-digit", minute: "2-digit", hourCycle: "h23" },
  second: { hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" },
  minute: { month: "long", day: "numeric", hour: "2-digit", minute: "2-digit", hourCycle: "h23" },
  full: { year: "numeric", month: "long", day: "numeric", hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" },
};

export function formatDate(value: Moment | null | undefined, shape: DateShape = "minute", locale = defaultLocale): string {
  if (value === null || value === undefined) return blank;
  const time = toTime(value);
  return Number.isNaN(time) ? blank : dateFormat(locale, shapes[shape]).format(time);
}

/** 加减整天，跨夏令时也落在同一个钟点。 */
export function addDays(value: Moment, count: number): number {
  const day = new Date(toTime(value));
  day.setDate(day.getDate() + count);
  return day.getTime();
}

/** 本地日期写成 2026-12-22，适合存进筛选和网址。 */
export function dayKey(value: Moment): string {
  const day = new Date(toTime(value));
  return `${day.getFullYear()}-${String(day.getMonth() + 1).padStart(2, "0")}-${String(day.getDate()).padStart(2, "0")}`;
}
