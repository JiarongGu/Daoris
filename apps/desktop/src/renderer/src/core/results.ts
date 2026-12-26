// What a conversation made: the files its agents wrote, each to be read as it is now.
import { imageType, isDocument, readPaper, textOf, unbase64 } from "@daoris/documents";
import type { ConversationEntry } from "@daoris/ui/conversation";
import { joinOutputs, outputsFromConversation, type OutputItem, type OutputKind, type OutputPiece } from "@daoris/ui/outputs";
import { whole } from "./calls.ts";
import { call } from "./store.ts";

const kinds: [RegExp, OutputKind][] = [[/\.(xlsx|ods|csv|tsv)$/i, "sheet"], [/\.(pptx|odp)$/i, "slides"], [/\.html?$/i, "page"], [/\.(md|txt|rtf)$/i, "document"]];
const kindOf = (path: string): OutputKind => imageType(path) ? "image" : kinds.find(([ending]) => ending.test(path))?.[1] ?? (isDocument(path) ? "document" : "file");

const known = new WeakMap<OutputItem, OutputItem[]>();
/** The library puts all that a reply changed into one thing. Each file of it can also be opened by its name. */
function filesOf(item: OutputItem): OutputItem[] {
  if (item.kind !== "change") return [];
  let files = known.get(item);
  if (!files) {
    const gone = new Set(item.content?.type === "changes" ? item.content.files.filter(({ status }) => status === "deleted").map(({ path }) => path) : []);
    const { session, turn, entry, state, startedAt, endedAt, revision } = item;
    files = item.changes?.filter(({ path }) => !gone.has(path)).map(({ path }): OutputItem => ({ id: `${turn}/${path}`, session, turn, entry, kind: kindOf(path), title: path.split(/[\\/]/).at(-1)!, state, place: path, startedAt, endedAt, revision, series: path })) ?? [];
    known.set(item, files);
  }
  return files;
}

/** A step of an answer ends with the answer, never by itself. */
const adjust = (item: OutputItem): OutputItem => ({ ...item, stoppable: false });

export function madeIn(room: string, entries: readonly ConversationEntry[]) {
  const { items, turns } = outputsFromConversation(room, entries, { adjust });
  return { turns, items: joinOutputs(items, items.flatMap(filesOf)) };
}

/** So much of what a command wrote is shown until the person asks for all of it. */
const lately = 2000;

/** Undefined for what only its own program can show. */
export async function readResult({ place, kind }: OutputItem, folder: string, part: "preview" | "whole"): Promise<OutputPiece | undefined> {
  if (!place) return undefined;
  const { base64 } = await call("file.read", { path: whole(place, folder) }), picture = imageType(place), bytes = unbase64(base64);
  if (picture) return { content: { type: "image", src: `data:${picture};base64,${base64}`, alt: place } };
  if (isDocument(place)) { const { paper } = readPaper(place, bytes); return paper && { content: { type: "markdown", text: textOf(paper) } }; }
  if (bytes.subarray(0, 8000).includes(0)) return undefined;
  const text = new TextDecoder().decode(bytes);
  if (kind === "command") {
    const lines = text.trimEnd().split("\n"), start = part === "whole" ? 0 : lines.slice(0, -lately).reduce((sum, line) => sum + line.length + 1, 0);
    return { content: { type: "terminal", text: text.slice(start), start }, ...start && { extent: { unit: "line", shown: lately, total: lines.length } } };
  }
  return { content: /\.(md|markdown)$/i.test(place) ? { type: "markdown", text } : { type: "code", text, path: place } };
}
