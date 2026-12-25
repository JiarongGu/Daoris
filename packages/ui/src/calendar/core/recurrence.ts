/*
  周期规则。结构取自 RFC 5545 的 RRULE，只留下人会用到的部分，可以和 RRULE 文本互换。
  规则里没有的日子直接跳过：每月 31 日在小月不发生，和 RRULE 一致。
  要“每月最后一天”请写 monthDays: [-1]。
*/
import {
  addDays, datePart, dayNumber, daysInMonth, formatDate, fromDayNumber, isDate, makeDate,
  startOfWeek, weekdayName, weekdayOf, weekdayOrder, type DateText, type Weekday,
} from "./dates.ts";
import { toInstant } from "./zones.ts";

export type NthPosition = 1 | 2 | 3 | 4 | -1;
export type RecurrenceEnd = { kind: "count"; count: number } | { kind: "until"; date: DateText };

export type Recurrence = {
  every: "day" | "week" | "month" | "year";
  /** 每隔几个周期，默认 1 */
  interval?: number;
  /** every 为 week 时在哪几天，默认是开始那天 */
  weekdays?: Weekday[];
  /** every 为 month 或 year 时在几号，-1 是最后一天 */
  monthDays?: number[];
  /** 第几个星期几，或第几个工作日。写了它就不看 monthDays */
  nth?: { position: NthPosition; weekday: Weekday | "workday" };
  /** every 为 year 时在哪几个月，默认是开始那个月 */
  months?: number[];
  /** 不写就一直重复 */
  end?: RecurrenceEnd;
  /** 单独取消的那几天 */
  except?: DateText[];
};

const WORKDAYS: Weekday[] = [1, 2, 3, 4, 5];
const intervalOf = (rule: Recurrence) => Math.max(1, Math.floor(rule.interval ?? 1) || 1);
const unique = (values: number[]) => [...new Set(values)].sort((a, b) => a - b);

function daysInRuleMonth(rule: Recurrence, year: number, month: number, fallback: number): number[] {
  const size = daysInMonth(year, month);
  if (rule.nth) {
    const { position, weekday } = rule.nth;
    const wanted = weekday === "workday" ? WORKDAYS : [weekday];
    const first = weekdayOf(makeDate(year, month, 1)!);
    const matches = Array.from({ length: size }, (_, index) => index + 1)
      .filter((day) => wanted.includes(((first + day - 1) % 7) as Weekday));
    const found = position === -1 ? matches[matches.length - 1] : matches[position - 1];
    return found ? [found] : [];
  }
  const days = rule.monthDays?.length ? rule.monthDays : [fallback];
  return unique(days.map((day) => (day < 0 ? size + 1 + day : day)).filter((day) => day >= 1 && day <= size));
}

/** 按先后给出规则命中的日序号，不处理次数、截止和取消。 */
function* walk(rule: Recurrence, start: DateText, from: number, last: number): Generator<number> {
  const interval = intervalOf(rule);
  const first = dayNumber(start);
  const near = Math.max(first, from);
  if (rule.every === "day") {
    for (let day = first + Math.ceil((near - first) / interval) * interval; day <= last; day += interval) yield day;
    return;
  }
  if (rule.every === "week") {
    const base = dayNumber(startOfWeek(start, 1));
    const weekdays = rule.weekdays?.length ? rule.weekdays : [weekdayOf(start)];
    const offsets = unique(weekdays.map((weekday) => (weekday + 6) % 7));
    const step = interval * 7;
    for (let week = base + Math.floor((near - base) / step) * step; week <= last; week += step) {
      for (const offset of offsets) if (week + offset >= first) yield week + offset;
    }
    return;
  }
  const origin = datePart(start);
  const target = datePart(fromDayNumber(near));
  const end = datePart(fromDayNumber(last));
  if (rule.every === "month") {
    const base = origin.year * 12 + origin.month - 1;
    const goal = target.year * 12 + target.month - 1;
    const stop = end.year * 12 + end.month - 1;
    for (let index = base + Math.floor((goal - base) / interval) * interval; index <= stop; index += interval) {
      const year = Math.floor(index / 12);
      const month = index - year * 12 + 1;
      for (const day of daysInRuleMonth(rule, year, month, origin.day)) {
        const found = dayNumber(makeDate(year, month, day)!);
        if (found >= first) yield found;
      }
    }
    return;
  }
  const months = unique(rule.months?.length ? rule.months : [origin.month]).filter((month) => month >= 1 && month <= 12);
  for (let year = origin.year + Math.floor((target.year - origin.year) / interval) * interval; year <= end.year; year += interval) {
    for (const month of months) {
      for (const day of daysInRuleMonth(rule, year, month, origin.day)) {
        const found = dayNumber(makeDate(year, month, day)!);
        if (found >= first) yield found;
      }
    }
  }
}

