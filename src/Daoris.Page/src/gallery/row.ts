import type { BoardTask, Row, StoryStep, Words } from "../gen/views.ts";

/// The gallery's one moment, which its clock is held at, and the moment its rows are from.
export const held = "2026-12-01T12:00:00Z";
export const at = "2026-12-01T11:52:00Z";

export function row(id: string, kind: string, fields: Partial<Row> = {}): Row {
  return { id, kind, words: { key: "views." + kind }, version: 1, children: [], acts: [], at, since: at, evidence: { seq: 9 }, ...fields };
}

/// A request as the list and its own page hold it. What a sample leaves out is as empty as in a request nobody has added to.
export function taskRow(id: string, title: string, at: string, fields: Partial<Row>, given: Partial<BoardTask>): Row {
  return row("task/" + id, "task", { words: { key: "views.request" }, text: title, at, since: at, ...fields,
    task: { repository: "", folder: "", branch: "", role: "", brief: "", revision: 1, affected: [], coverage: { key: "map.pending" }, passed: 0, noteCount: 0,
      notes: [], materials: [], lessons: [], blockers: [], steering: [], targets: [], retrospectives: [], ...given } });
}

/// One line of a request's story.
export function stepRow(place: string, n: number, key: string, who: Words, signal: Row["signal"], at: string, fields: Partial<Row> = {},
  more: Omit<StoryStep, "who"> = {}): Row {
  return row(`${place}/step/${n}`, "step", { words: { key: "views.story." + key }, signal, at, since: at, step: { who, ...more }, ...fields });
}
