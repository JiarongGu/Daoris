import { unbase64 } from "@daoris/documents";
import type { CopyPage, KeptFile, PressReply, Refusal, Row } from "../gen/views.ts";
import type { Actions } from "./press.ts";
import { ui } from "./translate.ts";

/// How a file is laid out for a reader. Every kind but a picture can also be read as it was written.
export type Look = "article" | "table" | "page" | "image" | "patch" | "log" | "code" | "text";

const looks: [Look, RegExp][] = [
  ["article", /\.(md|mdx|markdown)$/i], ["table", /\.(csv|tsv)$/i], ["page", /\.html?$/i], ["image", /\.(png|jpe?g|webp|gif|svg)$/i],
  ["patch", /\.(diff|patch)$/i], ["log", /\.log$/i], ["text", /(^|\/)[^./]+$|\.(txt|text|srt|vtt)$/i],
];
export const lookOf = (name: string): Look => name ? looks.find(([, names]) => names.test(name))?.[0] ?? "code" : "text";

/// Kept as bytes: the page asks for a picture it can draw rather than for text.
export const picture = (path: string) => /\.(png|jpe?g|webp|gif)$/i.test(path);

/// A page someone wrote, as the window may draw it: whole, with nothing fetched from outside. Its frame keeps its scripts from running.
export const sealed = (html: string) =>
  "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; img-src data:\">" + html;
/// A drawing kept as text, as a picture.
export const drawing = (text: string) => "data:image/svg+xml;charset=utf-8," + encodeURIComponent(text);

/// Whether the beginning of a file tells it from its neighbours before it is opened. Code, logs and patches begin much alike, and a format kept as bytes
/// would have to be fetched whole.
export const glances = (path: string) => {
  const look = lookOf(path);
  return look === "text" ? /\.[^./]+$/.test(path) : !["code", "log", "patch"].includes(look);
};

export const baseName = (path: string) => path.split("/").at(-1) || path;
export const folderOf = (path: string) => path.split("/").slice(0, -1).join("/");

/// The whole path of a file, written as the folder it stands in writes its own.
export const fullPath = (folder: string | undefined, path: string) => !folder ? path
  : folder.includes("\\") ? folder.replace(/\\$/, "") + "\\" + path.replaceAll("/", "\\") : folder.replace(/\/$/, "") + "/" + path;

const given = ".daoris/";
/// Where the page reads a file that was given: the same place its agent finds it at. What stands there is always the file as it was given.
export const keptAt = ({ path }: Pick<KeptFile, "path">) => given + path;
/// Whether a path is one of those, and not a file of the folder the agent works in.
export const wasGiven = (path: string) => path.startsWith(given);