export type OccurrenceOptions = {
  /** 从哪天开始要，默认是 start */
  from?: DateText;
  /** 到哪天为止（包含）。不写就往后找四十年 */
  to?: DateText;
  /** 最多给几个，默认 1000 */
  limit?: number;
};

/** 规则落在哪几天。开始那天若不符合规则，就不算一次。 */
export function occurrences(rule: Recurrence, start: DateText, options: OccurrenceOptions = {}): DateText[] {
  const from = dayNumber(options.from ?? start);
  const limit = options.limit ?? 1000;
  const until = rule.end?.kind === "until" ? dayNumber(rule.end.date) : Infinity;
  const horizon = options.to ? dayNumber(options.to) : Math.max(from, dayNumber(start)) + 366 * 40;
  const last = Math.min(until, horizon, dayNumber("9999-12-31"));
  const count = rule.end?.kind === "count" ? Math.max(1, rule.end.count) : Infinity;
  const except = new Set(rule.except);
  const found: DateText[] = [];
  let seen = 0;
  // 有次数限制时必须从头数起，不能直接跳到要看的那一段。
  for (const day of walk(rule, start, count === Infinity ? from : dayNumber(start), last)) {
    if (day > last) break;
    seen += 1;
    if (seen > count) break;
    if (day < from) continue;
    const date = fromDayNumber(day);
    if (except.has(date)) continue;
    found.push(date);
    if (found.length >= limit) break;
  }
  return found;
}

/** 开始日期换了，规则里跟着日期走的部分一起换：每周三改到周四，每月 5 日改到 6 日。 */
export function rebaseRecurrence(rule: Recurrence, from: DateText, to: DateText): Recurrence {
  if (from === to) return rule;
  const shift = dayNumber(to) - dayNumber(from);
  const next: Recurrence = { ...rule };
  if (rule.except) next.except = rule.except.map((date) => addDays(date, shift));
  if (rule.every === "week" && rule.weekdays) {
    next.weekdays = rule.weekdays.map((weekday) => ((((weekday + shift) % 7) + 7) % 7) as Weekday);
  }
  if (rule.every === "month" || rule.every === "year") {
    // “最后一个工作日”说的不是某个星期几，换了日期也照旧。
    if (rule.nth) next.nth = rule.nth.weekday === "workday" ? rule.nth : nthOf(to, rule.nth.position === -1);
    else if (rule.monthDays?.length === 1 && rule.monthDays[0] > 0) next.monthDays = [datePart(to).day];
    if (rule.months?.length === 1) next.months = [datePart(to).month];
  }
  return next;
}

/** 这一天是当月第几个星期几。第五个只能说成最后一个。 */
export function nthOf(date: DateText, preferLast = false): { position: NthPosition; weekday: Weekday } {
  const { year, month, day } = datePart(date);
  const position = Math.ceil(day / 7);
  const isLast = day + 7 > daysInMonth(year, month);
  return { position: position > 4 || (preferLast && isLast) ? -1 : (position as NthPosition), weekday: weekdayOf(date) };
}

export function isWorkdayRule(rule: Recurrence): boolean {
  return rule.every === "week" && intervalOf(rule) === 1 && rule.weekdays?.length === 5
    && WORKDAYS.every((weekday) => rule.weekdays!.includes(weekday));
}

/** 规则是否相同。次序和默认值不影响结果。 */
export function sameRecurrence(a: Recurrence | null | undefined, b: Recurrence | null | undefined): boolean {
  if (!a || !b) return !a && !b;
  return toRRule(a) === toRRule(b) && [...(a.except ?? [])].sort().join() === [...(b.except ?? [])].sort().join();
}

/* ---------- 说成中文 ---------- */

const POSITIONS: Record<string, string> = { 1: "第一个", 2: "第二个", 3: "第三个", 4: "第四个", [-1]: "最后一个" };
export const nthName = (position: NthPosition): string => POSITIONS[position];

