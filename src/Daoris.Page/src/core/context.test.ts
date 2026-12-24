import { test } from "node:test";
import assert from "node:assert/strict";
import type { BoardLesson, ContextRun, Lesson, Row } from "../gen/views.ts";
import { carriers, carry, lessonsOf, noteOf, reachesOf, rewritten } from "./context.ts";
import { Store } from "./store.ts";

const at = "2026-12-01T04:12:00Z";
const row = (id: string, fields: Partial<Row>): Row =>
  ({ id, kind: id.split("/")[0]!, words: { key: id }, version: 3, children: [], acts: [], at, since: at, evidence: { seq: 1 }, ...fields });
const lesson = (id: string, state: string, role?: string) =>
  ({ id, role, text: id, state: { key: "views.lesson." + state } }) as BoardLesson;
const session = (given: string[], readOnly = false) => row("session/7", { acts: ["send"], evidence: { seq: 1, request: {
  session: "7", role: "grower", readOnly, lessons: given.map(id => ({ id, text: id }) as Lesson), place: { names: [] } } as never } });
const task = (lessons: BoardLesson[]) => row("task/2", { acts: ["redirect", "learn"], task: { revision: 12, lessons, steering: [
  { action: "redirect", single: false, count: 3 }] } as never });

test("an agent keeps the lesson it was given after a correction, and the correction is the next one's", () => {
  const all = task([lesson("36", "inForce"), lesson("31", "replaced"), lesson("20", "withdrawn")]);
  const { carried, later, unplaced } = lessonsOf(session(["31", "9"]), all);
  assert.deepEqual([carried, later, unplaced].map(some => some.map(l => l.id)), [["31"], ["36"], ["9"]]);
});

test("a reader is not told that a role's own practice is on its way", () => {
  const all = task([lesson("36", "inForce", "grower"), lesson("37", "inForce")]);
  assert.deepEqual(lessonsOf(session([], true), all).later.map(l => l.id), ["37"]);
  assert.deepEqual(lessonsOf(session([]), all).later.map(l => l.id), ["36", "37"]);
});

test("a conversation goes by what its window was told since, not by what it was opened with", () => {
  const told = [{ id: "36", text: "36" }] as Lesson[];
  assert.deepEqual(lessonsOf(session(["31"])).unplaced.map(l => l.id), ["31"]);
  assert.deepEqual(lessonsOf(session(["31"]), undefined, told).unplaced.map(l => l.id), ["36"]);
});

test("an agent started again is one agent, and another maker is the next", () => {
  const run = (n: number, provider: string): ContextRun => ({ run: n, cast: { provider }, whole: true, entries: n, sent: n, brought: [] });
  assert.deepEqual(carriers([run(1, "Orchard"), run(2, "Orchard"), run(3, "Meadow")]).map(a => [a.cast.provider, a.first.run, a.again]),
    [["Orchard", 1, 1], ["Meadow", 3, 0]]);
});

test("instructions with the team Daoris adds after them are not a changed setting", () => {
  assert.equal(rewritten("Water daily.\n\nYou may hand parts to these roles", "Water daily.\n"), false);
  assert.equal(rewritten("Water daily.", "Water weekly."), true);
  assert.equal(rewritten(undefined, "Water weekly."), false);
});

test("a word goes as far as the person chose, through the act that already goes there", async () => {
  const sent: unknown[][] = [];
  const store = new Store(() => assert.fail(), paint => paint(), () => assert.fail(), async ({ row, version, verb, payload }) => {
    sent.push([row, version, verb, JSON.parse(JSON.stringify(payload))]);
    return { retryable: false, outcome: { key: "done" } };
  });
  const own = session([]), all = task([]);
  assert.deepEqual(reachesOf(own, all), ["now", "task", "project", "role"]);
  assert.deepEqual(reachesOf(own), ["now", "project", "role"]);
  const held = session([]);
  held.evidence.request!.task = "2";
  assert.deepEqual(reachesOf(held), ["now"]);
  for (const reach of ["now", "task", "role"] as const) {
    store.actions.edit(noteOf(own), { kind: reach, text: "Mind the frost", why: "It came early" });
    await carry(store, own, all, reach);
    assert.equal(store.actions.draft(noteOf(own)).text, "");
  }
  store.actions.edit(noteOf(own), { kind: "project", text: "Mind the frost", why: "It came early" });
  await carry(store, own, undefined, "project");
  assert.deepEqual(sent, [
    ["session/7", 3, "send", { text: "Mind the frost" }],
    ["task/2", 12, "redirect", { text: "Mind the frost", subtree: true }],
    ["task/2", 12, "learn", { audience: "role", text: "Mind the frost", why: "It came early" }],
    ["session/7", 3, "learn", { text: "Mind the frost", why: "It came early", audience: "project" }],
  ]);
});
