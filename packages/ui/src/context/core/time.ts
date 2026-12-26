import { dateFormat, toTime as timeOf } from "../../foundation/format.ts";
import type { TimeInput } from "./types.ts";

/** 近的说相对时间，远的说日期。 */
export { agoTime as relativeTime, daysBetween as daysApart, fullTime } from "../../foundation/format.ts";
export { spokenDuration as duration } from "../../foundation/Time.tsx";

export const toDate = (value: TimeInput): Date => new Date(timeOf(value));
/** 排序用：没写和读不懂的都排在最早。 */
export const toTime = (value: TimeInput | undefined): number => (value === undefined ? 0 : timeOf(value) || 0);

export function dateLabel(value: TimeInput, now: number, locale: string): string {
  const date = toDate(value);
  if (Number.isNaN(date.getTime())) return "";
  const sameYear = date.getFullYear() === new Date(now).getFullYear();
  return dateFormat(locale, sameYear ? { month: "long", day: "numeric" } : { year: "numeric", month: "long", day: "numeric" }).format(date);
}

export function monthLabel(value: TimeInput, locale: string): string {
  return dateFormat(locale, { year: "numeric", month: "long" }).format(toDate(value));
}
