import { daysBetween as daysApart, formatBytes, formatClock as clockOf, toTime } from "../foundation/format.ts";
import type { FileEntry, FileGrouping, FileKind, FileSort, FileTime } from "./types.ts";

/* ---------- 大小、速度、时间 ---------- */

export { formatBytes };

export function formatSpeed(bytesPerSecond: number | undefined): string {
  return bytesPerSecond === undefined || bytesPerSecond <= 0 ? "—" : `${formatBytes(bytesPerSecond)}/秒`;
}

/** 还要多久。只给人能用的精度：不到一分钟按十秒取整，再长按分钟。 */
export function formatRemaining(seconds: number | undefined): string {
  if (seconds === undefined || !Number.isFinite(seconds) || seconds < 0) return "";
  if (seconds < 5) return "马上好";
  if (seconds < 55) return `剩 ${Math.ceil(seconds / 10) * 10} 秒`;
  const minutes = Math.round(seconds / 60);
  if (minutes < 60) return `剩 ${Math.max(1, minutes)} 分钟`;
  const hours = Math.floor(minutes / 60);
  if (hours >= 24) return "剩一天以上";
  const rest = minutes % 60;
  return rest === 0 ? `剩 ${hours} 小时` : `剩 ${hours} 小时 ${rest} 分`;
}

/** 影音时长：75 → "1:15"。 */
export function formatClock(seconds: number | undefined): string {
  return seconds === undefined || !Number.isFinite(seconds) ? "" : clockOf(seconds);
}

export function toDate(value: FileTime | undefined): Date | null {
  if (value === undefined) return null;
  const date = new Date(toTime(value));
  return Number.isNaN(date.getTime()) ? null : date;
}

const two = (value: number) => String(value).padStart(2, "0");
export { daysApart };

/** 列表里的时间：刚刚、几分钟前、今天、昨天、同年只写月日。 */
export function formatWhen(value: FileTime | undefined, now: FileTime = Date.now()): string {
  const date = toDate(value);
  const base = toDate(now) ?? new Date();
  if (!date) return "—";
  const clock = `${two(date.getHours())}:${two(date.getMinutes())}`;
  const seconds = (base.getTime() - date.getTime()) / 1000;
  if (seconds >= 0 && seconds < 60) return "刚刚";
  if (seconds >= 0 && seconds < 3600) return `${Math.floor(seconds / 60)} 分钟前`;
  const days = daysApart(date, base);
  if (days === 0) return `今天 ${clock}`;
  if (days === 1) return `昨天 ${clock}`;
  if (days === -1) return `明天 ${clock}`;
  const day = `${date.getMonth() + 1}月${date.getDate()}日`;
  return date.getFullYear() === base.getFullYear() ? `${day} ${clock}` : `${date.getFullYear()}年${day}`;
}

/** 完整时间，用在提示和明细里。 */
export function formatFullTime(value: FileTime | undefined): string {
  const date = toDate(value);
  if (!date) return "—";
  return `${date.getFullYear()}年${date.getMonth() + 1}月${date.getDate()}日 ${two(date.getHours())}:${two(date.getMinutes())}`;
}

/** 时间线上的日期标题。 */
export function formatDay(value: FileTime, now: FileTime = Date.now()): string {
  const date = toDate(value);
  const base = toDate(now) ?? new Date();
  if (!date) return "时间不详";
  const days = daysApart(date, base);
  if (days === 0) return "今天";
  if (days === 1) return "昨天";
  const week = `周${"日一二三四五六"[date.getDay()]}`;
  const day = `${date.getMonth() + 1}月${date.getDate()}日`;
  return date.getFullYear() === base.getFullYear() ? `${day} ${week}` : `${date.getFullYear()}年${day}`;
}

export function formatTimeOfDay(value: FileTime | undefined): string {
  const date = toDate(value);
  return date ? `${two(date.getHours())}:${two(date.getMinutes())}` : "";
}

/* ---------- 名字 ---------- */

const doubled = new Set(["tar.gz", "tar.xz", "tar.bz2", "tar.zst", "d.ts"]);

