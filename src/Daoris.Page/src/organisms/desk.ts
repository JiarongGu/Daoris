import { createShelfMemory, type ShelfAct, type ShelfMemory } from "@daoris/ui/outputs";
import type { PaneArtifact, Row } from "../gen/views.ts";
import { copy } from "../core/clipboard.ts";
import { folderOf, fullPath, relative, wasGiven } from "../core/files.ts";
import type { Visit } from "../core/navigation.ts";
import type { Pane, Store } from "../core/store.ts";
import { instant, ui } from "../core/translate.ts";
import { lineTarget } from "../molecules/reader.tsx";

/// What everything on the desk is given: what is open there, and the conversation or task it stands beside.
export type Desk = { store: Store; pane: Pane; subject: Row; visit: Visit;
  /** Goes on to something else from what is read, or reads it another way. The column beside the page does so where nothing is given. */ choose?: (pane: Pane) => void };

/// What an address inside a document opens here: the file it names, read from the folder the document is in.
export function opens({ store, pane, choose = store.choosePane }: Pick<Desk, "store" | "pane" | "choose">, address: string, from = "") {
  const path = relative(from, address);
  return path ? () => choose({ tab: "file", path, from: pane.from }) : undefined;
}

/// The list a pane belongs to. What was opened from a list stays with it, so the list is where Back leads and what stands beside it when there is room.
export const listOf = (pane: Pane, subject: Row): Pane["tab"] => subject.task || pane.tab === "materials" ? "artifacts" : pane.from ?? pane.tab;

/// Where a file of the folder is: shown among its neighbours, or as a path to paste somewhere else. A file that was given or handed back is kept apart
/// from the folder, so it has neither.
export function placeOf(store: Store, subject: Row, path: string, listed = false): ShelfAct[] {
  if (subject.task || wasGiven(path)) return [];
  return [
    ...listed ? [] : [{ id: "folder", icon: "folderOpen", label: ui("desk.inFolder"), run: () => store.choosePane({ tab: "file", path: folderOf(path) || undefined, at: path }) } as const],
    { id: "path", icon: "link", label: ui("desk.copyPath"), run: async () => {
      if (!await copy(fullPath(subject.folder, path))) throw new Error(ui("desk.notCopied"));
      return ui("desk.pathCopied");
    } },
  ];
}

/// The way back to the line something came from.
export const wayTo = ({ subject, visit }: Pick<Desk, "subject" | "visit">, row: string): ShelfAct =>
  ({ id: "source", icon: "chat", label: ui("desk.source"), pinned: true, run: () => visit(subject.id, lineTarget(row)) });

/// The way back for one thing, from the times it came up, newest first. A turn is what a person remembers, so each turn is one choice however often it wrote
/// there, and one turn alone needs no choosing.
export function whence(desk: Pick<Desk, "subject" | "visit">, times: readonly PaneArtifact[] = []): ShelfAct | undefined {
  const turns = new Map<number, PaneArtifact[]>(), latest = times[0];
  for (const time of times) turns.set(time.turn, [...turns.get(time.turn) ?? [], time]);
  if (!latest || turns.size === 1) return latest && wayTo(desk, latest.source);
  return { id: "source", icon: "chat", label: ui("desk.sources"), pinned: true, entries: [...turns.values()].map(([last, ...before]) => ({
    id: String(last!.seq), label: ui("views.turn", { number: String(last!.turn) }) + " · " + instant(last!.at),
    description: before.length && last!.kind === "output" ? ui("desk.times", { number: String(before.length + 1) }) : undefined, onSelect: () => desk.visit(desk.subject.id, lineTarget(last!.source)) })) };
}

const memories = new WeakMap<Store, Map<string, ShelfMemory>>();
/// Where a person was in one list of one conversation: what was open in it, what they looked for and how far each file was read. Kept while the window is
/// open, so going to another page or conversation and back does not start over.
export function memoryOf(store: Store, subject: Row, list: string): ShelfMemory {
  const all = memories.get(store) ?? new Map<string, ShelfMemory>(), key = subject.id + "/" + list, memory = all.get(key) ?? createShelfMemory();
  memories.set(store, all);
  all.delete(key);
  all.set(key, memory);
  if (all.size > 40) all.delete(all.keys().next().value!);
  return memory;
}
