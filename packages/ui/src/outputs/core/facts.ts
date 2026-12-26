/* 一项产出能说出口的事实：截到哪里、多大、末行是什么。 */
import { useMemo } from "react";
import { splitPath } from "../../developer/core/text.ts";
import { useTerminalBuffer } from "../../developer/terminal/TerminalView.tsx";
import { formatBytes } from "../../foundation/format.ts";
import { sourceBeside, whereFrom } from "../shelf/names.ts";
import type { ShelfPeek } from "../shelf/PeekView.tsx";
import type { OutputContent, OutputExtent, OutputItem } from "../types.ts";
import type { OutputsWords } from "../words.ts";
import { isDelivery, isLive, isOutdated } from "./gather.ts";

export const linesOf = (text: string): number => text === "" ? 0 : text.replace(/\r?\n$/u, "").split("\n").length;

/** 内容是空的：一个字、一行、一个文件都没有。自己画的内容不猜。 */
export function isBlank(content: OutputContent): boolean {
  switch (content.type) {
    case "terminal": return content.buffer ? content.buffer.empty : !content.text?.trim();
    case "code": case "markdown": return !content.text.trim();
    case "table": return content.columns.length === 0;
    case "changes": return content.files.length === 0;
    default: return false;
  }
}

/** 还在写的那一行。终端取末行，没有就用宿主给的一句话。 */
export function useLastLine(item: OutputItem): string | undefined {
  const { content } = item;
  const buffer = content?.type === "terminal" ? content.buffer : undefined, text = content?.type === "terminal" && !buffer ? content.text : undefined;
  const version = useTerminalBuffer(buffer);
  return useMemo(() => buffer?.last ?? text?.trimEnd().split("\n").at(-1)?.trim() ?? item.now, [buffer, version, text, item.now]);
}

/** 宿主写明了就用它的；没写时，数得出来的自己数。 */
export function useExtent(content: OutputContent | undefined, given: OutputExtent | undefined): OutputExtent | undefined {
  const buffer = content?.type === "terminal" ? content.buffer : undefined;
  const version = useTerminalBuffer(buffer);
  return useMemo(() => {
    if (!content) return given;
    const part = given?.part ?? (content.type === "terminal" ? "tail" : "head");
    // 正在写的缓冲比宿主写下的数字新。缓冲里放不下的只是这里没有，还能去取完整的。
    if (buffer) return { unit: "line", shown: buffer.count, total: Math.max(given?.total ?? 0, buffer.end), part, ...(given?.dropped ? { dropped: true } : {}) };
    if (given) return { ...given, part };
    const whole = (unit: OutputExtent["unit"], total: number): OutputExtent => ({ unit, shown: total, total, part });
    if (content.type === "terminal" || content.type === "code") return whole("line", linesOf(content.text ?? ""));
    return content.type === "table" ? whole("row", content.rows.length) : undefined;
  }, [content, given, buffer, version]);
}

export const isCut = (extent: OutputExtent | undefined): boolean => !!extent && (extent.total === undefined || extent.total > extent.shown);

/** 名字就是文件名的，在哪个文件夹；放在最外层的是空字符串。名字是一句话的没有。 */
export function folderOf({ title, place }: OutputItem): string | undefined {
  const { folder, name } = splitPath(place ?? "");
  return name && name === title ? folder.slice(0, -1) : undefined;
}

/** 名字是不是文件名，省略时要保住扩展名。没说放在哪里的，看名字认。 */
export const isFileName = (item: OutputItem): boolean => folderOf(item) !== undefined || isDelivery(item) && /\.\w{1,8}$/u.test(item.title);

/** 手上已有的内容里，打开之前能先看到的开头。代码和终端开头都差不多，不拿来当画面。 */
export function peekOf({ content, thumbnail }: OutputItem): ShelfPeek | undefined {
  if (typeof thumbnail === "string") return { type: "image", src: thumbnail };
  if (!content || isBlank(content)) return undefined;
  switch (content.type) {
    case "markdown": return { type: "markdown", text: content.text };
    case "image": return { type: "image", src: content.src };
    case "table": {
      const columns = content.columns.slice(0, 6);
      return { type: "table", rows: [columns.map(({ title }) => title), ...content.rows.slice(0, 7).map((row) => columns.map(({ key }) => String(row[key] ?? "")))] };
    }
    default: return undefined;
  }
}

/** 名字后面跟的几句。别处交来的先说从哪里来。名字就是文件名时写它在哪个文件夹，图标已经说了是哪一类；别的写种类。然后是第几版、多少、多大。只做过一版的不说第几版。 */
export function describe(item: OutputItem, words: OutputsWords, locale: string, items: readonly OutputItem[], where = whereFrom(sourceBeside(item.from, item.title), folderOf(item) ?? words.kinds[item.kind])): string {
  const files = item.changes?.length;
  return [
    where, item.version !== undefined && (item.version > 1 || isOutdated(item, items)) && words.version(item.version), item.note ?? (files ? words.files(files) : undefined),
    item.size !== undefined && formatBytes(item.size, locale), item.exitCode !== undefined && item.exitCode !== 0 && !isLive(item) && words.exit(item.exitCode),
  ].filter(Boolean).join(" · ");
}
