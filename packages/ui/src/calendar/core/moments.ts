/*
  读懂手写的日期和时刻：“明天下午三点”“下周三”“12/25”“3 天后”“月底”“中秋”。
  读不全就返回 null，不猜。没写上午下午的 1 到 6 点按下午算；带冒号的写法照字面算。
*/
import type { CalendarWords } from "../words.ts";
import {
  addDays, addMonths, DAY_MINUTES, datePart, daysInMonth, formatDate, formatTime, joinDateTime, lastOfMonth, makeDate,
  minutesOf, monthOf, relativeDay, startOfWeek, timeFrom, wallFrom, wallMinutes, weekdayOf,
  type Clock, type DateRange, type DateText, type DateTimeText, type TimeRange, type TimeText, type Weekday,
} from "./dates.ts";
import { festivalWords, findFestival } from "./lunar.ts";

export type Moment = { date: DateText | null; time: TimeText | null };
export type MomentRange = { start: Moment; end: Moment };

const DIGITS: Record<string, number> = { 零: 0, 〇: 0, 一: 1, 二: 2, 两: 2, 三: 3, 四: 4, 五: 5, 六: 6, 七: 7, 八: 8, 九: 9 };
const WEEKDAYS: Record<string, number> = { 日: 0, 天: 0, 一: 1, 二: 2, 三: 3, 四: 4, 五: 5, 六: 6, 1: 1, 2: 2, 3: 3, 4: 4, 5: 5, 6: 6, 7: 0 };

/** 全角变半角，中文数字变阿拉伯数字，“周三”先换成记号，免得和后面的“三点”连在一起。 */
function tidy(input: string): string {
  return input
    .replace(/[０-９：／．－，]/g, (char) => String.fromCharCode(char.charCodeAt(0) - 0xfee0))
    .toLowerCase()
    .replace(/(\d)t(\d)/g, "$1 $2")
    .replace(/今晚/g, "今天晚上").replace(/明晚/g, "明天晚上").replace(/后晚/g, "后天晚上").replace(/昨晚/g, "昨天晚上")
    .replace(/今早/g, "今天早上").replace(/明早/g, "明天早上")
    .replace(/(?:周|星期|礼拜)([一二三四五六日天]|[1-7](?!\d))/g, (_, day: string) => `W${WEEKDAYS[day]};`)
    .replace(/[零〇一二两三四五六七八九十]+/g, (run) => {
      if (!run.includes("十")) return [...run].map((char) => DIGITS[char]).join("");
      const [tens, ones] = run.split("十");
      return String((tens ? DIGITS[tens] : 1) * 10 + (ones ? DIGITS[ones] : 0));
    })
    .replace(/\s+/g, " ")
    .replace(/(?<!\d) | (?!\d)/g, "")
    .trim();
}

type Reader = { pattern: RegExp; read: (match: RegExpExecArray, today: DateText) => DateText | null };

const NEAR_DAYS: Record<string, number> = { 大后天: 3, 后天: 2, 明天: 1, 明日: 1, 今天: 0, 今日: 0, 昨天: -1, 前天: -2, 大前天: -3 };
const AMOUNT = (text: string) => (text === "半" ? 0.5 : Number(text));

function futureMonthDay(month: number, day: number, today: DateText): DateText | null {
  const { year } = datePart(today);
  for (let step = 0; step < 9; step += 1) {
    const date = makeDate(year + step, month, day);
    if (date && date >= today) return date;
  }
  return null;
}

const weekShift = (word: string | undefined) =>
  word === "下下" ? 2 : word === "下" ? 1 : word === "上" ? -1 : word === "上上" ? -2 : 0;

