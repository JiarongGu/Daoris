import { clockTime, daysBetween, shortDate, toTime } from "../../foundation/format.ts";
import type { TimeInput } from "../types.ts";
import type { WorkspaceWords } from "../words.ts";

const DATE_ONLY = /^\d{4}-\d{2}-\d{2}$/;

export interface DueInfo {
  label: string;
  state: "overdue" | "today" | "soon" | "later";
}

/** 截止按日历日说话：今天、明天、逾期几天，而不是“还剩 13 小时”。 */
export function dueInfo(due: TimeInput, now: number, words: WorkspaceWords, locale: string): DueInfo | null {
  const time = toTime(due);
  if (Number.isNaN(time)) return null;
  const days = daysBetween(now, time), at = typeof due === "string" && DATE_ONLY.test(due) ? "" : ` ${clockTime(time, locale)}`;
  if (days < 0) return { label: words.overdue(-days), state: "overdue" };
  if (days === 0) return !at || time > now ? { label: words.dueToday(at), state: "today" } : { label: words.duePast(at), state: "overdue" };
  if (days === 1) return { label: words.dueTomorrow(at), state: "soon" };
  return days < 7 ? { label: words.dueIn(days), state: days <= 2 ? "soon" : "later" } : { label: shortDate(time, now, locale), state: "later" };
}
