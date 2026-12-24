import { isDocument, readPaper, textOf } from "@daoris/documents";
import type { KeptFile } from "../gen/views.ts";
import { keep } from "./keep.ts";
import { free, numbered } from "./names.ts";
import { isPicture, smaller } from "./pictures.ts";
import type { Actions, Draft, Material } from "./press.ts";
import { turns } from "./turns.ts";

export type { Material };

const strict = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true });
// Texts up to this long in all are read where they are handed over, by every agent that hears the message. What is past it is a file to open.
const brief = 64 << 10;
// A document and a picture are whole in memory while they are read, so only so many files are open at once, whichever box they are for.
const inTurn = turns(4);
// What has been read is shown this often. Each showing draws the box again and writes the draft down.
const pace = 100;
// These open as text and are read as something else.
const packed = /^(%PDF-|\{\\rtf)/;

/// The exact words of a short text file, or nothing: it is never decoded with replacement characters.
async function words(file: File) {
  if (file.size > brief) return;
  try {
    const text = strict.decode(await file.arrayBuffer());
    return text.includes("\0") || packed.test(text) ? undefined : text;
  } catch { return undefined; }
}

async function documentFile(actions: Actions, file: File, wanted: () => boolean): Promise<KeptFile> {
  const whole = await keep(actions, file.name, file, wanted);
  if (!wanted()) return whole;
  try {
    const bytes = await file.arrayBuffer();
    if (!wanted()) return whole;
    const { paper } = readPaper(file.name, new Uint8Array(bytes));
    if (!paper) return whole;
    const text = textOf(paper);
    if (!text.trim()) return whole;
    const gaps = paper.missing?.length ? "\n\n> Extraction gaps: " + paper.missing.join(", ") : "";
    const reading = await keep(actions, file.name + ".md", new Blob([text, gaps]), wanted);
    return { ...whole, reading: reading.path };
  } catch {
    // An optional rendition must never turn an uploaded original into a failed attachment.
    return whole;
  }
}

type Content = Omit<Material, "name">;

async function take(actions: Actions, file: File, wanted: () => boolean, asWords: boolean): Promise<Content> {
  if (isDocument(file.name)) return { text: "", file: await documentFile(actions, file, wanted) };
  if (!isPicture(file)) {
    const text = asWords ? await words(file) : undefined;
    return text === undefined ? { text: "", file: await keep(actions, file.name, file, wanted) } : { text };
  }
  // One that cannot be drawn is no picture to show a model. It is still the file the person gave.
  const small = await smaller(file).catch(() => null), whole = await keep(actions, file.name, file, wanted);
  if (small === null) return { text: "", file: { ...whole, type: undefined } };
  if (!small) return { text: "", file: whole };
  const name = file.name.replace(/\.\w+$/, "") + (small.type === "image/png" ? ".png" : ".jpg");
  return { text: "", file: { ...whole, shown: (await keep(actions, name, small, wanted)).path } };
}

const listed = <T>(items: T[]) => items.length ? items : undefined;

/// Files that are already kept, to go with a message again.
export const again = (files?: readonly KeptFile[]): Material[] | undefined => files?.map(file => ({ name: file.name, text: "", file }));

const short = (file: File) => file.size <= brief && !isDocument(file.name) && !isPicture(file);
const bytesOf = (sizes: number[]) => sizes.reduce((sum, size) => sum + size, 0);
/// How much of a message's room for texts is left.
const room = ({ materials = [], reading }: Draft) => brief - bytesOf(materials.map(({ text }) => text && new Blob([text]).size || 0))
  - bytesOf([...reading?.values() ?? []].filter(short).map(({ size }) => size));

const here = ({ materials = [], reading }: Draft) => new Set([...materials.map(({ name }) => name), ...reading?.keys() ?? []]);
/// The names nothing else in this draft can have. A file that could not be added keeps its own until it is read again or let go.
const taken = (draft: Draft) => new Set([...here(draft), ...draft.unreadable?.keys() ?? []]);
const same = (one: File, other: File) => one.name === other.name && one.size === other.size && one.lastModified === other.lastModified;
/// These files but for some. None left is no list at all.
export const without = <T>(all: ReadonlyMap<string, T> | undefined, gone: { has(name: string): boolean }) => {
  const rest = new Map([...all ?? []].filter(([name]) => !gone.has(name)));
  return rest.size ? rest : undefined;
};

/// Adds files to a draft and says under which names they are in it. None takes the place of another: the second of a name is numbered. A message has one
/// file to a name, and the host refuses one with two. One that could not be added is known when it is picked again: it is the same file, or has its name.
export function attach(actions: Actions, row: string, files: readonly File[]) {
  const draft = actions.draft(row), names = taken(draft), failed = new Map(draft.unreadable);
  const picked = files.map(file => {
    const name = [...failed].find(([, old]) => same(old, file))?.[0] ?? (failed.has(file.name) ? file.name : undefined);
    if (name !== undefined) failed.delete(name);
    return [name ?? free(names, numbered(file.name)), file] as const;
  });
  return read(actions, row, new Map(picked));
}

/// Reads files that could not be added once more, each under the name it had.
export function retry(actions: Actions, row: string, names: readonly string[]) {
  const { unreadable } = actions.draft(row);
  return read(actions, row, new Map(names.flatMap(name => { const file = unreadable?.get(name); return file ? [[name, file] as const] : []; })));
}

async function read(actions: Actions, row: string, picked: ReadonlyMap<string, File>) {
  if (!picked.size) return [];
  const draft = actions.draft(row);
  // Texts picked together go the same way, so which of them an agent has before it does not hang on their order.
  const asWords = bytesOf([...picked.values()].filter(short).map(({ size }) => size)) <= room(draft);
  actions.edit(row, { reading: new Map([...draft.reading ?? [], ...picked]), unreadable: without(draft.unreadable, picked),
    lost: listed(draft.lost?.filter(name => !picked.has(name)) ?? []) });
  const come = new Map<string, Content | undefined>();
  let due: ReturnType<typeof setTimeout> | undefined;
  const show = () => {
    clearTimeout(due);
    due = undefined;
    if (come.size) settle(actions, row, picked, come);
    come.clear();
  };
  await inTurn([...picked].map(([name, file]) => async () => {
    const wanted = () => actions.draft(row).reading?.get(name) === file;
    if (!wanted()) return;
    come.set(name, await take(actions, file, wanted, asWords).catch(() => undefined));
    due ??= setTimeout(show, pace);
  }));
  show();
  const held = here(actions.draft(row));
  return [...picked.keys()].filter(name => held.has(name));
}

function settle(actions: Actions, row: string, picked: ReadonlyMap<string, File>, come: ReadonlyMap<string, Content | undefined>) {
  const draft = actions.draft(row), unreadable = new Map(draft.unreadable), places = new Map([...picked.keys()].map((name, at) => [name, at]));
  // What was taken away while it was being read stays away.
  const here = [...come].filter(([name]) => draft.reading?.get(name) === picked.get(name));
  if (!here.length) return;
  const all = [...draft.materials ?? []];
  for (const [name, content] of here) if (content) all.push({ name, ...content }); else unreadable.set(name, picked.get(name)!);
  // Small files overtake large ones. Those picked together stand in the order they were picked.
  const ordered = all.filter(({ name }) => places.has(name)).sort((a, b) => places.get(a.name)! - places.get(b.name)!);
  actions.edit(row, { materials: all.map(item => places.has(item.name) ? ordered.shift()! : item), unreadable: unreadable.size ? unreadable : undefined,
    reading: without(draft.reading, new Set(here.map(([name]) => name))) });
}

export function detach(actions: Actions, row: string, name: string) {
  const { materials, reading } = actions.draft(row);
  actions.edit(row, { materials: materials?.filter(m => m.name !== name), reading: without(reading, new Set([name])) });
}

/// A passage this long is something to work from, not something said, so pasting it adds it as a file.
export const lengthy = (text: string) => text.length > 3000 || text.split("\n", 41).length > 40;

/// Adds pasted text under the first free name of its own.
export function paste(actions: Actions, row: string, text: string, named: (number: number) => string) {
  const draft = actions.draft(row), name = free(taken(draft), named), file = new File([text], name);
  if (file.size > room(draft)) return void attach(actions, row, [file]);
  actions.edit(row, { materials: [...draft.materials ?? [], { name, text }] });
}

/// Adds pasted files. Every screenshot arrives under one same name, which says nothing, so each gets one of its own.
export function pasteFiles(actions: Actions, row: string, files: readonly File[], named: (number: number) => string) {
  const unnamed = (file: File) => isPicture(file) && /^image\.\w+$/.test(file.name), names = taken(actions.draft(row));
  return attach(actions, row, files.map(file => unnamed(file) ? new File([file], free(names, named), { type: file.type }) : file));
}

/// Moves a text to the end of the words, where the person can change it.
export function inline(actions: Actions, row: string, name: string) {
  const { text, materials } = actions.draft(row), given = materials?.find(m => m.name === name);
  if (!given || given.file) return;
  actions.edit(row, { text: text.trim() ? text + "\n\n" + given.text : given.text });
  detach(actions, row, name);
}

export const handed = (draft: Draft) => draft.materials?.length ? draft.materials : undefined;
