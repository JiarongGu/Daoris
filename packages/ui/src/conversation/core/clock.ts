// One clock for every timer on screen, and how a moment and a length of time are said.
import { clockTime, dateFormat, daysBetween, HOUR, MINUTE, momentOf, shortDate } from "../../foundation/format.ts";
import { useNow as useClock } from "../../foundation/hooks.ts";
import { useConversationSettings } from "../ConversationProvider";
import type { Moment } from "../types";
import type { ConversationWords } from "../words";

export { clockTime, daysBetween, formatTimer as timerText, fullTime, momentOf as moment } from "../../foundation/format.ts";

/** The time now. Runs only while `active`; a `minute` reader is drawn again once a minute, not every second. */
export function useNow(active: boolean, grain: "second" | "minute" = "second"): number {
  const { now } = useConversationSettings(), live = useClock(!active || now !== undefined ? 0 : grain === "second" ? 1000 : MINUTE);
  return now ?? live;
}

export function duration(ms: number, words: ConversationWords): string {
  if (ms < 1000) return words.underSecond;
  const seconds = Math.round(ms / 1000);
  return words.duration(Math.floor(seconds / 3600), Math.floor(seconds / 60) % 60, seconds % 60);
}

/** How a list says when: just now, minutes, the time today, the weekday, then the date. */
export function when(at: number, now: number, words: ConversationWords, locale: string): string {
  const since = now - at, days = daysBetween(at, now);
  if (since < MINUTE && days <= 0) return words.now;
  if (since < HOUR) return words.minutesAgo(Math.floor(since / MINUTE));
  if (days <= 0) return clockTime(at, locale);
  if (days === 1) return words.yesterday;
  return days < 7 ? dateFormat(locale, { weekday: "short" }).format(at) : shortDate(at, now, locale);
}

/** The heading of a day in the flow. */
export function dayLabel(at: number, now: number, words: ConversationWords, locale: string): string {
  const days = daysBetween(at, now);
  if (days === 0) return words.today;
  if (days === 1) return words.yesterday;
  const sameYear = new Date(at).getFullYear() === new Date(now).getFullYear();
  return dateFormat(locale, { ...!sameYear && { year: "numeric" }, month: "long", day: "numeric", weekday: "long" }).format(at);
}

/** How long something has gone on, or went on. Undefined where the record does not say when it began. */
export function elapsed(startedAt: Moment | undefined, endedAt: Moment | undefined, now: number): number | undefined {
  const from = momentOf(startedAt);
  return from === undefined ? undefined : Math.max(0, (momentOf(endedAt) ?? now) - from);
}
