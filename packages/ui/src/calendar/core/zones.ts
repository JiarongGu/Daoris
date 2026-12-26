/*
  时区换算。时区资料来自系统的 Intl，不随包携带。
  夏令时切换有两种特殊的墙上时间：拨快时跳过的（gap），拨慢时出现两次的（overlap）。
*/
import type { CalendarWords } from "../words.ts";
import { type DateText, type DateTimeText } from "./dates.ts";

const MINUTE = 60_000;
const DAY = 86_400_000;
const formatters = new Map<string, Intl.DateTimeFormat>();

function formatterOf(zone: string): Intl.DateTimeFormat {
  let formatter = formatters.get(zone);
  if (!formatter) {
    formatter = new Intl.DateTimeFormat("en-US", {
      timeZone: zone, hourCycle: "h23", year: "numeric", month: "2-digit", day: "2-digit",
      hour: "2-digit", minute: "2-digit", second: "2-digit",
    });
    formatters.set(zone, formatter);
  }
  return formatter;
}

export function localZone(): string {
  return new Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";
}

export function isZone(zone: string): boolean {
  try {
    formatterOf(zone);
    return true;
  } catch {
    return false;
  }
}

/** 那一刻该时区比 UTC 快多少分钟。上海是 480，纽约冬天是 -300。 */
export function offsetAt(instant: number, zone: string): number {
  const parts: Record<string, number> = {};
  for (const part of formatterOf(zone).formatToParts(instant)) {
    if (part.type !== "literal") parts[part.type] = Number(part.value);
  }
  const wall = Date.UTC(parts.year, parts.month - 1, parts.day, parts.hour, parts.minute, parts.second);
  return Math.round((wall - Math.floor(instant / 1000) * 1000) / MINUTE);
}

export function toWall(instant: number, zone: string): DateTimeText {
  return new Date(instant + offsetAt(instant, zone) * MINUTE).toISOString().slice(0, 16);
}

export type WallStatus = "normal" | "gap" | "overlap";

function candidates(wall: DateTimeText, zone: string): { guess: number; before: number; instants: number[] } {
  const guess = Date.parse(`${wall}:00Z`);
  const before = offsetAt(guess - DAY, zone);
  const after = offsetAt(guess + DAY, zone);
  const instants = [...new Set([before, after])]
    .map((offset) => guess - offset * MINUTE)
    .filter((instant) => toWall(instant, zone) === wall)
    .sort((a, b) => a - b);
  return { guess, before, instants };
}

/**
 * 墙上时间落到真实时刻（毫秒）。
 * 出现两次时默认取较早的一次；被跳过时顺延同样的长度，02:30 会落在 03:30。
 */
export function toInstant(wall: DateTimeText, zone: string, choose: "earlier" | "later" = "earlier"): number {
  const { guess, before, instants } = candidates(wall, zone);
  if (!instants.length) return guess - before * MINUTE;
  return choose === "later" ? instants[instants.length - 1] : instants[0];
}

export function wallStatus(wall: DateTimeText, zone: string): WallStatus {
  const { instants } = candidates(wall, zone);
  return instants.length === 0 ? "gap" : instants.length === 1 ? "normal" : "overlap";
}

export function convertWall(wall: DateTimeText, from: string, to: string): DateTimeText {
  return from === to ? wall : toWall(toInstant(wall, from), to);
}

export function todayIn(zone: string, instant: number = Date.now()): DateText {
  return toWall(instant, zone).slice(0, 10);
}

/** UTC+8、UTC-3:30、UTC */
export function offsetLabel(minutes: number): string {
  if (minutes === 0) return "UTC";
  const size = Math.abs(minutes);
  const rest = size % 60;
  return `UTC${minutes > 0 ? "+" : "-"}${Math.floor(size / 60)}${rest ? `:${String(rest).padStart(2, "0")}` : ""}`;
}

/* ---------- 名字与搜索 ---------- */

