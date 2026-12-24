/*
  农历、节气和节日。
  农历取自系统 Intl 的中国农历；节气由太阳黄经算出，精度约十几分钟，
  只有交节恰好贴着北京时间零点时才可能差一天。
  法定放假与调休每年由国务院公布，算不出来，由使用者通过 DayMark 传入。
*/
import { addDays, dayNumber, datePart, type DateText } from "./dates.ts";

export type LunarDate = {
  /** 干支纪年，例如“丙午” */
  year: string;
  /** 例如“十一月”“闰四月”“腊月” */
  month: string;
  /** 例如“初一”“十四” */
  day: string;
};

export type DayMark = {
  date: DateText;
  /** rest 休，work 班 */
  kind: "rest" | "work";
  name?: string;
};

const DAY = 86_400_000;
const formatter = new Intl.DateTimeFormat("zh-CN-u-ca-chinese", {
  timeZone: "UTC", year: "numeric", month: "long", day: "numeric",
});
const lunarCache = new Map<DateText, LunarDate>();

const UNITS = ["", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十"];

function lunarDayName(value: string): string {
  if (!/^\d+$/.test(value)) return value;
  const day = Number(value);
  if (day <= 10) return `初${UNITS[day]}`;
  if (day < 20) return `十${UNITS[day - 10]}`;
  if (day === 20) return "二十";
  if (day < 30) return `廿${UNITS[day - 20]}`;
  return "三十";
}

export function lunarOf(date: DateText): LunarDate {
  const cached = lunarCache.get(date);
  if (cached) return cached;
  const found: LunarDate = { year: "", month: "", day: "" };
  for (const part of formatter.formatToParts(dayNumber(date) * DAY)) {
    const type = part.type as string;
    if (type === "yearName") found.year = part.value;
    else if (type === "month") found.month = part.value.replace("十二月", "腊月").replace(/^一月$/, "正月");
    else if (type === "day") found.day = lunarDayName(part.value);
  }
  if (lunarCache.size > 4000) lunarCache.clear();
  lunarCache.set(date, found);
  return found;
}

/* ---------- 节气 ---------- */

/** 从黄经 0 度的春分开始，每 15 度一个。 */
const TERMS = [
  "春分", "清明", "谷雨", "立夏", "小满", "芒种", "夏至", "小暑", "大暑", "立秋", "处暑", "白露",
  "秋分", "寒露", "霜降", "立冬", "小雪", "大雪", "冬至", "小寒", "大寒", "立春", "雨水", "惊蛰",
] as const;

function sunLongitude(instant: number): number {
  const century = (instant - Date.UTC(2000, 0, 1, 12)) / DAY / 36_525;
  const radian = Math.PI / 180;
  const mean = 280.46646 + 36_000.76983 * century + 0.0003032 * century * century;
  const anomaly = (357.52911 + 35_999.05029 * century - 0.0001537 * century * century) * radian;
  const centre = (1.914602 - 0.004817 * century) * Math.sin(anomaly)
    + (0.019993 - 0.000101 * century) * Math.sin(2 * anomaly) + 0.000289 * Math.sin(3 * anomaly);
  const node = (125.04 - 1934.136 * century) * radian;
  const value = (mean + centre - 0.00569 - 0.00478 * Math.sin(node)) % 360;
  return value < 0 ? value + 360 : value;
}

export function solarTermOf(date: DateText): string | null {
  const start = dayNumber(date) * DAY - 8 * 3_600_000;
  const before = Math.floor(sunLongitude(start) / 15);
  const after = Math.floor(sunLongitude(start + DAY) / 15);
  return before === after ? null : TERMS[after % 24];
}

/* ---------- 节日 ---------- */

const LUNAR_FESTIVALS: Record<string, string> = {
  正月初一: "春节", 正月十五: "元宵节", 五月初五: "端午节", 七月初七: "七夕", 七月十五: "中元节",
  八月十五: "中秋节", 九月初九: "重阳节", 腊月初八: "腊八节",
};

const SOLAR_FESTIVALS: Record<string, string> = {
  "1-1": "元旦", "2-14": "情人节", "3-8": "妇女节", "3-12": "植树节", "5-1": "劳动节", "5-4": "青年节",
  "6-1": "儿童节", "7-1": "建党节", "8-1": "建军节", "9-10": "教师节", "10-1": "国庆节", "12-25": "圣诞节",
};

export function festivalsOf(date: DateText): string[] {
  const names: string[] = [];
  const lunar = lunarOf(date);
  const traditional = LUNAR_FESTIVALS[lunar.month + lunar.day];
  if (traditional) names.push(traditional);
  else if (lunar.month.endsWith("腊月")) {
    const next = lunarOf(addDays(date, 1));
    if (next.month === "正月" && next.day === "初一") names.push("除夕");
  }
  const { month, day } = datePart(date);
  const solar = SOLAR_FESTIVALS[`${month}-${day}`];
  if (solar) names.push(solar);
  return names;
}

export type DayNote = { text: string; kind: "festival" | "term" | "month" | "day" };

/** 日期格里只有一行小字的位置：先节日，再节气，再农历月名，最后农历日。 */
export function dayNote(date: DateText): DayNote {
  const [festival] = festivalsOf(date);
  if (festival) return { text: festival, kind: "festival" };
  const term = solarTermOf(date);
  if (term) return { text: term, kind: "term" };
  const lunar = lunarOf(date);
  return lunar.day === "初一" ? { text: lunar.month, kind: "month" } : { text: lunar.day, kind: "day" };
}

const FESTIVAL_NAMES = [...Object.values(LUNAR_FESTIVALS), ...Object.values(SOLAR_FESTIVALS), "除夕"];

/** 从 from 起往后找这个节日。认“中秋”也认“中秋节”。 */
export function findFestival(name: string, from: DateText): DateText | null {
  const wanted = name.replace(/节$/, "");
  const official = FESTIVAL_NAMES.find((item) => item.replace(/节$/, "") === wanted || item === name);
  const term = TERMS.find((item) => item === name);
  if (!official && !term) return null;
  for (let step = 0; step < 400; step += 1) {
    const date = addDays(from, step);
    if (official ? festivalsOf(date).includes(official) : solarTermOf(date) === term) return date;
  }
  return null;
}

export const festivalWords: readonly string[] = [
  ...FESTIVAL_NAMES, ...FESTIVAL_NAMES.map((name) => name.replace(/节$/, "")).filter((name) => name.length > 1), ...TERMS,
].sort((a, b) => b.length - a.length);