const DATE_READERS: Reader[] = [
  { pattern: /(\d{4})[-/.年](\d{1,2})[-/.月](\d{1,2})[日号]?/, read: (m) => makeDate(+m[1], +m[2], +m[3]) },
  { pattern: /(?<!\d)(\d{4})(\d{2})(\d{2})(?!\d)/, read: (m) => makeDate(+m[1], +m[2], +m[3]) },
  {
    pattern: /(\d+|半)个?(天|日|周|星期|礼拜|月|年)(?:以|之)?(后|前)/,
    read: (m, today) => {
      const amount = AMOUNT(m[1]) * (m[3] === "后" ? 1 : -1);
      if (m[2] === "天" || m[2] === "日") return Number.isInteger(amount) ? addDays(today, amount) : null;
      if (m[2] === "月") return Number.isInteger(amount) ? addMonths(today, amount) : addDays(today, amount * 30);
      if (m[2] === "年") return addMonths(today, amount * 12);
      return Number.isInteger(amount) ? addDays(today, amount * 7) : null;
    },
  },
  {
    pattern: /(今年|明年|后年)?(\d{1,2})月(\d{1,2})[日号]?/,
    read: (m, today) => (m[1]
      ? makeDate(datePart(today).year + ["今年", "明年", "后年"].indexOf(m[1]), +m[2], +m[3])
      : futureMonthDay(+m[2], +m[3], today)),
  },
  { pattern: /(?<![\d:])(\d{1,2})[-/.](\d{1,2})(?![\d:]|个?小时)/, read: (m, today) => futureMonthDay(+m[1], +m[2], today) },
  {
    pattern: /(\d{1,2})月(底|末|初|中旬?)/,
    read: (m, today) => {
      const { year } = datePart(today);
      const index = Number(m[1]);
      if (index < 1 || index > 12) return null;
      const place = (of: number) => (m[2] === "底" || m[2] === "末"
        ? makeDate(of, index, daysInMonth(of, index))! : makeDate(of, index, m[2] === "初" ? 1 : 15)!);
      return place(year) >= today ? place(year) : place(year + 1);
    },
  },
  {
    pattern: /(下下|下|上上|上|这|本)?个?月(底|末|初|中|(\d{1,2})[日号])/,
    read: (m, today) => {
      const month = monthOf(addMonths(`${monthOf(today)}-01`, weekShift(m[1])));
      if (m[2] === "底" || m[2] === "末") return lastOfMonth(month);
      if (m[2] === "初") return `${month}-01`;
      if (m[2] === "中") return `${month}-15`;
      const { year, month: index } = datePart(`${month}-01`);
      return makeDate(year, index, +m[3]);
    },
  },
  {
    pattern: /(今|明|后)?年(?:底|末)/,
    read: (m, today) => `${datePart(today).year + (m[1] ? ["今", "明", "后"].indexOf(m[1]) : 0)}-12-31`,
  },
  {
    pattern: /(下下|下|上上|上|这|本)?个?W(\d);/,
    read: (m, today) => {
      const weekday = Number(m[2]) as Weekday;
      if (!m[1]) return addDays(today, (weekday - weekdayOf(today) + 7) % 7);
      return addDays(startOfWeek(today, 1), weekShift(m[1]) * 7 + ((weekday + 6) % 7));
    },
  },
  {
    pattern: /(下下|下|上|这|本)?个?周末/,
    read: (m, today) => addDays(startOfWeek(today, 1), weekShift(m[1]) * 7 + 5),
  },
  {
    pattern: /(大后天|后天|明天|明日|今天|今日|昨天|大前天|前天)/,
    read: (m, today) => addDays(today, NEAR_DAYS[m[1]]),
  },
  {
    pattern: /(?<!\d)(\d{1,2})[日号]/,
    read: (m, today) => {
      const day = Number(m[1]);
      if (day < 1 || day > 31) return null;
      for (let step = 0; step < 4; step += 1) {
        const { year, month } = datePart(addMonths(`${monthOf(today)}-01`, step));
        if (day <= daysInMonth(year, month)) {
          const date = makeDate(year, month, day)!;
          if (date >= today) return date;
        }
      }
      return null;
    },
  },
];

const PERIOD = "凌晨|清晨|早晨|早上|上午|中午|下午|傍晚|晚上|夜里";
const CLOCK_TIME = new RegExp(`(${PERIOD})?(\\d{1,2})(:|点钟?|时)(?:([13])刻|(\\d{1,2})分?|(半)|整)?(am|pm)?`);
const LATIN_TIME = /(\d{1,2})(am|pm)/;
const PERIOD_START: Record<string, TimeText> = {
  凌晨: "02:00", 清晨: "06:00", 早晨: "08:00", 早上: "08:00", 上午: "09:00", 中午: "12:00",
  下午: "14:00", 傍晚: "18:00", 晚上: "20:00", 夜里: "22:00",
};

/** 返回从当天零点起的分钟数。晚上 12 点是第二天零点，也就是 1440。 */
function clockMinutes(period: string | undefined, hour: number, minute: number, literal: boolean): number | null {
  if (hour > 24 || minute > 59 || (hour === 24 && minute > 0)) return null;
  let value = hour;
  const late = period === "下午" || period === "傍晚" || period === "晚上" || period === "夜里" || period === "pm";
  if (late && hour < 12) value = hour + 12;
  else if ((period === "晚上" || period === "夜里") && hour === 12) value = 24;
  else if (period === "中午" && hour < 11) value = hour + 12;
  else if (period && !late && period !== "中午" && hour === 12) value = 0;
  else if (!period && !literal && hour >= 1 && hour <= 6) value = hour + 12;
  return value * 60 + minute;
}

