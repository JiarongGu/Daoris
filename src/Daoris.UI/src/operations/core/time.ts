// 时刻与时长。日历组管日期和时区，这里只管“过了多久”“还剩多久”。
import { dateFormat, DAY, HOUR, MINUTE } from "../../foundation/format.ts";
import { formatDateTime, relativeDay, toWall, type DateTimeText } from "./dates.ts";

/** clockText 是走动的表：0:42、12:05、1:02:33。 */
export { formatTimer as clockText, momentOf as moment } from "../../foundation/format.ts";
export { DAY, HOUR, MINUTE };
export const SECOND = 1000;

/** 一段时长拆成最大的两级。界面用 words.span 说出来。 */
export function spanParts(ms: number): { d: number; h: number; m: number; s: number } {
  const all = Math.max(0, Math.round(ms / SECOND));
  return { d: Math.floor(all / 86_400), h: Math.floor(all / 3600) % 24, m: Math.floor(all / 60) % 60, s: all % 60 };
}

/** “今天 18:00”“周四 09:00”。同一天内只说今天。 */
export function momentText(at: number, now: number, zone: string, locale: string): string {
  const wall = toWall(at, zone), today = toWall(now, zone).slice(0, 10);
  if (locale.toLowerCase().startsWith("zh")) {
    const near = relativeDay(wall.slice(0, 10), today);
    return near ? `${near} ${wall.slice(11)}` : formatDateTime(wall as DateTimeText, "medium");
  }
  const same = wall.slice(0, 10) === today;
  return dateFormat(locale, {
    timeZone: zone, hour: "2-digit", minute: "2-digit", hourCycle: "h23", ...(same ? {} : { weekday: "short", month: "short", day: "numeric" }),
  }).format(at);
}