/// A name a file system takes, from words someone wrote.
export const fileName = (words: string, extension: string) =>
  (words.trim().split("\n")[0]!.replace(/[\\/:*?"<>|#]/g, "_").slice(0, 80).trim() || ui("tasks.result")) + extension;

export function draftName(name: string, number?: number): string {
  if (number === undefined) return name;
  const dot = name.lastIndexOf("."), at = dot > name.lastIndexOf("/") + 1 ? dot : name.length;
  return name.slice(0, at) + " " + ui("desk.draft", { number: String(number) }) + name.slice(at);
}

/// A path a document wrote, from the folder the document stands in. Nothing outside the conversation's folder is reachable.
export function relative(from: string, address: string): string | undefined {
  if (/^[a-z][\w+.-]*:|^\/|^#|\\/i.test(address)) return;
  const parts = folderOf(from).split("/").filter(Boolean);
  let written: string;
  try { written = decodeURIComponent(address.replace(/[#?].*$/, "")); }
  catch { return; }
  for (const part of written.split("/")) {
    if (part === "..") { if (!parts.length) return; parts.pop(); }
    else if (part && part !== ".") parts.push(part);
  }
  return parts.join("/") || undefined;
}

/// Where a link leads: out to the web, to a file of this work with its line, or nowhere a window should go.
export function leads(to: string): { web: string } | { file: string; line?: number } | undefined {
  if (/^(?:https?:\/\/|mailto:)\S+$/i.test(to)) return { web: to };
  let path = to;
  try { path = decodeURIComponent(to); } catch { /* A percent sign can be part of a file's own name. */ }
  const [, file, line] = /^(?:file:\/\/\/?)?([^#?]+?)(?:(?::|#L?)(\d+)(?:[-:]\S*)?)?$/i.exec(path) ?? [];
  if (!file || /^[a-z][a-z\d+.-]+:/i.test(file) || !/[./\\]/.test(file)) return;
  return { file, line: line ? Number(line) : undefined };
}

/// Rows of a comma or tab separated file, its quoted cells and the line breaks inside them kept.
export function cells(text: string, name: string): string[][] {
  const first = text.split("\n", 1)[0]!, count = (mark: string) => first.split(mark).length;
  const mark = /\.tsv$/i.test(name) || count("\t") > count(",") ? "\t" : count(";") > count(",") ? ";" : ",";
  const rows: string[][] = [];
  let row: string[] = [], cell = "", quoted = false;
  const body = text.replace(/^\uFEFF/, "").replace(/\r\n?/g, "\n");
  for (let i = 0; i < body.length; i++) {
    const char = body[i]!;
    if (quoted) {
      if (char !== '"') cell += char;
      else if (body[i + 1] === '"') { cell += char; i++; }
      else quoted = false;
    }
    else if (char === '"' && !cell) quoted = true;
    else if (char === mark) { row.push(cell); cell = ""; }
    else if (char === "\n") { rows.push([...row, cell]); row = []; cell = ""; }
    else cell += char;
  }
  if (cell || row.length) rows.push([...row, cell]);
  return rows.filter(cells => cells.length > 1 || cells[0]);
}

export type Ask = { mode: string; path: string; line?: number; observation?: string };
/// A whole text, or why there is none.
export type Whole = { text?: string; bytes?: Blob; refusal?: Refusal };
/// How far a long reading has come, and whether the person has called it off.
export type Watch = { told?: (done: number, all: number) => void; stop?: AbortSignal };

export const inspect = (actions: Actions, session: Row, ask: Ask & { offset?: number; stamp?: string }): Promise<PressReply> =>
  actions.query(session.id, session.version, "inspect", ask);

/// Every page of one reading. The stamp holds them to one version: a file that changes on the way is refused, never sewn together.
export async function whole(actions: Actions, session: Row, ask: Ask, first?: CopyPage, { told, stop }: Watch = {}): Promise<Whole> {
  let page = first, text = "", done = 0;
  // Bytes are laid by as they come, which lets the browser keep a large file outside the page's own memory.
  const parts: Blob[] = [];
  while (true) {
    if (!page) {
      const reply = await inspect(actions, session, { ...ask, offset: 0 });
      if (!reply.page) return { refusal: reply.refusal };
      page = reply.page;
    }
    if (stop?.aborted) return { refusal: { words: { key: "desk.stopped" } } };
    if (page.data !== undefined) {
      const part = unbase64(page.data.slice(page.data.indexOf(",") + 1));
      parts.push(new Blob([part as BlobPart]));
      told?.(done += part.length, page.bytes ?? done);
      if (page.next === undefined) return { bytes: new Blob(parts) };
    }
    text += page.text ?? "";
    if (page.next === undefined) return { text };
    if (text.length > 8 << 20) return { refusal: { words: { key: "inspect.large" } } };
    const next: PressReply = await inspect(actions, session, { ...ask, offset: page.next, stamp: page.stamp });
    if (!next.page) return { refusal: next.refusal };
    page = next.page;
  }
}

export type Edition = { key: string; at?: string; text: string };

/// What this window has read of each file, so a later version can be set beside an earlier one where no version control is.
export class Shelf {
  private kept = new Map<string, Edition[]>();
  of(name: string): readonly Edition[] { return this.kept.get(name) ?? []; }
  keep(name: string, edition: Edition) {
    const before = this.of(name).filter(({ key }) => key !== edition.key);
    if (edition.text.length > 1 << 20) return;
    // Reading a file again moves it to the end, so what goes first is what nobody has looked at for longest.
    this.kept.delete(name);
    this.kept.set(name, [...before, edition].slice(-6));
    let held = [...this.kept.values()].flat().reduce((sum, { text }) => sum + text.length, 0);
    for (const [oldest, editions] of this.kept) {
      if (held <= 8 << 20 || oldest === name) break;
      held -= editions.reduce((sum, { text }) => sum + text.length, 0);
      this.kept.delete(oldest);
    }
  }
}