/** 时区编号、中文城市名、搜索时也认得的词。 */
const CITIES: readonly (readonly [zone: string, city: string, words: string])[] = [
  ["Asia/Shanghai", "上海", "北京 中国 广州 深圳 杭州 成都 beijing china shanghai"],
  ["Asia/Urumqi", "乌鲁木齐", "新疆 中国"],
  ["Asia/Hong_Kong", "香港", "中国 hongkong hk"],
  ["Asia/Macau", "澳门", "中国"],
  ["Asia/Taipei", "台北", "中国 台湾"],
  ["Asia/Tokyo", "东京", "日本 大阪 japan"],
  ["Asia/Seoul", "首尔", "韩国 korea"],
  ["Asia/Pyongyang", "平壤", "朝鲜"],
  ["Asia/Singapore", "新加坡", "singapore"],
  ["Asia/Kuala_Lumpur", "吉隆坡", "马来西亚 malaysia"],
  ["Asia/Bangkok", "曼谷", "泰国 thailand"],
  ["Asia/Ho_Chi_Minh", "胡志明市", "越南 河内 西贡 vietnam saigon"],
  ["Asia/Jakarta", "雅加达", "印度尼西亚 印尼 indonesia"],
  ["Asia/Manila", "马尼拉", "菲律宾 philippines"],
  ["Asia/Yangon", "仰光", "缅甸 myanmar"],
  ["Asia/Dhaka", "达卡", "孟加拉"],
  ["Asia/Kolkata", "加尔各答", "印度 新德里 孟买 班加罗尔 india delhi mumbai"],
  ["Asia/Kathmandu", "加德满都", "尼泊尔 nepal"],
  ["Asia/Karachi", "卡拉奇", "巴基斯坦 pakistan"],
  ["Asia/Tashkent", "塔什干", "乌兹别克斯坦"],
  ["Asia/Almaty", "阿拉木图", "哈萨克斯坦"],
  ["Asia/Kabul", "喀布尔", "阿富汗"],
  ["Asia/Dubai", "迪拜", "阿联酋 阿布扎比 uae"],
  ["Asia/Tehran", "德黑兰", "伊朗 iran"],
  ["Asia/Riyadh", "利雅得", "沙特 saudi"],
  ["Asia/Jerusalem", "耶路撒冷", "以色列 特拉维夫 israel"],
  ["Asia/Ulaanbaatar", "乌兰巴托", "蒙古"],
  ["Asia/Vladivostok", "符拉迪沃斯托克", "海参崴 俄罗斯"],
  ["Europe/London", "伦敦", "英国 uk britain"],
  ["Europe/Dublin", "都柏林", "爱尔兰 ireland"],
  ["Europe/Lisbon", "里斯本", "葡萄牙 portugal"],
  ["Europe/Paris", "巴黎", "法国 france"],
  ["Europe/Berlin", "柏林", "德国 慕尼黑 法兰克福 germany"],
  ["Europe/Amsterdam", "阿姆斯特丹", "荷兰 netherlands"],
  ["Europe/Brussels", "布鲁塞尔", "比利时"],
  ["Europe/Zurich", "苏黎世", "瑞士 日内瓦 switzerland"],
  ["Europe/Vienna", "维也纳", "奥地利"],
  ["Europe/Madrid", "马德里", "西班牙 巴塞罗那 spain"],
  ["Europe/Rome", "罗马", "意大利 米兰 italy"],
  ["Europe/Prague", "布拉格", "捷克"],
  ["Europe/Warsaw", "华沙", "波兰 poland"],
  ["Europe/Budapest", "布达佩斯", "匈牙利"],
  ["Europe/Copenhagen", "哥本哈根", "丹麦"],
  ["Europe/Stockholm", "斯德哥尔摩", "瑞典 sweden"],
  ["Europe/Oslo", "奥斯陆", "挪威 norway"],
  ["Europe/Helsinki", "赫尔辛基", "芬兰 finland"],
  ["Europe/Athens", "雅典", "希腊 greece"],
  ["Europe/Istanbul", "伊斯坦布尔", "土耳其 turkey"],
  ["Europe/Kyiv", "基辅", "乌克兰 ukraine"],
  ["Europe/Moscow", "莫斯科", "俄罗斯 russia"],
  ["Africa/Cairo", "开罗", "埃及 egypt"],
  ["Africa/Johannesburg", "约翰内斯堡", "南非 south africa"],
  ["Africa/Lagos", "拉各斯", "尼日利亚 nigeria"],
  ["Africa/Nairobi", "内罗毕", "肯尼亚 kenya"],
  ["Africa/Casablanca", "卡萨布兰卡", "摩洛哥"],
  ["America/New_York", "纽约", "美国东部 华盛顿 波士顿 et est edt usa"],
  ["America/Chicago", "芝加哥", "美国中部 达拉斯 休斯敦 ct cst usa"],
  ["America/Denver", "丹佛", "美国山地 mt mst usa"],
  ["America/Phoenix", "凤凰城", "亚利桑那 usa"],
  ["America/Los_Angeles", "洛杉矶", "美国西部 旧金山 西雅图 硅谷 pt pst pdt usa"],
  ["America/Anchorage", "安克雷奇", "阿拉斯加"],
  ["Pacific/Honolulu", "檀香山", "夏威夷 火奴鲁鲁 hawaii"],
  ["America/Toronto", "多伦多", "加拿大 渥太华 canada"],
  ["America/Vancouver", "温哥华", "加拿大 canada"],
  ["America/Halifax", "哈利法克斯", "加拿大 大西洋"],
  ["America/St_Johns", "圣约翰斯", "加拿大 纽芬兰"],
  ["America/Mexico_City", "墨西哥城", "mexico"],
  ["America/Bogota", "波哥大", "哥伦比亚"],
  ["America/Lima", "利马", "秘鲁"],
  ["America/Santiago", "圣地亚哥", "智利 chile"],
  ["America/Sao_Paulo", "圣保罗", "巴西 里约 brazil"],
  ["America/Argentina/Buenos_Aires", "布宜诺斯艾利斯", "阿根廷 argentina"],
  ["Australia/Sydney", "悉尼", "澳大利亚 堪培拉 australia"],
  ["Australia/Melbourne", "墨尔本", "澳大利亚 australia"],
  ["Australia/Brisbane", "布里斯班", "澳大利亚 昆士兰"],
  ["Australia/Adelaide", "阿德莱德", "澳大利亚"],
  ["Australia/Darwin", "达尔文", "澳大利亚"],
  ["Australia/Perth", "珀斯", "澳大利亚 西澳"],
  ["Pacific/Auckland", "奥克兰", "新西兰 惠灵顿 new zealand"],
  ["Pacific/Fiji", "斐济", "fiji"],
  ["Atlantic/Reykjavik", "雷克雅未克", "冰岛 iceland"],
  ["UTC", "协调世界时", "utc gmt 格林尼治 世界时"],
];

