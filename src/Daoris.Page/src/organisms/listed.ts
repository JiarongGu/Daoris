import type { ShelfAct, ShelfGroup, ShelfItem } from "@daoris/ui/outputs";
import type { BoardFile, CopyItem, PaneArtifact, Row } from "../gen/views.ts";
import { baseName, folderOf, lookOf } from "../core/files.ts";
import { originOf, returnedIn, returnedParts } from "../core/handing.ts";
import { overtakenOf, type Handed, type Overview, type Work, type Written } from "../core/outputs.ts";
import type { Pane, Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { placeOf, wayTo, whence, type Desk } from "./desk.ts";
import { peekAt, peekWords } from "./peek.ts";

/// The lines of what a conversation or a task has to show. The results, the changes, the overview and a task's own column all draw these, so one thing is
/// called, opened and followed back the same way in each of them.
export type Listing = Pick<Desk, "store" | "subject" | "visit">;

export const icons: Record<string, ShelfItem["icon"]> = { handBack: "chat", patch: "diff", result: "terminal" };
export const kindWords = (kind: string) => say({ key: "inspect." + kind });
const often = (number: number) => number > 1 ? ui("desk.times", { number: String(number) }) : undefined;

/// How much of a file changed, or that it is new. `open` is given where the line itself leads somewhere else.
const markOf = ({ path, untracked, added, removed }: CopyItem, open?: () => void): ShelfItem["mark"] => (open || untracked || !!added || !!removed) && {
  label: ui(untracked ? "desk.newFile" : "desk.changed"), title: ui("desk.seeChangeOf", { name: baseName(path) }), added, removed, onOpen: open };

/// Opens a file among the results. Writing is read from its beginning, and only code at the line that was worked on.
export const openFile = (store: Store, path: string, latest?: PaneArtifact) =>
  store.choosePane({ tab: "file", path, from: "artifacts", line: lookOf(path) === "code" ? latest?.line : undefined, observation: latest?.seq });

/// A file the conversation wrote or read. One it wrote can be looked at before it is opened, and says what stands changed in it.
export function fileLine(desk: Listing, { kind, path, times, changed }: Written): ShelfItem {
  const { store, subject } = desk, latest = times[0]!, made = kind === "output";
  return { id: (made ? "path/" : "read/") + path, name: baseName(path), place: folderOf(path), title: path, at: latest.at, trouble: latest.notKept && ui("inspect.notKept"),
    detail: made ? often(times.length) : undefined, mark: changed && markOf(changed, () => store.choosePane({ tab: "changes", path, from: "artifacts" })),
    peek: made ? peekAt(store, subject, path, latest.seq) : undefined, acts: [whence(desk, times), ...placeOf(store, subject, path)], onOpen: () => openFile(store, path, latest) };
}

/// A change by itself, with the file it is in one press away. `list` is the list it stands in, which is where Back leads.
export function changeLine(desk: Listing, item: CopyItem, list: Pick<Pane, "from" | "committed">, times?: readonly PaneArtifact[]): ShelfItem {
  const { store, subject } = desk, { path } = item;
  return { id: "path/" + path, name: baseName(path), title: path, place: folderOf(path), at: times?.[0]!.at, mark: markOf(item),
    acts: [whence(desk, times), { id: "file", icon: "file", label: ui("desk.openFile"), pinned: true, run: () => store.choosePane({ tab: "file", path, from: "changes", ...list }) },
      ...placeOf(store, subject, path)], onOpen: () => store.choosePane({ tab: "changes", path, ...list }) };
}

/// Something kept in the record: the words handed back, a patch, or what an action answered. `alone`, there is no file to look at, so its words are shown.
/// A patch is written for a program and not to be said, so it is told by its turn.
export function keptLine(desk: Listing, { kind, times }: Work, alone?: boolean): ShelfItem {
  const { store, subject } = desk, { seq, source, at, turn, notKept, ...latest } = times[0]!, text = kind === "patch" ? undefined : latest.text;
  // An action is named as the conversation names it while its line is there, else by what it left.
  const line = kind === "result" ? store.read().rows.get(source) : undefined;
  return { id: "artifacts/" + seq, icon: icons[kind], name: line ? say(line.words) : kindWords(kind), at, trouble: notKept && ui("inspect.notKept"),
    detail: alone || !text?.trim() ? ui("views.turn", { number: String(turn) }) : undefined, says: text, note: often(times.length), peek: alone ? peekWords(store, subject, seq) : undefined,
    acts: [whence(desk, times)], onOpen: () => store.choosePane({ tab: "artifacts", path: String(seq) }) };
}

/// A file that was handed over, in its newest version. One the host has not listed yet has only its name.
export const handedLine = ({ store, subject, visit }: Listing, { key, name, versions: [latest, ...earlier] }: Handed): ShelfItem => ({
  id: "materials/" + key, name, at: latest?.at, bytes: latest?.file?.bytes, detail: latest && !latest.file && !latest.text.trim() ? ui("materials.empty") : undefined, says: latest?.text,
  note: earlier.length ? ui("materials.revision", { number: String(latest!.number) }) : undefined,
  acts: [latest?.source ? wayTo({ subject, visit }, latest.source) : undefined], onOpen: () => store.choosePane({ tab: "materials", path: key }) });

/// Opens a file of a task's own result, and its line. `version` tells one draft's file from the next one's of the same name.
export const openResult = (store: Store, path: string) => store.choosePane({ tab: "file", path, from: "artifacts" });
export const resultLine = ({ store, subject }: Listing, { name, bytes }: BoardFile, version?: string): ShelfItem => ({
  id: "file/" + name, name: baseName(name), title: name, place: folderOf(name), bytes, outdated: overtakenOf(subject), peek: peekAt(store, subject, name, version), onOpen: () => openResult(store, name) });

/// Something a part handed back, as a pane names it: the part, and the file where it is one. It is read here and stays with the part that made it.
export const inPart = (part: Row, file?: string) => file === undefined ? part.id : part.id + "/file/" + file;

/// The way back to the line that brought a part's result, and on to the part itself, which opens at the same thing.
export function waysOf({ store, subject, visit }: Listing, part: Row, file?: string): (ShelfAct | undefined)[] {
  const line = returnedIn(store.read().rows, subject, part);
  return [line && wayTo({ subject, visit }, line.id), { id: "task", icon: "arrowRight", label: ui("attention.task"), run: () => {
    store.choosePane(file ? { tab: "file", path: file, from: "artifacts" } : { tab: "artifacts" }, part.id);
    visit(part.id);
  } }];
}

/// What the parts gave back. Two projects can hand back a file with the same name, so each says where it is from. With several replies the files of each
/// stand under its words, and none is lifted out of its place to be looked at. Each is read here, so the page stays where the person is.
export function replies(desk: Listing): ShelfGroup {
  const { store, subject } = desk, parts = returnedParts(store.read().rows, subject), several = parts.length > 1;
  return { id: "parts", title: ui("request.parts"), peeks: several ? 0 : undefined, items: parts.flatMap((part): ShelfItem[] => {
    const { text, files } = part.task!.result!, from = originOf(parts, part, subject), outdated = overtakenOf(part), open = (file?: string) => () => store.choosePane({ tab: "artifacts", path: inPart(part, file) });
    return [
      ...text ? [{ id: inPart(part), icon: "chat" as const, name: part.text ?? part.id, title: from, from, outdated, at: part.at, says: text, acts: waysOf(desk, part), onOpen: open() }] : [],
      ...files?.map(file => ({ id: inPart(part, file.name), name: baseName(file.name), title: from + " · " + file.name, from, place: folderOf(file.name), outdated, under: several && !!text, bytes: file.bytes, acts: waysOf(desk, part, file.name),
        peek: peekAt(store, part, file.name, part.version), onOpen: open(file.name) })) ?? [],
    ];
  }) };
}

/// What came of a conversation, in the order its results stand: what it handed back, what its parts gave back, the files it wrote, and last each turn's
/// patch, which tells those files again.
export const cameOf = (desk: Listing, { answer, files, patches }: Overview) => ({
  answer: answer ? [keptLine(desk, answer, !files.length)] : [], parts: replies(desk),
  files: files.map(file => fileLine(desk, file)), patches: patches.map(patch => keptLine(desk, patch)) });

/// The same things in the same order without their headings, for a column that has room for the first of them.
export function glance(desk: Listing, all: Overview): ShelfItem[] {
  const { answer, parts, files, patches } = cameOf(desk, all);
  return [...answer, ...parts.items, ...files, ...patches];
}