export function describeRecurrence(rule: Recurrence | null | undefined, start?: DateText): string {
  if (!rule) return "不重复";
  const interval = intervalOf(rule);
  const day = () => {
    if (rule.nth) {
      const { position, weekday } = rule.nth;
      return `${POSITIONS[position]}${weekday === "workday" ? "工作日" : weekdayName(weekday)}`;
    }
    const days = rule.monthDays?.length ? rule.monthDays : start ? [datePart(start).day] : [];
    return [...days].sort((a, b) => (a < 0 ? 99 : a) - (b < 0 ? 99 : b))
      .map((value) => (value === -1 ? "最后一天" : value < 0 ? `倒数第 ${-value} 天` : `${value} 日`)).join("、");
  };
  let text: string;
  if (rule.every === "day") text = interval === 1 ? "每天" : `每 ${interval} 天`;
  else if (rule.every === "week") {
    const chosen = rule.weekdays?.length ? rule.weekdays : start ? [weekdayOf(start)] : [];
    const names = weekdayOrder(1).filter((weekday) => chosen.includes(weekday)).map((weekday) => weekdayName(weekday));
    if (interval > 1) text = `每 ${interval} 周${names.length ? `的${names.join("、")}` : ""}`;
    else if (names.length === 7) text = "每天";
    else if (isWorkdayRule(rule)) text = "每个工作日";
    else text = names.length ? `每${names.join("、")}` : "每周";
  } else if (rule.every === "month") {
    text = `${interval === 1 ? "每月" : `每 ${interval} 个月的`}${day()}`;
  } else {
    const months = rule.months?.length ? rule.months : start ? [datePart(start).month] : [];
    text = `${interval === 1 ? "每年" : `每 ${interval} 年的`}${unique(months).map((month) => `${month} 月`).join("、")}${rule.nth ? "的" : " "}${day()}`.trim();
  }
  if (rule.end?.kind === "count") text += `，共 ${rule.end.count} 次`;
  if (rule.end?.kind === "until") text += `，到 ${formatDate(rule.end.date)}为止`;
  if (rule.except?.length) text += `，其中 ${rule.except.length} 次已取消`;
  return text;
}

export type RecurrencePreset = { key: string; label: string; rule: Recurrence | null };

/** 从开始日期推出几条最常用的规则。 */
export function commonRecurrences(start: DateText): RecurrencePreset[] {
  const { month, day } = datePart(start);
  const nth = nthOf(start);
  const make = (key: string, rule: Recurrence | null): RecurrencePreset => ({ key, rule, label: describeRecurrence(rule, start) });
  const presets = [
    make("none", null),
    make("day", { every: "day" }),
    make("workday", { every: "week", weekdays: [...WORKDAYS] }),
    make("week", { every: "week", weekdays: [weekdayOf(start)] }),
    make("fortnight", { every: "week", interval: 2, weekdays: [weekdayOf(start)] }),
    make("month", { every: "month", monthDays: [day] }),
    make("nth", { every: "month", nth }),
    make("year", { every: "year", months: [month], monthDays: [day] }),
  ];
  if (day === daysInMonth(datePart(start).year, month)) {
    presets.splice(6, 0, make("month-end", { every: "month", monthDays: [-1] }));
  }
  return presets;
}

/* ---------- RRULE ---------- */

const CODES = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"] as const;
const FREQ = { day: "DAILY", week: "WEEKLY", month: "MONTHLY", year: "YEARLY" } as const;

/**
 * 变成 RRULE 的值（不带“RRULE:”）。EXDATE 要由写日历文件的一方另写。
 * 有具体时刻的日程请传 zone：标准要求 UNTIL 用 UTC 写，这里取那天在该时区的最后一秒。
 */
export function toRRule(rule: Recurrence, zone?: string): string {
  const parts = [`FREQ=${FREQ[rule.every]}`];
  const interval = intervalOf(rule);
  if (interval > 1) parts.push(`INTERVAL=${interval}`);
  if (rule.every === "week" && rule.weekdays?.length) {
    parts.push(`BYDAY=${weekdayOrder(1).filter((weekday) => rule.weekdays!.includes(weekday)).map((weekday) => CODES[weekday]).join(",")}`);
  }
  if (rule.every === "year" && rule.months?.length) parts.push(`BYMONTH=${unique(rule.months).join(",")}`);
  if (rule.every === "month" || rule.every === "year") {
    if (rule.nth?.weekday === "workday") parts.push("BYDAY=MO,TU,WE,TH,FR", `BYSETPOS=${rule.nth.position}`);
    else if (rule.nth) parts.push(`BYDAY=${rule.nth.position}${CODES[rule.nth.weekday]}`);
    else if (rule.monthDays?.length) parts.push(`BYMONTHDAY=${unique(rule.monthDays).join(",")}`);
  }
  if (rule.end?.kind === "count") parts.push(`COUNT=${rule.end.count}`);
  if (rule.end?.kind === "until") {
    const compact = rule.end.date.replaceAll("-", "");
    parts.push(`UNTIL=${zone
      ? `${new Date(toInstant(`${rule.end.date}T23:59`, zone) + 59_000).toISOString().slice(0, 19).replace(/[-:]/g, "")}Z`
      : compact}`);
  }
  return parts.join(";");
}