/** 拆出主名和扩展名，扩展名带点。".gitignore" 这类没有扩展名。 */
export function splitName(name: string): { stem: string; extension: string } {
  const lower = name.toLowerCase();
  for (const pair of doubled) {
    if (lower.endsWith(`.${pair}`) && name.length > pair.length + 1) {
      const at = name.length - pair.length - 1;
      return { stem: name.slice(0, at), extension: name.slice(at) };
    }
  }
  const at = name.lastIndexOf(".");
  if (at <= 0 || at === name.length - 1) return { stem: name, extension: "" };
  return { stem: name.slice(0, at), extension: name.slice(at) };
}

const kindsByExtension: Record<Exclude<FileKind, "folder" | "other">, string> = {
  image: "png jpg jpeg gif webp avif bmp tif tiff heic heif svg ico raw cr2 nef arw dng",
  video: "mp4 mov mkv webm avi m4v ogv wmv flv mpg mpeg",
  audio: "mp3 wav flac aac m4a ogg opus wma aiff mid midi",
  document: "doc docx odt rtf pages wps",
  pdf: "pdf",
  sheet: "xls xlsx csv tsv ods numbers et",
  slides: "ppt pptx odp key dps",
  text: "txt md markdown log rst tex srt vtt env diff patch",
  code: "ts tsx js jsx mjs cjs json jsonc html htm css scss less py rb go rs java kt swift dart c h cpp hpp cs php sh ps1 bat sql yml yaml toml xml ini vue svelte lua r gradle csproj props sln dockerfile d.ts",
  design: "psd ai sketch fig xd indd eps afdesign afphoto kra procreate",
  model: "obj fbx gltf glb stl blend usd usdz dae 3ds step",
  font: "ttf otf woff woff2 ttc",
  archive: "zip rar 7z tar gz xz bz2 zst tar.gz tar.xz tar.bz2 tar.zst iso dmg",
};

const kindByExtension = new Map<string, FileKind>(
  Object.entries(kindsByExtension).flatMap(([kind, list]) => list.split(" ").map((ext) => [ext, kind as FileKind] as const)),
);

const kindsByMime = new Set<FileKind>(["image", "video", "audio", "font", "text"]);

/** 先看扩展名，认不出再看 MIME 类型：.ts 在系统里常被当成视频。 */
export function inferKind(name: string, mime?: string): FileKind {
  const { stem, extension } = splitName(name);
  // ".env" 这类整个名字就是类型
  const known = kindByExtension.get((extension || (stem.startsWith(".") ? stem : "")).slice(1).toLowerCase());
  if (known) return known;
  if (mime === "application/pdf") return "pdf";
  const family = mime?.split("/")[0] as FileKind | undefined;
  return family && kindsByMime.has(family) ? family : "other";
}

export function kindOf(entry: Pick<FileEntry, "name" | "kind">): FileKind {
  return entry.kind ?? inferKind(entry.name);
}

const kindNames: Record<FileKind, string> = {
  folder: "文件夹",
  image: "图片",
  video: "视频",
  audio: "音频",
  document: "文档",
  pdf: "PDF",
  sheet: "表格",
  slides: "演示文稿",
  text: "文本",
  code: "代码",
  design: "设计稿",
  model: "三维模型",
  font: "字体",
  archive: "压缩包",
  other: "其他",
};

export function kindLabel(kind: FileKind): string {
  return kindNames[kind];
}

/** 明细里的类型：图片会带上格式，例如 "PNG 图片"。 */
export function describeKind(entry: Pick<FileEntry, "name" | "kind">): string {
  const kind = kindOf(entry);
  if (kind === "folder" || kind === "pdf") return kindNames[kind];
  const extension = splitName(entry.name).extension.slice(1).toUpperCase();
  if (!extension) return kind === "other" ? "文件" : kindNames[kind];
  return kind === "other" ? `${extension} 文件` : `${extension} ${kindNames[kind]}`;
}

const reserved = /^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\..*)?$/i;

