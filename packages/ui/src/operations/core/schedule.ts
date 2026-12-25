// 定时规则：什么时候跑、接下来几次在哪一刻、怎么用一句话说出来。时刻都是所选时区的墙上时间，夏令时由日历组换算。
import {
  addDays, datePart, daysInMonth, isDateTime, isTime, isZone, joinDateTime, minutesOf, timeFrom, toInstant, todayIn, weekdayOf,
  type DateText, type DateTimeText, type TimeText, type Weekday,
} from "./dates.ts";

export type ScheduleRule =
  | { kind: "once"; at: DateTimeText }
  /** 一天里从 from 到 until，每隔 minutes 分钟。不写就是整天。 */
  | { kind: "interval"; minutes: number; from?: TimeText; until?: TimeText; weekdays?: readonly Weekday[] }
  /** 不写 weekdays 就是每天。 */
  | { kind: "daily"; times: readonly TimeText[]; weekdays?: readonly Weekday[] }
  /** -1 是当月最后一天。没有 31 日的月份跳过 31 日。 */
  | { kind: "monthly"; days: readonly number[]; times: readonly TimeText[] }
  /** 等某件事发生。event 由宿主认，label 给人看。 */
  | { kind: "event"; event: string; label: string }
  | { kind: "manual" };

export const workdays: readonly Weekday[] = [1, 2, 3, 4, 5];
export const weekend: readonly Weekday[] = [6, 0];

const same = (a: readonly number[], b: readonly number[]) => a.length === b.length && b.every((one) => a.includes(one));
export const isWorkdays = (days: readonly Weekday[] | undefined) => !!days && same(days, workdays);
export const isEveryDay = (days: readonly Weekday[] | undefined) => !days || days.length === 7;

function timesOn(rule: ScheduleRule, date: DateText): TimeText[] {
  if (rule.kind === "daily") return isEveryDay(rule.weekdays) || rule.weekdays!.includes(weekdayOf(date)) ? [...rule.times].sort() : [];
  if (rule.kind === "monthly") {
    const { year, month, day } = datePart(date), last = daysInMonth(year, month);
    return rule.days.some((one) => (one === -1 ? last : one) === day) ? [...rule.times].sort() : [];
  }
  if (rule.kind === "interval") {
    if (!isEveryDay(rule.weekdays) && !rule.weekdays!.includes(weekdayOf(date))) return [];
    const from = minutesOf(rule.from ?? "00:00"), until = minutesOf(rule.until ?? "24:00"), step = Math.max(1, Math.round(rule.minutes));
    const times: TimeText[] = [];
    for (let at = from; at <= until && at < 1440; at += step) times.push(timeFrom(at));
    return times;
  }
  return [];
}

/**
 * after 之后的几次，按真实时刻从早到晚。等事件的、手动的没有下一次。
 * 只往后找 800 天：二月三十日这样永远等不到的规则返回空，而不是一直找下去。
 */
export function nextRuns(rule: ScheduleRule, zone: string, after: number, count = 5): number[] {
  if (rule.kind === "event" || rule.kind === "manual" || !isZone(zone)) return [];
  if (rule.kind === "once") {
    if (!isDateTime(rule.at)) return [];
    const at = toInstant(rule.at, zone);
    return at > after ? [at] : [];
  }
  const found: number[] = [];
  let date = todayIn(zone, after);
  for (let day = 0; day < 800 && found.length < count; day++, date = addDays(date, 1)) {
    for (const time of timesOn(rule, date)) {
      const at = toInstant(joinDateTime(date, time), zone);
      // 拨快的那一夜，两个墙上时间会落到同一刻，只跑一次。
      if (at > after && at !== found[found.length - 1]) found.push(at);
      if (found.length === count) break;
    }
  }
  return found;
}

export type ScheduleProblem = "no-time" | "bad-time" | "no-day" | "too-often" | "backwards" | "past" | "bad-moment" | "no-event" | "never";

/** 规则哪里不对。没有问题返回 undefined。 */
export function ruleProblem(rule: ScheduleRule, zone: string, now: number, shortest = 5): ScheduleProblem | undefined {
  switch (rule.kind) {
    case "manual": return undefined;
    case "event": return rule.event ? undefined : "no-event";
    case "once": return !isDateTime(rule.at) ? "bad-moment" : toInstant(rule.at, zone) <= now ? "past" : undefined;
    case "interval":
      if (rule.weekdays?.length === 0) return "no-day";
      if (!(rule.minutes >= shortest)) return "too-often";
      if ([rule.from, rule.until].some((time) => time !== undefined && !isTime(time))) return "bad-time";
      return minutesOf(rule.from ?? "00:00") >= minutesOf(rule.until ?? "24:00") ? "backwards" : undefined;
    case "daily": case "monthly":
      if (!rule.times.length) return "no-time";
      if (!rule.times.every((time) => isTime(time) && time !== "24:00")) return "bad-time";
      if (rule.kind === "daily" ? rule.weekdays?.length === 0 : !rule.days.length) return "no-day";
      return nextRuns(rule, zone, now, 1).length ? undefined : "never";
  }
}

/** 一天大约跑几次，用来提醒太密。 */
export function runsPerDay(rule: ScheduleRule): number {
  if (rule.kind === "daily") return rule.times.length;
  if (rule.kind === "interval") {
    const from = minutesOf(rule.from ?? "00:00"), until = Math.min(1439, minutesOf(rule.until ?? "24:00"));
    return until < from ? 0 : Math.floor((until - from) / Math.max(1, rule.minutes)) + 1;
  }
  return rule.kind === "monthly" ? rule.times.length : 0;
}
