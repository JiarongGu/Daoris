/* 时间与数量的写法。只换算，字都在词表里。 */
import { clockTime, dateFormat, daysBetween, toTime as timeOf } from "../../foundation/format.ts";
import type { Moment } from "../types.ts";
import type { PromptWords } from "../words.tsx";

export { timeOf };

export function clockText(ms: number, words: PromptWords): string {
  const all = Math.max(0, Math.floor(ms / 1000));
  return words.clock(Math.floor(all / 3600), Math.floor(all / 60) % 60, all % 60);
}

/** 离将来的某一刻还有多久。不足一分钟按一分钟说。 */
export function untilText(moment: Moment, now: number, words: PromptWords): string {
  const minutes = Math.ceil(Math.max(0, timeOf(moment) - now) / 60_000);
  return words.minutesLeft(Math.floor(minutes / 1440), Math.floor(minutes / 60) % 24, minutes >= 1440 ? 0 : minutes % 60);
}

/** 近的说今天、昨天、明天，远的写日期。 */
export function momentText(moment: Moment, now: number, words: PromptWords): string {
  const at = timeOf(moment);
  if (!Number.isFinite(at)) return "";
  const time = clockTime(at, words.locale);
  const days = daysBetween(now, at);
  if (days === 0) return time;
  const day = days === -1 ? words.yesterday : days === 1 ? words.tomorrow
    : dateFormat(words.locale, { month: "numeric", day: "numeric", ...(new Date(at).getFullYear() === new Date(now).getFullYear() ? {} : { year: "numeric" }) }).format(at);
  return `${day} ${time}`;
}

export function agoText(moment: Moment, now: number, words: PromptWords): string {
  const minutes = Math.floor((now - timeOf(moment)) / 60_000);
  if (minutes < 1) return words.justNow;
  return minutes < 60 * 12 ? words.ago(minutes) : momentText(moment, now, words);
}