export type ReadOptions = {
  /** “明天”“3 小时后”从哪一刻算起，写那个时区的墙上时间 */
  now: DateTimeText;
};

export function readMoment(input: string, { now }: ReadOptions): Moment | null {
  const today = now.slice(0, 10);
  let rest = tidy(input);
  if (!rest) return null;

  if (/^(现在|此刻|马上)$/.test(rest)) return { date: today, time: now.slice(11, 16) };
  const later = /^(\d+(?:\.\d+)?|半)?个?(?:(半)个?)?(小时|钟头|分钟|刻钟)(?:以|之)?(后|前)$/.exec(rest);
  if (later && (later[1] || later[2])) {
    const unit = later[3] === "分钟" ? 1 : later[3] === "刻钟" ? 15 : 60;
    const amount = (later[1] ? AMOUNT(later[1]) : 0) + (later[2] ? 0.5 : 0);
    const wall = wallFrom(wallMinutes(now) + Math.round(amount * unit) * (later[4] === "后" ? 1 : -1));
    return { date: wall.slice(0, 10), time: wall.slice(11, 16) };
  }

  let date: DateText | null = null;
  const festival = festivalWords.find((name) => rest.includes(tidy(name)));
  if (festival) {
    date = findFestival(festival, today);
    rest = rest.replace(tidy(festival), "");
  } else {
    for (const reader of DATE_READERS) {
      const match = reader.pattern.exec(rest);
      if (!match) continue;
      date = reader.read(match, today);
      if (!date) return null;
      rest = `${rest.slice(0, match.index)} ${rest.slice(match.index + match[0].length)}`.trim();
      break;
    }
  }

  let minutes: number | null = null;
  const clock = CLOCK_TIME.exec(rest);
  const latin = clock ? null : LATIN_TIME.exec(rest);
  const period = clock || latin ? null : new RegExp(`(${PERIOD})`).exec(rest);
  if (clock) {
    const minute = clock[6] ? 30 : clock[4] ? Number(clock[4]) * 15 : Number(clock[5] ?? 0);
    if (clock[3] === ":" && clock[5] === undefined) return null;
    minutes = clockMinutes(clock[1] ?? clock[7], Number(clock[2]), minute, clock[3] === ":");
    if (minutes === null) return null;
  } else if (latin) minutes = clockMinutes(latin[2], Number(latin[1]), 0, false);
  else if (period) minutes = minutesOf(PERIOD_START[period[1]]);
  const used = clock ?? latin ?? period;
  if (used) rest = rest.replace(used[0], "");

  if (rest.replace(/[\s,、。的在于]/g, "") || (date === null && minutes === null)) return null;
  if (minutes !== null && minutes >= DAY_MINUTES) {
    return { date: addDays(date ?? today, 1), time: timeFrom(minutes - DAY_MINUTES) };
  }
  return { date, time: minutes === null ? null : timeFrom(minutes) };
}

/** “周一到周三”“下午 3 点到 5 点”“12月22日至28日”。只写了一个时间时返回 null。 */
export function readMomentRange(input: string, options: ReadOptions): MomentRange | null {
  const parts = input.split(/\s*(?:到|至|~|～|—+|–)\s*|\s+-\s+/).filter(Boolean);
  if (parts.length !== 2) return null;
  const start = readMoment(parts[0], options);
  if (!start) return null;
  const from = start.date ?? options.now.slice(0, 10);
  const end = readMoment(parts[1], { now: `${from}T${options.now.slice(11, 16)}` });
  if (!end) return null;
  const date = end.date ?? start.date;
  let time = end.time;
  if (start.time && time && !end.date && time <= start.time) {
    const later = minutesOf(time) + 720;
    if (later < DAY_MINUTES && later > minutesOf(start.time)) time = timeFrom(later);
  }
  return { start, end: { date, time } };
}

/** 只写了时刻时补上日期：今天还没过就是今天，过了就是明天。 */
export function settleMoment(moment: Moment, now: DateTimeText, time: TimeText = "09:00"): DateTimeText {
  if (moment.date) return joinDateTime(moment.date, moment.time ?? time);
  const today = now.slice(0, 10);
  const wall = joinDateTime(today, moment.time ?? time);
  return wall > now ? wall : joinDateTime(addDays(today, 1), moment.time ?? time);
}

export function readDateRange(input: string, options: ReadOptions): DateRange | null {
  const range = readMomentRange(input, options);
  if (!range?.start.date || !range.end.date || range.end.date < range.start.date) return null;
  return { start: range.start.date, end: range.end.date };
}

