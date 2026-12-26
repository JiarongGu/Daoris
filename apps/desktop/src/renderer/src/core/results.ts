// What a conversation made: the files its agents wrote, each to be read as it is now.
import { imageType, isDocument, readPaper, textOf, unbase64 } from "@daoris/documents";
import type { ConversationEntry } from "@daoris/ui/conversation";
import { joinOutputs, outputsFromConversation, type OutputItem, type OutputKind, type OutputPiece } from "@daoris/ui/outputs";
import { whole } from "./calls.ts";
import { LARGEST } from "./files.ts";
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

/** What was read of the output of each command, which goes on from there. `lines` is known where it was read from its beginning. */
interface Output { to: number; size: number; decoder: TextDecoder; text: string; start: number; lines?: number | undefined }
const outputs = new Map<string, Output>();
async function readOn(path: string): Promise<Output> {
  const was = outputs.get(path), { base64, from, to, size } = await call("file.readOn", { path, from: was?.to });
  // Somebody else read on meanwhile.
  if (outputs.get(path) !== was) return outputs.get(path)!;
  const on = was?.to === from ? was : undefined, decoder = on?.decoder ?? new TextDecoder(), more = decoder.decode(unbase64(base64), { stream: true });
  const text = (on?.text ?? "") + (on || !from ? more : more.slice(more.indexOf("\n") + 1)), over = Math.max(0, text.split("\n").length - 1 - lately);
  let cut = 0;
  for (let n = 0; n < over; n++) cut = text.indexOf("\n", cut) + 1;
  const now: Output = { to, size, decoder, text: text.slice(cut), start: (on?.start ?? from) + cut, lines: on ? on.lines === undefined ? undefined : on.lines + more.split("\n").length - 1 : from ? undefined : more.split("\n").length - 1 };
  outputs.set(path, now);
  return now;
}

/** Undefined for what only its own program can show. */
export async function readResult({ place, kind }: OutputItem, folder: string, part: "preview" | "whole"): Promise<OutputPiece | undefined> {
  if (!place) return undefined;
  if (kind === "command") {
    const { text, start, lines, size } = await readOn(whole(place, folder)), shown = text.split("\n").length - 1;
    // All of it, once the person asked for that and as long as it can be read at once.
    if (part === "preview" || size > LARGEST) return { content: { type: "terminal", text, start }, ...start && { extent: { unit: "line", shown, total: lines, part: "tail", tooLarge: size > LARGEST } } };
  }
  const { base64 } = await call("file.read", { path: whole(place, folder) }), picture = imageType(place), bytes = unbase64(base64);
  if (picture) return { content: { type: "image", src: `data:${picture};base64,${base64}`, alt: place } };
  if (isDocument(place)) { const { paper } = readPaper(place, bytes); return paper && { content: { type: "markdown", text: textOf(paper) } }; }
  if (bytes.subarray(0, 8000).includes(0)) return undefined;
  const text = new TextDecoder().decode(bytes);
  if (kind === "command") return { content: { type: "terminal", text } };
  return { content: /\.(md|markdown)$/i.test(place) ? { type: "markdown", text } : { type: "code", text, path: place } };
}
