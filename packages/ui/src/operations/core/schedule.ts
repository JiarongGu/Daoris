// 定时规则怎么写。接下来几次在哪一刻、规则说不说得通，由宿主算好给进来。
import type { DateTimeText, TimeText, Weekday } from "./dates.ts";
import type { Moment } from "../types.ts";

export type ScheduleRule =
  | { kind: "once"; at: DateTimeText }
  /** 一天里从 from 到 until，每隔 minutes 分钟。不写就是整天。 */
  | { kind: "interval"; minutes: number; from?: TimeText; until?: TimeText; weekdays?: readonly Weekday[] }
  /** 不写 weekdays 就是每天。 */
  | { kind: "daily"; times: readonly TimeText[]; weekdays?: readonly Weekday[] }
  /** -1 是当月最后一天。 */
  | { kind: "monthly"; days: readonly number[]; times: readonly TimeText[] }
  /** 等某件事发生。event 由宿主认，label 给人看。 */
  | { kind: "event"; event: string; label: string }
  | { kind: "manual" };

/** 宿主对一条规则的回答。 */
export interface RuleCheck {
  /** 接下来几次，从早到晚。 */
  next?: readonly Moment[];
  /** 规则哪里不对。有就存不了。 */
  error?: string;
  /** 能存，但值得留意，例如跑得太密。 */
  warning?: string;
}

export const workdays: readonly Weekday[] = [1, 2, 3, 4, 5];

const same = (a: readonly number[], b: readonly number[]) => a.length === b.length && b.every((one) => a.includes(one));
export const isWorkdays = (days: readonly Weekday[] | undefined) => !!days && same(days, workdays);
export const isEveryDay = (days: readonly Weekday[] | undefined) => !days || days.length === 7;