export function readTimeRange(input: string, options: ReadOptions): TimeRange | null {
  const range = readMomentRange(input, options);
  return range?.start.time && range.end.time ? { start: range.start.time, end: range.end.time } : null;
}

/** “90 分钟”“1.5 小时”“1 小时 30 分”“2h”“1:30”，返回分钟数。 */
export function readDuration(input: string): number | null {
  const text = tidy(input).replace(/\s/g, "");
  const clock = /^(\d+):([0-5]\d)$/.exec(text);
  if (clock) return Number(clock[1]) * 60 + Number(clock[2]);
  if (/^\d+$/.test(text)) return Number(text);
  const match = /^(?:(\d+(?:\.\d+)?|半)(?:天|d))?(?:(\d+(?:\.\d+)?|半)个?(半)?(?:小时|钟头|h)(半)?)?(?:(\d+)(?:分钟?|min|m)?)?$/.exec(text);
  if (!match || !match.slice(1).some(Boolean)) return null;
  const amount = (value: string | undefined) => (value ? AMOUNT(value) : 0);
  const half = match[3] || match[4] ? 0.5 : 0;
  return Math.round(amount(match[1]) * DAY_MINUTES + (amount(match[2]) + half) * 60 + Number(match[5] ?? 0));
}

export type MomentSuggestion = { key: string; label: string; description: string; moment: Moment };

export function describeMoment(w: CalendarWords, moment: Moment, now: DateTimeText, clock: Clock = 24): string {
  const today = now.slice(0, 10);
  const words: string[] = [];
  if (moment.date) {
    const near = relativeDay(w, moment.date, today);
    const sameYear = moment.date.slice(0, 4) === today.slice(0, 4);
    const date = formatDate(w, moment.date, sameYear ? "medium" : "full");
    words.push(near ? w.nearDate(near, date) : date);
  }
  if (moment.time) words.push(formatTime(w, moment.time, clock));
  return words.join(" ");
}

/** 输入框下面的候选。没输入时给几个常用的日子；读得懂时先放读出的结果。 */
export function suggestMoments(w: CalendarWords, input: string, options: ReadOptions & { clock?: Clock; withTime?: boolean }): MomentSuggestion[] {
  const { now, clock = 24, withTime = true } = options;
  const today = now.slice(0, 10);
  const query = input.trim();
  // 读得懂的是中文说法。别的语言下，候选直接写出读成了哪一刻。
  const make = (label: string, moment: Moment): MomentSuggestion => {
    const detail = describeMoment(w, moment, now, clock);
    return { key: `${label}|${moment.date}|${moment.time}`, label: w.locale.startsWith("zh") ? label : detail, moment, description: detail };
  };
  const common = ["今天", "明天", "后天", "这周五", "下周一", "月底", "下月初"];
  if (!query) {
    return common.map((label) => make(label, readMoment(label, options)!)).filter((item) => item.moment.date! >= today);
  }
  const found: MomentSuggestion[] = [];
  const add = (label: string, moment: Moment | null) => {
    if (!moment || (!withTime && !moment.date)) return;
    const plain = withTime ? moment : { date: moment.date, time: null };
    if (!found.some((item) => item.moment.date === plain.date && item.moment.time === plain.time)) found.push(make(label, plain));
  };
  const exact = readMoment(query, options);
  add(query, exact);
  // 没说上午下午时，另一种读法也列出来。
  const bare = /点/.test(query) && !/(?:^|\D)(?:1[3-9]|2[0-4])点|十[三四五六七八九]点|二十/.test(query);
  if (withTime && exact?.time && bare && !new RegExp(PERIOD).test(query)) {
    const minutes = minutesOf(exact.time);
    const other = minutes >= 720 ? minutes - 720 : minutes + 720;
    add(`${query}（${minutes >= 720 ? "上午" : "下午"}）`, { date: exact.date, time: timeFrom(other) });
  }
  if (exact?.date && !exact.time && withTime) {
    for (const time of ["09:00", "14:00", "18:00"]) add(`${query} ${formatTime(w, time, clock)}`, { date: exact.date, time });
  }
  if (!exact) {
    for (const label of [...common, "下周二", "下周三", "下周四", "下周五", "周末", "年底", ...festivalWords.slice(0, 12)]) {
      if (label.startsWith(query) || label.includes(query)) add(label, readMoment(label, options));
    }
    if (/^\d{1,2}$/.test(query)) {
      add(`${query} 日`, readMoment(`${query}日`, options));
      if (withTime) add(`${query} 点`, readMoment(`${query}点`, options));
      add(`${query} 天后`, readMoment(`${query}天后`, options));
    }
  }
  return found.slice(0, 7);
}