/** 名字能不能用。能用返回 null，不能用返回一句告诉人怎么改的话。 */
export function checkName(name: string, taken: readonly string[] = []): string | null {
  const trimmed = name.trim();
  if (trimmed === "") return "名字不能空着";
  const bad = trimmed.match(/[\\/:*?"<>|]/);
  if (bad) return `名字里不能有 ${bad[0]}`;
  if (/[\u0000-\u001f]/.test(trimmed)) return "名字里有看不见的控制字符";
  if (/\.$/.test(trimmed)) return "名字不能以句点结尾";
  if (reserved.test(trimmed)) return `“${trimmed}”是系统保留的名字`;
  if (trimmed.length > 200) return `名字太长，最多 200 个字，现在 ${trimmed.length} 个`;
  const lower = trimmed.toLocaleLowerCase();
  if (taken.some((other) => other.toLocaleLowerCase() === lower)) return `这里已经有“${trimmed}”了`;
  return null;
}

/** 重名时补序号："海报.png" → "海报 (2).png"。 */
export function uniqueName(name: string, taken: readonly string[]): string {
  const used = new Set(taken.map((other) => other.toLocaleLowerCase()));
  if (!used.has(name.toLocaleLowerCase())) return name;
  const { stem, extension } = splitName(name);
  const base = stem.replace(/ \(\d+\)$/, "");
  for (let n = 2; ; n += 1) {
    const next = `${base} (${n})${extension}`;
    if (!used.has(next.toLocaleLowerCase())) return next;
  }
}

/* ---------- 排序、分组、筛选 ---------- */

const collator = new Intl.Collator("zh-Hans", { numeric: true, sensitivity: "base" });

/** 自然顺序："图2" 在 "图10" 前面，汉字按拼音。 */
export function compareNames(a: string, b: string): number {
  return collator.compare(a, b);
}

const time = (value: FileTime | undefined) => toDate(value)?.getTime() ?? 0;

/** 文件夹总在前面；相同的再按名字排，所以结果稳定。 */
export function sortEntries(entries: readonly FileEntry[], sort: FileSort): FileEntry[] {
  if (sort.key === "manual") return [...entries];
  const sign = sort.direction === "asc" ? 1 : -1;
  return [...entries].sort((a, b) => {
    const folders = Number(kindOf(b) === "folder") - Number(kindOf(a) === "folder");
    if (folders !== 0) return folders;
    let order = 0;
    if (sort.key === "modified") order = time(a.modifiedAt) - time(b.modifiedAt);
    else if (sort.key === "created") order = time(a.createdAt) - time(b.createdAt);
    else if (sort.key === "size") order = (a.size ?? a.count ?? 0) - (b.size ?? b.count ?? 0);
    else if (sort.key === "kind") order = compareNames(describeKind(a), describeKind(b));
    else if (sort.key === "owner") order = compareNames(a.owner ?? "", b.owner ?? "");
    return order !== 0 ? order * sign : compareNames(a.name, b.name) * (sort.key === "name" ? sign : 1);
  });
}

/** 按空格分开的每个词都要出现。名字、标签、附加文字都算。 */
export function matchesQuery(entry: FileEntry, query: string): boolean {
  const words = query.trim().toLocaleLowerCase().split(/\s+/).filter(Boolean);
  if (words.length === 0) return true;
  const text = [entry.name, entry.searchText ?? "", ...(entry.tags ?? []).map((tag) => tag.label)].join(" ").toLocaleLowerCase();
  return words.every((word) => text.includes(word));
}

export interface FileGroup {
  id: string;
  label: string;
  entries: FileEntry[];
}

const kindOrder = Object.keys(kindNames) as FileKind[];

/** 分组不改变组内的先后。 */
export function groupEntries(entries: readonly FileEntry[], by: FileGrouping, now: FileTime = Date.now()): FileGroup[] {
  if (by === "none") return [{ id: "all", label: "", entries: [...entries] }];
  const base = toDate(now) ?? new Date();
  const found = new Map<string, FileGroup & { rank: number }>();
  for (const entry of entries) {
    let id: string;
    let label: string;
    let rank: number;
    if (by === "kind") {
      const kind = kindOf(entry);
      id = kind;
      label = kindNames[kind];
      rank = kindOrder.indexOf(kind);
    } else if (by === "owner") {
      id = entry.owner ?? "";
      label = entry.owner ?? "没有署名";
      rank = entry.owner ? 0 : 1;
    } else {
      const date = toDate(entry.modifiedAt);
      const days = date ? daysApart(date, base) : Infinity;
      if (days <= 0) [id, label, rank] = ["today", "今天", 0];
      else if (days === 1) [id, label, rank] = ["yesterday", "昨天", 1];
      else if (days < 7) [id, label, rank] = ["week", "过去七天", 2];
      else if (days < 30) [id, label, rank] = ["month", "过去三十天", 3];
      else if (days === Infinity) [id, label, rank] = ["unknown", "时间不详", 5];
      else [id, label, rank] = ["earlier", "更早", 4];
    }
    const group = found.get(id);
    if (group) group.entries.push(entry);
    else found.set(id, { id, label, rank, entries: [entry] });
  }
  return [...found.values()]
    .sort((a, b) => a.rank - b.rank || compareNames(a.label, b.label))
    .map(({ id, label, entries: list }) => ({ id, label, entries: list }));
}

/** 一句话说清选了什么："3 项，含 1 个文件夹 · 12.4 MB"。 */
export function describeSelection(entries: readonly FileEntry[]): string {
  const folders = entries.filter((entry) => kindOf(entry) === "folder").length;
  const files = entries.length - folders;
  const bytes = entries.reduce((sum, entry) => sum + (entry.size ?? 0), 0);
  const what =
    folders === 0 ? `${files} 个文件` : files === 0 ? `${folders} 个文件夹` : `${entries.length} 项，含 ${folders} 个文件夹`;
  return bytes > 0 ? `${what} · ${formatBytes(bytes)}` : what;
}

/* ---------- 接受哪些文件 ---------- */

/** 与 input 的 accept 同一写法：".png,image/*,application/pdf"。 */
export function matchesAccept(file: { name: string; type?: string }, accept: string | undefined): boolean {
  const rules = (accept ?? "").split(",").map((rule) => rule.trim().toLowerCase()).filter(Boolean);
  if (rules.length === 0) return true;
  const name = file.name.toLowerCase();
  const type = (file.type ?? "").toLowerCase();
  return rules.some((rule) => {
    if (rule.startsWith(".")) return name.endsWith(rule);
    if (rule.endsWith("/*")) {
      const family = rule.slice(0, -1);
      return type ? type.startsWith(family) : inferKind(name) === family.slice(0, -1);
    }
    return type === rule;
  });
}

/** 只看这一个文件自己：类型不对、是空的、太大，都没问题返回 null。重复和个数要看别的文件，由收的一方判断。 */
export function refusalOf(
  file: { name: string; type?: string; size: number },
  { accept, maxSize = Infinity, allowEmpty }: { accept?: string | undefined; maxSize?: number | undefined; allowEmpty?: boolean | undefined },
): "type" | "empty" | "size" | null {
  if (!matchesAccept(file, accept)) return "type";
  if (file.size === 0 && !allowEmpty) return "empty";
  return file.size > maxSize ? "size" : null;
}

/** 把 accept 写成人看的话："PNG、JPG、图片"。 */
export function describeAccept(accept: string | undefined): string {
  const families: Record<string, string> = { "image/*": "图片", "video/*": "视频", "audio/*": "音频", "text/*": "文本", "font/*": "字体" };
  return (accept ?? "")
    .split(",")
    .map((rule) => rule.trim())
    .filter(Boolean)
    .map((rule) => families[rule.toLowerCase()] ?? (rule.startsWith(".") ? rule.slice(1).toUpperCase() : (rule.split("/")[1] ?? rule).toUpperCase()))
    .filter((label, index, all) => all.indexOf(label) === index)
    .join("、");
}