/** 有些浏览器仍给出旧名字，统一到新名字，免得同一个城市出现两次。 */
const RENAMED: Record<string, string> = {
  "Asia/Calcutta": "Asia/Kolkata", "Asia/Katmandu": "Asia/Kathmandu", "Asia/Rangoon": "Asia/Yangon",
  "Asia/Saigon": "Asia/Ho_Chi_Minh", "Europe/Kiev": "Europe/Kyiv", "America/Buenos_Aires": "America/Argentina/Buenos_Aires",
  "Asia/Chongqing": "Asia/Shanghai", "Etc/UTC": "UTC", "Etc/GMT": "UTC", GMT: "UTC",
};

const cities = new Map(CITIES.map(([zone, city, words]) => [zone, { city, words }]));
/** 旧名字换成新名字，其余原样返回。 */
export const canonicalZone = (zone: string): string => RENAMED[zone] ?? zone;

/** 城市的叫法。英文直接取时区名字里的城市。 */
export function zoneCity(w: CalendarWords, zone: string): string {
  return (w.locale.startsWith("zh") ? cities.get(canonicalZone(zone))?.city : undefined) ?? zone.split("/").pop()!.replaceAll("_", " ");
}

/** 系统给出的正式名称，例如“中国标准时间”。 */
export function zoneTitle(w: CalendarWords, zone: string, instant: number = Date.now()): string {
  try {
    const parts = new Intl.DateTimeFormat(w.locale, { timeZone: zone, timeZoneName: "long" }).formatToParts(instant);
    return parts.find((part) => part.type === "timeZoneName")?.value ?? zone;
  } catch {
    return zone;
  }
}

export type ZoneEntry = { zone: string; city: string; title: string; offset: number; known: boolean; search: string };

let listed: { hour: number; locale: string; entries: ZoneEntry[] } | null = null;

/** 全部时区，按偏移从西到东排。偏移会随夏令时变，所以按小时缓存。 */
export function listZones(w: CalendarWords, instant: number = Date.now()): ZoneEntry[] {
  const hour = Math.floor(instant / 3_600_000);
  if (listed?.hour === hour && listed.locale === w.locale) return listed.entries;
  const zones = new Set([...cities.keys(), ...Intl.supportedValuesOf("timeZone").map(canonicalZone)]);
  const entries: ZoneEntry[] = [];
  for (const zone of zones) {
    if (!isZone(zone)) continue;
    const offset = offsetAt(instant, zone);
    const city = zoneCity(w, zone);
    const title = zoneTitle(w, zone, instant);
    const words = cities.get(zone)?.words ?? "";
    entries.push({
      zone, city, title, offset, known: cities.has(zone),
      search: `${zone.replaceAll("_", " ")} ${zone} ${city} ${cities.get(zone)?.city ?? ""} ${title} ${words} ${offsetLabel(offset)}`.toLowerCase(),
    });
  }
  entries.sort((a, b) => a.offset - b.offset || Number(b.known) - Number(a.known) || a.zone.localeCompare(b.zone, "en"));
  listed = { hour, locale: w.locale, entries };
  return entries;
}

/** 空格分开的每个词都要命中。常见城市排在前面。 */
export function searchZones(w: CalendarWords, query: string, entries: ZoneEntry[] = listZones(w)): ZoneEntry[] {
  const words = query.trim().toLowerCase().replace(/^gmt(?=[+-])/, "utc").split(/\s+/).filter(Boolean);
  if (!words.length) return entries;
  const rank = (entry: ZoneEntry) =>
    entry.city.toLowerCase().startsWith(words[0]) ? 0 : entry.known ? 1 : 2;
  return entries
    .filter((entry) => words.every((word) => entry.search.includes(word)))
    .sort((a, b) => rank(a) - rank(b) || a.offset - b.offset);
}
