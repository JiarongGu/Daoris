/*
  与 .ics 日历文件互换。
  写出时：不重复的写 UTC；重复的写 TZID，让夏令时前后仍在同一个钟点；没有时区的写成浮动时间。
  TZID 用 IANA 名字，不附 VTIMEZONE，主流日历都能读；严格要求附带定义的程序会按浮动时间处理。
*/
import { type CalendarWords } from "../words.ts";
import { addDays, addMinutes, isDate, isDateTime, type DateText, type DateTimeText } from "./dates.ts";
import type { CalendarEvent } from "./events.ts";
import { fromRRule, toRRule } from "./recurrence.ts";
import { convertWall, isZone, toInstant } from "./zones.ts";

const escapeText = (text: string) => text.replace(/\\/g, "\\\\").replace(/;/g, "\\;").replace(/,/g, "\\,").replace(/\r?\n/g, "\\n");
const unescapeText = (text: string) => text.replace(/\\([\\;,nN])/g, (_, char: string) => (char === "n" || char === "N" ? "\n" : char));
const compact = (text: string) => text.replace(/[-:]/g, "");
const utcStamp = (instant: number) => `${compact(new Date(instant).toISOString().slice(0, 19))}Z`;

/** 每行不超过 75 个字节，汉字不能从中间断开。 */
function fold(line: string): string {
  const encoder = new TextEncoder();
  let size = 0;
  let out = "";
  for (const char of line) {
    const bytes = encoder.encode(char).length;
    if (size + bytes > 74) { out += "\r\n "; size = 1; }
    out += char;
    size += bytes;
  }
  return out;
}

export function toICS(events: readonly CalendarEvent[], options: { name?: string; now?: number } = {}): string {
  const lines = ["BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Daoris//Calendar//ZH", "CALSCALE:GREGORIAN"];
  if (options.name) lines.push(`X-WR-CALNAME:${escapeText(options.name)}`);
  const stamp = utcStamp(options.now ?? Date.now());
  for (const event of events) {
    const time = (name: string, wall: DateTimeText) => {
      if (!event.zone) return `${name}:${compact(wall)}00`;
      if (event.repeat) return `${name};TZID=${event.zone}:${compact(wall)}00`;
      return `${name}:${utcStamp(toInstant(wall, event.zone))}`;
    };
    lines.push("BEGIN:VEVENT", `UID:${escapeText(event.id)}`, `DTSTAMP:${stamp}`, `SUMMARY:${escapeText(event.title)}`);
    if (event.allDay) {
      // 日历文件里全天日程的结束不包含那一天。
      lines.push(`DTSTART;VALUE=DATE:${compact(event.start)}`, `DTEND;VALUE=DATE:${compact(addDays(event.end, 1))}`);
    } else lines.push(time("DTSTART", event.start), time("DTEND", event.end));
    if (event.repeat) {
      lines.push(`RRULE:${toRRule(event.repeat, event.allDay ? undefined : event.zone)}`);
      for (const date of event.repeat.except ?? []) {
        lines.push(event.allDay ? `EXDATE;VALUE=DATE:${compact(date)}` : time("EXDATE", `${date}T${event.start.slice(11, 16)}`));
      }
    }
    if (event.place) lines.push(`LOCATION:${escapeText(event.place)}`);
    if (event.note) lines.push(`DESCRIPTION:${escapeText(event.note)}`);
    if (event.link) lines.push(`URL:${event.link}`);
    if (event.status === "tentative" || event.status === "cancelled") lines.push(`STATUS:${event.status.toUpperCase()}`);
    if (event.free) lines.push("TRANSP:TRANSPARENT");
    for (const minutes of event.reminders ?? []) {
      lines.push("BEGIN:VALARM", "ACTION:DISPLAY", `DESCRIPTION:${escapeText(event.title)}`, `TRIGGER:-PT${minutes}M`, "END:VALARM");
    }
    lines.push("END:VEVENT");
  }
  lines.push("END:VCALENDAR");
  return `${lines.map(fold).join("\r\n")}\r\n`;
}

type Line = { name: string; params: Record<string, string>; value: string };

