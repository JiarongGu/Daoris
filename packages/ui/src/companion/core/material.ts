import { formatBytes } from "../base.ts";
import type { PromptAttachment } from "../../prompt/types.ts";
import type { Material, SourceApp } from "../types.ts";

/** 应用和窗口写成一行：Word · 第三章。 */
export const sourceName = (app: SourceApp): string => (app.title ? `${app.name} · ${app.title}` : app.name);

const lineCount = (text: string): number => text.split("\n").length;

/** 换成输入栏认识的附件，直接交给已有的附件条。来源写进说明，过期与读取失败照样看得见。 */
export function materialAttachment(material: Material, staleText: string): PromptAttachment {
  const { id, kind, name, from, text, preview, scope, state = "ready", error, progress, follow, caution, files } = material;
  const detail = [from && sourceName(from), scope].filter(Boolean).join(" · ");
  const only = files?.length === 1 ? files[0] : undefined;
  const warning = state === "stale" ? staleText : caution;
  return {
    id, name,
    kind: kind === "clipboard" ? "paste" : kind === "window" ? (preview ? "screenshot" : "document") : kind === "app" ? "document" : kind === "files" ? "file" : kind,
    state: state === "reading" ? "loading" : state === "failed" ? "failed" : "ready",
    ...(detail ? { description: detail } : {}),
    ...(text ? { excerpt: text.slice(0, 240), lines: lineCount(text) } : {}),
    ...(preview ? { preview } : {}),
    ...(only?.size === undefined ? {} : { size: only.size }),
    ...(error ? { error } : {}),
    ...(progress === undefined ? {} : { progress }),
    ...(follow ? { kept: true } : {}),
    ...(warning ? { caution: warning } : {}),
  };
}

/** 一样材料有多大：字数、尺寸或文件大小。 */
export function materialSize(material: Material, words: { letters: (count: number) => string; files: (count: number) => string }, locale: string): string {
  const { text, rect, files } = material;
  if (files?.length) {
    const total = files.reduce((sum, file) => sum + (file.size ?? 0), 0);
    return [files.length > 1 ? words.files(files.length) : "", total ? formatBytes(total, locale) : ""].filter(Boolean).join(" · ");
  }
  if (text) return words.letters([...text.replace(/\s/gu, "")].length);
  return rect ? `${Math.round(rect.width)} × ${Math.round(rect.height)}` : "";
}
