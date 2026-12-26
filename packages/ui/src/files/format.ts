import { clockTime, daysBetween as daysApart, formatBytes, formatClock as clockOf, fullTime, toTime } from "../foundation/format.ts";
import { relativeTime } from "../foundation/time.tsx";
import type { FileWords } from "./words.ts";
import type { FileEntry, FileGrouping, FileKind, FileSort, FileTime } from "./types.ts";

/* ---------- 大小、速度、时间 ---------- */

export { formatBytes };

export function formatSpeed(w: FileWords, bytesPerSecond: number | undefined): string {
  return bytesPerSecond === undefined || bytesPerSecond <= 0 ? "—" : w.perSecond(formatBytes(bytesPerSecond));
}

/** 还要多久。只给人能用的精度：不到一分钟按十秒取整，再长按分钟。 */
export function formatRemaining(w: FileWords, seconds: number | undefined): string {
  if (seconds === undefined || !Number.isFinite(seconds) || seconds < 0) return "";
  if (seconds < 5) return w.almost;
  if (seconds < 55) return w.secondsLeft(Math.ceil(seconds / 10) * 10);
  const minutes = Math.round(seconds / 60);
  if (minutes < 60) return w.minutesLeft(Math.max(1, minutes));
  const hours = Math.floor(minutes / 60);
  if (hours >= 24) return w.overADay;
  const rest = minutes % 60;
  return rest === 0 ? w.hoursLeft(hours) : w.hoursMinutes(hours, rest);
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

export { daysApart };

export const formatWhen = (w: FileWords, value: FileTime | undefined, now: FileTime = Date.now()): string => value === undefined ? "—" : relativeTime(value, toTime(now), w) || "—";

/** 完整时间，用在提示和明细里。 */
export const formatFullTime = (w: FileWords, value: FileTime | undefined): string => value === undefined ? "—" : fullTime(value, w.locale) || "—";

export const formatTimeOfDay = (w: FileWords, value: FileTime | undefined): string => value === undefined ? "" : clockTime(value, w.locale);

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

const kindNames = (w: FileWords): Record<FileKind, string> => ({
  folder: w.folder,
  image: w.picture,
  video: w.video,
  audio: w.audio,
  document: w.document,
  pdf: "PDF",
  sheet: w.sheet,
  slides: w.slides,
  text: w.text,
  code: w.code,
  design: w.design,
  model: w.model,
  font: w.font,
  archive: w.archive,
  other: w.other,
});

export function kindLabel(w: FileWords, kind: FileKind): string {
  return kindNames(w)[kind];
}

/** 明细里的类型：图片会带上格式，例如 "PNG 图片"。 */
export function describeKind(w: FileWords, entry: Pick<FileEntry, "name" | "kind">): string {
  const kind = kindOf(entry);
  if (kind === "folder" || kind === "pdf") return kindNames(w)[kind];
  const extension = splitName(entry.name).extension.slice(1).toUpperCase();
  if (!extension) return kind === "other" ? w.file : kindNames(w)[kind];
  return kind === "other" ? w.fileOf(extension) : `${extension} ${kindNames(w)[kind]}`;
}

const reserved = /^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\..*)?$/i;

/** 名字能不能用。能用返回 null，不能用返回一句告诉人怎么改的话。 */
export function checkName(w: FileWords, name: string, taken: readonly string[] = []): string | null {
  const trimmed = name.trim();
  if (trimmed === "") return w.nameEmpty;
  const bad = trimmed.match(/[\\/:*?"<>|]/);
  if (bad) return w.nameBad(bad[0]);
  if (/[\u0000-\u001f]/.test(trimmed)) return w.nameControl;
  if (/\.$/.test(trimmed)) return w.nameDot;
  if (reserved.test(trimmed)) return w.nameReserved(trimmed);
  if (trimmed.length > 200) return w.nameLong(trimmed.length);
  const lower = trimmed.toLocaleLowerCase();
  if (taken.some((other) => other.toLocaleLowerCase() === lower)) return w.nameHere(trimmed);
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
export function sortEntries(w: FileWords, entries: readonly FileEntry[], sort: FileSort): FileEntry[] {
  if (sort.key === "manual") return [...entries];
  const sign = sort.direction === "asc" ? 1 : -1;
  return [...entries].sort((a, b) => {
    const folders = Number(kindOf(b) === "folder") - Number(kindOf(a) === "folder");
    if (folders !== 0) return folders;
    let order = 0;
    if (sort.key === "modified") order = time(a.modifiedAt) - time(b.modifiedAt);
    else if (sort.key === "created") order = time(a.createdAt) - time(b.createdAt);
    else if (sort.key === "size") order = (a.size ?? a.count ?? 0) - (b.size ?? b.count ?? 0);
    else if (sort.key === "kind") order = compareNames(describeKind(w, a), describeKind(w, b));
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

const kindOrder = (w: FileWords) => (Object.keys(kindNames(w)) as FileKind[]);

/** 分组不改变组内的先后。 */
export function groupEntries(w: FileWords, entries: readonly FileEntry[], by: FileGrouping, now: FileTime = Date.now()): FileGroup[] {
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
      label = kindNames(w)[kind];
      rank = kindOrder(w).indexOf(kind);
    } else if (by === "owner") {
      id = entry.owner ?? "";
      label = entry.owner ?? w.noOwner;
      rank = entry.owner ? 0 : 1;
    } else {
      const date = toDate(entry.modifiedAt);
      const days = date ? daysApart(date, base) : Infinity;
      if (days <= 0) [id, label, rank] = ["today", w.today, 0];
      else if (days === 1) [id, label, rank] = ["yesterday", w.yesterday, 1];
      else if (days < 7) [id, label, rank] = ["week", w.week, 2];
      else if (days < 30) [id, label, rank] = ["month", w.month, 3];
      else if (days === Infinity) [id, label, rank] = ["unknown", w.unknownTime, 5];
      else [id, label, rank] = ["earlier", w.older, 4];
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
export function describeSelection(w: FileWords, entries: readonly FileEntry[]): string {
  const folders = entries.filter((entry) => kindOf(entry) === "folder").length;
  const files = entries.length - folders;
  const bytes = entries.reduce((sum, entry) => sum + (entry.size ?? 0), 0);
  const what =
    folders === 0 ? w.filesInAll(files) : files === 0 ? w.folders(folders) : w.withFolders(entries.length, folders);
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
export function describeAccept(w: FileWords, accept: string | undefined): string {
  const families: Record<string, string> = { "image/*": w.picture, "video/*": w.video, "audio/*": w.audio, "text/*": w.text, "font/*": w.font };
  return (accept ?? "")
    .split(",")
    .map((rule) => rule.trim())
    .filter(Boolean)
    .map((rule) => families[rule.toLowerCase()] ?? (rule.startsWith(".") ? rule.slice(1).toUpperCase() : (rule.split("/")[1] ?? rule).toUpperCase()))
    .filter((label, index, all) => all.indexOf(label) === index)
    .join("、");
}
