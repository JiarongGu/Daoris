import type { HTMLAttributes, TimeHTMLAttributes } from "react";
import { clockTime, dateFormat, DAY, daysBetween, HOUR, MINUTE, nearTime, shortDate, toTime, type Moment } from "./format.ts";
import { Hint } from "./Hint.tsx";
import { useNow } from "./hooks.ts";
import { cx, type RootProps } from "./utils.ts";
import { useWords, wordsIn } from "./words.tsx";
import "./text.css";

/** 离现在多久：一天之内说多久前，再往前说昨天、星期几，然后是日期。 */
export function relativeTime(at: Moment, now: number, words: { locale: string; justNow: string }): string {
  const time = toTime(at);
  if (Number.isNaN(time)) return "";
  const { locale } = words;
  const near = nearTime(time, now, locale, words.justNow);
  if (near !== undefined) return near;
  const days = daysBetween(time, now);
  if (Math.abs(days) === 1) return `${new Intl.RelativeTimeFormat(locale, { numeric: "auto" }).format(-days, "day")} ${clockTime(time, locale)}`;
  return days > 1 && days < 7 ? dateFormat(locale, { weekday: "long" }).format(time) : shortDate(time, now, locale);
}

export interface TimestampProps extends Omit<TimeHTMLAttributes<HTMLTimeElement>, "children"> {
  at: Moment;
  /** relative 自己会变；其余是固定写法。 */
  format?: "relative" | "time" | "date" | "full";
  /** 悬停显示完整时间，默认开。 */
  hint?: boolean;
  /** 写在时刻前面的字，例如“更新于”。 */
  prefix?: string | undefined;
}

/** 一个时刻。所有相对时间共用一个半分钟走一次的钟。 */
export function Timestamp({ at, format = "relative", hint = true, prefix, className, ...rest }: TimestampProps) {
  const words = useWords();
  const now = useNow(format === "relative" ? 30_000 : 0);
  const time = toTime(at);
  if (Number.isNaN(time)) return <span className={className}>—</span>;
  const { locale } = words;
  const full = dateFormat(locale, { dateStyle: "long", timeStyle: "medium", hourCycle: "h23" }).format(time);
  const text = format === "relative" ? relativeTime(time, now, words)
    : format === "time" ? clockTime(time, locale)
      : format === "date" ? dateFormat(locale, { dateStyle: "long" }).format(time) : full;
  const node = <time {...rest} dateTime={new Date(time).toISOString()} className={cx("du-foundation-tabular", className)}>{prefix}{text}</time>;
  return hint && format !== "full" ? <Hint content={full} delay={600}>{node}</Hint> : node;
}

const units = [["day", DAY], ["hour", HOUR], ["minute", MINUTE], ["second", 1000]] as const;

/** 毫秒写成人话，最多两级：8 秒、3 分 20 秒、5 分钟、2 小时 5 分、3 天 4 小时。用了多久在哪里都这样写；倒数、通话和播放才是走动的表。 */
export function spokenDuration(ms: number, locale = "zh-Hans-CN"): string {
  const { spans } = wordsIn(locale), first = units.findIndex(([, size]) => ms >= size);
  if (first < 0) return "0" + spans.second;
  let rest = ms;
  const parts = units.slice(first, first + 2).flatMap(([unit, size]) => { const count = Math.floor(rest / size); rest -= count * size; return count ? [{ unit, count }] : []; });
  return parts.map(({ unit, count }) => count + (unit === "minute" && parts.length === 1 ? spans.minutes : spans[unit])).join(" ");
}

export interface DurationProps extends Omit<HTMLAttributes<HTMLTimeElement>, "children">, Pick<RootProps<HTMLTimeElement>, "ref"> {
  /** 从什么时候开始。 */
  since: Moment;
  /** 到什么时候结束；没有就一直走。 */
  until?: Moment | undefined;
}

/** 用了多久。没结束时每秒走一次。 */
export function Duration({ since, until, className, ref, ...rest }: DurationProps) {
  const words = useWords();
  const now = useNow(until === undefined ? 1000 : 0);
  const ms = (until === undefined ? now : toTime(until)) - toTime(since);
  return <time ref={ref} {...rest} dateTime={`PT${Math.max(0, Math.floor(ms / 1000))}S`} className={cx("du-foundation-tabular", className)}>{spokenDuration(ms, words.locale)}</time>;
}
