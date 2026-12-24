import { daysBetween, HOUR, MINUTE, toTime } from "../../foundation/format.ts";
import type { TimeInput } from "../types.ts";

export { startOfDay, toTime } from "../../foundation/format.ts";

const DATE_ONLY = /^\d{4}-\d{2}-\d{2}$/;

export function isDateOnly(input: TimeInput): boolean {
  return typeof input === "string" && DATE_ONLY.test(input);
}

/** 相差几个日历日：昨天 -1，今天 0，明天 1。 */
export const dayDistance = (time: number, now: number): number => daysBetween(now, time);

export function clock(time: number): string {
  const date = new Date(time);
  return `${String(date.getHours()).padStart(2, "0")}:${String(date.getMinutes()).padStart(2, "0")}`;
}

export function calendarDate(time: number, now: number): string {
  const date = new Date(time);
  const short = `${date.getMonth() + 1}月${date.getDate()}日`;
  return date.getFullYear() === new Date(now).getFullYear() ? short : `${date.getFullYear()}年${short}`;
}

export function fullTime(input: TimeInput): string {
  const time = toTime(input);
  if (Number.isNaN(time)) return "时间未知";
  const date = new Date(time);
  const day = `${date.getFullYear()}年${date.getMonth() + 1}月${date.getDate()}日`;
  return isDateOnly(input) ? day : `${day} ${clock(time)}`;
}

export function relativeTime(input: TimeInput, now: number): string {
  const time = toTime(input);
  if (Number.isNaN(time)) return "时间未知";
  const gap = now - time;
  const size = Math.abs(gap);
  const tail = gap >= 0 ? "前" : "后";
  if (size < MINUTE) return gap >= 0 ? "刚刚" : "马上";
  if (size < HOUR) return `${Math.floor(size / MINUTE)} 分钟${tail}`;
  const days = dayDistance(time, now);
  if (days === 0) return `${Math.floor(size / HOUR)} 小时${tail}`;
  if (days === -1) return `昨天 ${clock(time)}`;
  if (days === 1) return `明天 ${clock(time)}`;
  if (days < 0 && days > -7) return `${-days} 天前`;
  if (days > 0 && days < 7) return `${days} 天后`;
  return calendarDate(time, now);
}

export interface DueInfo {
  label: string;
  state: "overdue" | "today" | "soon" | "later";
}

/** 截止按日历日说话：今天、明天、逾期几天，而不是「还剩 13 小时」。 */
export function dueInfo(due: TimeInput, now: number): DueInfo | null {
  const time = toTime(due);
  if (Number.isNaN(time)) return null;
  const days = dayDistance(time, now);
  const at = isDateOnly(due) ? "" : ` ${clock(time)}`;
  if (days < 0) return { label: `逾期 ${-days} 天`, state: "overdue" };
  if (days === 0) return !at || time > now ? { label: `今天${at}`, state: "today" } : { label: `今天${at} 已过`, state: "overdue" };
  if (days === 1) return { label: `明天${at}`, state: "soon" };
  if (days < 7) return { label: `${days} 天后`, state: days <= 2 ? "soon" : "later" };
  return { label: calendarDate(time, now), state: "later" };
}

export function dayHeading(input: TimeInput, now: number): string {
  const time = toTime(input);
  if (Number.isNaN(time)) return "时间未知";
  const days = dayDistance(time, now);
  if (days > 0) return "之后";
  if (days === 0) return "今天";
  if (days === -1) return "昨天";
  if (days > -7) return "过去七天";
  return "更早";
}