/** 读 RRULE。遇到表达不了的部分返回 null，不会悄悄丢掉一半规则。 */
export function fromRRule(text: string): Recurrence | null {
  const fields = new Map<string, string>();
  for (const part of text.trim().replace(/^RRULE:/i, "").split(";")) {
    if (!part) continue;
    const [name, value] = part.split("=");
    if (!name || !value) return null;
    fields.set(name.toUpperCase(), value.toUpperCase());
  }
  const every = (Object.keys(FREQ) as (keyof typeof FREQ)[]).find((key) => FREQ[key] === fields.get("FREQ"));
  if (!every) return null;
  const known = ["FREQ", "INTERVAL", "BYDAY", "BYMONTHDAY", "BYMONTH", "BYSETPOS", "COUNT", "UNTIL", "WKST"];
  if ([...fields.keys()].some((key) => !known.includes(key))) return null;
  const rule: Recurrence = { every };
  const numbers = (key: string) => fields.get(key)?.split(",").map(Number);
  const interval = numbers("INTERVAL")?.[0];
  if (interval && interval > 1) rule.interval = interval;
  const byDay = fields.get("BYDAY")?.split(",").map((item) => /^([+-]?\d)?(SU|MO|TU|WE|TH|FR|SA)$/.exec(item));
  if (byDay?.some((item) => !item)) return null;
  const position = numbers("BYSETPOS")?.[0];
  if (byDay) {
    const weekdays = byDay.map((item) => CODES.indexOf(item![2] as (typeof CODES)[number]) as Weekday);
    const order = byDay[0]![1] ? Number(byDay[0]![1]) : position;
    if (every === "week" && order === undefined) rule.weekdays = weekdays;
    else if (every === "day" || every === "week" || order === undefined || ![1, 2, 3, 4, -1].includes(order)) return null;
    else if (weekdays.length === 1) rule.nth = { position: order as NthPosition, weekday: weekdays[0] };
    else if (weekdays.length === 5 && WORKDAYS.every((weekday) => weekdays.includes(weekday)) && position !== undefined) {
      rule.nth = { position: order as NthPosition, weekday: "workday" };
    } else return null;
  } else if (position !== undefined) return null;
  const monthDays = numbers("BYMONTHDAY");
  if (monthDays) {
    if (rule.nth || every === "day" || every === "week") return null;
    rule.monthDays = monthDays;
  }
  const months = numbers("BYMONTH");
  if (months) {
    if (every !== "year") return null;
    rule.months = months;
  }
  const count = numbers("COUNT")?.[0];
  const until = fields.get("UNTIL");
  if (count) rule.end = { kind: "count", count };
  else if (until) {
    const date = `${until.slice(0, 4)}-${until.slice(4, 6)}-${until.slice(6, 8)}`;
    if (!isDate(date)) return null;
    rule.end = { kind: "until", date };
  }
  return rule;
}

/** 编辑器里的错误说明。没有问题时返回 null。 */
export function recurrenceProblem(rule: Recurrence | null, start: DateText): string | null {
  if (!rule) return null;
  if (rule.every === "week" && rule.weekdays && !rule.weekdays.length) return "至少选一天";
  if (rule.end?.kind === "until" && rule.end.date < start) return `结束日期早于开始的 ${formatDate(start)}`;
  if (!occurrences({ ...rule, except: undefined }, start, { limit: 1 }).length) return "按这条规则一次也不会发生";
  return null;
}

/** 有些月份没有选中的日子时给出提醒。 */
export function recurrenceNote(rule: Recurrence | null): string | null {
  if (!rule || rule.nth || (rule.every !== "month" && rule.every !== "year")) return null;
  const late = (rule.monthDays ?? []).filter((day) => day > 28);
  if (!late.length) return null;
  if (rule.every === "year" && rule.months?.length === 1 && rule.months[0] !== 2 && late.every((day) => day < 31)) return null;
  return `没有 ${late.join("、")} 日的月份会跳过。要每个月都有，可以选“最后一天”。`;
}