function readLine(text: string): Line | null {
  const match = /^([A-Za-z-]+)((?:;[A-Za-z-]+=(?:"[^"]*"|[^;:]*))*):([\s\S]*)$/.exec(text);
  if (!match) return null;
  const params: Record<string, string> = {};
  for (const part of match[2].split(";").filter(Boolean)) {
    const at = part.indexOf("=");
    params[part.slice(0, at).toUpperCase()] = part.slice(at + 1).replace(/^"|"$/g, "");
  }
  return { name: match[1].toUpperCase(), params, value: match[3] };
}

type Stamp = { date: DateText; wall: DateTimeText | null; zone?: string };

function readStamp(line: Line | undefined): Stamp | null {
  const match = line && /^(\d{4})(\d{2})(\d{2})(?:T(\d{2})(\d{2})\d{2}(Z)?)?$/.exec(line.value.trim());
  if (!match) return null;
  const date = `${match[1]}-${match[2]}-${match[3]}`;
  if (!isDate(date)) return null;
  if (!match[4]) return { date, wall: null };
  const wall = `${date}T${match[4]}:${match[5]}`;
  if (!isDateTime(wall)) return null;
  const zone = match[6] ? "UTC" : line!.params.TZID;
  return { date, wall, zone: zone && isZone(zone) ? zone : undefined };
}

export type ICSResult = {
  events: CalendarEvent[];
  /** 没能读进来的，附上原因，交给使用者说明 */
  skipped: { title: string; reason: string }[];
};

export function fromICS(w: CalendarWords, text: string): ICSResult {
  const lines = text.replace(/\r?\n[ \t]/g, "").split(/\r?\n/).map(readLine).filter((line) => line !== null);
  const result: ICSResult = { events: [], skipped: [] };
  let current: Line[] | null = null;
  let nested = 0;
  for (const line of lines) {
    const component = line.value.trim().toUpperCase();
    if (line.name === "BEGIN" && component === "VEVENT") { current = []; nested = 0; continue; }
    if (!current) continue;
    if (line.name === "BEGIN") { nested += 1; continue; }
    if (line.name === "END" && component !== "VEVENT") { nested -= 1; continue; }
    if (line.name !== "END") { if (!nested) current.push(line); continue; }
    const fields = current;
    current = null;
    const get = (name: string) => fields.find((item) => item.name === name);
    const words = (name: string) => { const value = get(name)?.value; return value ? unescapeText(value) : undefined; };
    const title = words("SUMMARY") ?? "";
    const skip = (reason: string) => { result.skipped.push({ title: title || w.noTitle, reason }); };
    const start = readStamp(get("DTSTART"));
    if (!start) { skip(w.noStart); continue; }
    if (get("RECURRENCE-ID")) { skip(w.changedOne); continue; }
    const end = readStamp(get("DTEND"));
    // 跨时区的航班：起飞和到达各写各的时区，统一到开始的那个。
    if (end?.wall && end.zone && start.zone && end.zone !== start.zone) end.wall = convertWall(end.wall, end.zone, start.zone);
    const event: CalendarEvent = start.wall
      ? { id: words("UID") ?? `ics-${result.events.length + 1}`, title, start: start.wall, end: end?.wall && end.wall > start.wall ? end.wall : addMinutes(start.wall, 60), zone: start.zone }
      : {
          id: words("UID") ?? `ics-${result.events.length + 1}`, title, allDay: true, start: start.date,
          end: end && end.date > start.date ? addDays(end.date, -1) : start.date,
        };
    const rule = get("RRULE");
    if (rule) {
      const repeat = fromRRule(rule.value);
      if (!repeat) { skip(w.ruleTooWide); continue; }
      const except = fields.filter((item) => item.name === "EXDATE")
        .flatMap((item) => item.value.split(",").map((value) => readStamp({ ...item, value })?.date)).filter((date) => date !== undefined);
      event.repeat = except.length ? { ...repeat, except } : repeat;
    }
    const status = get("STATUS")?.value.trim().toUpperCase();
    if (status === "TENTATIVE") event.status = "tentative";
    if (status === "CANCELLED") event.status = "cancelled";
    event.place = words("LOCATION");
    event.note = words("DESCRIPTION");
    event.link = get("URL")?.value;
    if (get("TRANSP")?.value.trim().toUpperCase() === "TRANSPARENT") event.free = true;
    result.events.push(event);
  }
  return result;
}
