import { test } from "node:test";
import assert from "node:assert/strict";
import type { BoardLesson, ContextRun, Lesson, Row } from "../gen/views.ts";
import { addTo, carriers, carry, changedFrom, destinations, effectOf, filesOf, keptAs, lessonsOf, noteOf, reachesOf, rewritten } from "./context.ts";
import { Store } from "./store.ts";
import { setLanguage, ui } from "./translate.ts";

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

// A page with these rows on it, and what was pressed there.
async function page(place: string, ...rows: Row[]) {
  const sent: { row: string; verb: string; payload: unknown }[] = [];
  const store = new Store(async () => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: 1, rows } }) as never, paint => paint(),
    () => assert.fail(), async ({ row, verb, payload }) => { sent.push({ row, verb, payload: JSON.parse(JSON.stringify(payload)) }); return { retryable: false, outcome: { key: "done" } }; });
  await store.open({ place });
  return { store, sent, at: (id: string) => store.read().rows.get(id)! };
}
const placed = (id: string, place: { workspace?: string; repository?: string }, more: Partial<Row> = {}, request: object = {}) =>
  row(id, { who: "Orchard", acts: ["send"], evidence: { seq: 1, request: { session: id.slice(8), role: "grower", lessons: [], place: { ...place, names: [] }, ...request } as never }, ...more });
const planting = (more: object = {}) => row("task/2", { acts: ["redirect", "learn"], task: { repository: "garden", role: "grower", revision: 12, lessons: [], notes: [], materials: [], holder: "session/7",
  steering: [{ action: "redirect", single: true, count: 1 }], talk: { row: "task/2", verb: "redirect" }, ...more } as never });

test("the person gives a reason only where they have one", async () => {
  const { store, sent, at } = await page("session/7", placed("session/7", { repository: "garden" }));
  for (const why of [undefined, "  ", "It came early"]) {
    store.actions.edit(noteOf(at("session/7")), { kind: "project", text: "Mind the frost", why });
    await carry(store, at("session/7"), undefined, "project");
  }
  assert.deepEqual(sent.map(({ payload }) => payload), [{ text: "Mind the frost", audience: "project" }, { text: "Mind the frost", audience: "project" },
    { text: "Mind the frost", audience: "project", why: "It came early" }]);
});

test("each place words can go to says whom they reach and from when, as it is where the person stands", async () => {
  const { store, at } = await page("session/7", placed("session/7", { repository: "garden" }, { within: "task/2" }, { task: "2" }), planting(),
    placed("session/8", { repository: "garden" }, { within: "task/2" }, { task: "2", readOnly: true }), placed("session/9", { repository: "garden" }), placed("session/10", {}));
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    const said = (session: string, reach: Parameters<typeof effectOf>[3]) => effectOf(store, at(session), at(session).within ? at("task/2") : undefined, reach), who = { agent: "Orchard" };
    // What is said to whoever has the task is part of its request from then on. To a reader or in a conversation of its own it is not.
    assert.deepEqual([said("session/7", "now"), said("session/8", "now"), said("session/9", "now")],
      [[ui("context.reach.now.kept", who)], [ui("context.reach.now.apart", who)], [ui("context.reach.now.help", who)]]);
    // What a conversation came out of can be another conversation, and then there is no task to speak of.
    assert.deepEqual(effectOf(store, { ...at("session/9"), within: "session/7" }, undefined, "now"), [ui("context.reach.now.help", who)]);
    // A direct conversation goes by it with the person's next words. Whoever is on a task keeps what they began with, and the way to reach them is named.
    assert.deepEqual(said("session/9", "project"), [ui("context.reach.project.help", { place: "garden" }), ui("context.from.next")]);
    assert.deepEqual(said("session/7", "role"), [ui("context.reach.role.help", { place: "garden", role: "grower" }), ui("context.from.later", { task: ui("context.reach.task") })]);
    assert.equal(said("session/10", "project")[0], ui("context.reach.everywhere.help"), "no project is named where there is none");
  }
  setLanguage("en");
});

test("words typed in the box go where they belong without being written again, and leave the box once they are there", async () => {
  const { store, sent, at } = await page("session/7", placed("session/7", { repository: "garden" }, { within: "task/2" }, { task: "2" }), planting(), placed("session/9", { repository: "garden" }));
  assert.deepEqual(["session/7", "session/9", "task/2"].map(id => destinations(store, at(id)).map(({ id }) => id)), [["task", "project", "role"], ["project", "role"], ["project", "role"]]);
  store.actions.edit("session/7", { text: "Mind the frost" });
  addTo(store, at("session/7"), "project");
  const note = noteOf(at("session/7"));
  assert.deepEqual([store.pane()?.tab, store.actions.draft(note).kind, store.actions.draft(note).text, store.actions.draft("session/7").text], ["context", "project", "Mind the frost", "Mind the frost"]);
  // Another place for the same words, and what was put right in the form stays.
  store.actions.edit(note, { text: "Mind the late frost" });
  addTo(store, at("session/7"), "role");
  assert.equal(store.actions.draft(note).text, "Mind the late frost");
  await carry(store, at("session/7"), at("task/2"), "role");
  assert.deepEqual(sent.at(-1), { row: "task/2", verb: "learn", payload: { audience: "role", text: "Mind the late frost" } });
  assert.deepEqual([store.actions.draft("session/7").text, store.actions.draft(note).text], ["", ""]);

  // On the task's own page the same choice opens the form it has there.
  store.actions.edit("task/2", { text: "Water at dusk" });
  destinations(store, at("task/2")).find(({ id }) => id === "role")!.begin();
  const form = store.actions.draft("act/task/2");
  assert.deepEqual([store.pane()?.tab, form.kind, form.audience, form.text], ["work", "learn", "role", "Water at dusk"]);
  store.tasks.submit(at("task/2"), "learn");
  await new Promise(setImmediate);
  assert.deepEqual(sent.at(-1), { row: "task/2", verb: "learn", payload: { audience: "role", text: "Water at dusk" } });
  assert.equal(store.actions.draft("task/2").text, "");
});

test("a project's background names the ground it holds for, and says that it leaves out the repositories where none was chosen", async () => {
  const { store, at } = await page("session/9", placed("session/9", { workspace: "garden" }), placed("session/8", { workspace: "garden", repository: "seeds" }), placed("session/10", {}), planting({ repository: "", workspace: "garden" }));
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    const whom = (id: string, reach: "project" | "role") => effectOf(store, at(id), at(id).task && at(id), reach).slice(0, -1), out = ui("context.reach.alone", { place: "garden" });
    assert.deepEqual([whom("session/9", "project"), whom("session/9", "role")], [[ui("context.reach.project.help", { place: "garden" }), out], [ui("context.reach.role.help", { place: "garden", role: "grower" }), out]]);
    assert.ok(whom("task/2", "project").includes(out), "a task there holds for the same ground");
    assert.deepEqual(whom("session/8", "project"), [ui("context.reach.project.help", { place: "seeds · garden" })], "the project and the repository together");
    assert.deepEqual(whom("session/10", "project"), [ui("context.reach.everywhere.help")]);
    assert.deepEqual(["session/9", "session/8", "session/10"].map(id => destinations(store, at(id))[0]!.detail.includes(ui("context.reach.alone.brief"))), [true, false, false]);
  }
  setLanguage("en");
});

test("what is put right or let go says when a conversation follows and that an agent on a task does not", async () => {
  const { store, at } = await page("session/9", placed("session/9", { repository: "garden" }), placed("session/8", { repository: "garden" }, { acts: [], section: "earlier" }), planting());
  const kept = (id: string, payload: object, verb = "learn") => keptAs(at(id), { request: { row: id, version: 1, verb, operationId: "1", payload } } as never);
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    const tasks = ui("context.from.tasks");
    assert.deepEqual(["session/9", "session/8", "task/2"].map(id => changedFrom(at(id))), [[ui("context.from.change"), tasks], [ui("context.from.chats"), tasks], [ui("context.from.chats"), tasks]]);
    for (const [payload, words] of [[{ replaces: "31", text: "Sow late" }, "tasks.done.correct"], [{ replaces: "31", withdraw: true }, "tasks.done.forget"]] as const)
      for (const id of ["session/9", "task/2"]) for (const line of [ui(words), ...changedFrom(at(id))]) assert.ok(kept(id, payload)!.includes(line), line);
    assert.equal(kept("session/9", { text: "Sow late" }), ui("tasks.done.learn"));
    assert.equal(kept("session/9", {}, "send"), undefined, "other presses keep the host's words");
  }
  setLanguage("en");
});

test("files in the box go along where the act takes files, and are named where only words can be kept", async () => {
  const { store, sent, at } = await page("session/7", placed("session/7", { repository: "garden" }, { within: "task/2" }, { task: "2" }), planting()), one = () => at("session/7"), note = noteOf(one());
  const beds = { name: "beds.csv", text: "North,Tulips" }, frost = { name: "frost.csv", text: "March,2" }, torn = new Map([["torn.pdf", new File([], "torn.pdf")]]);
  store.actions.edit("session/7", { text: "Go by this plan", materials: [beds], unreadable: torn });
  addTo(store, one(), "project");
  assert.deepEqual(filesOf(store, one(), "project"), { along: undefined, reading: false, left: ["beds.csv", "torn.pdf"] });
  await carry(store, one(), at("task/2"), "project");
  assert.deepEqual(sent.at(-1), { row: "task/2", verb: "learn", payload: { audience: "project", text: "Go by this plan" } });
  assert.deepEqual([store.actions.draft("session/7").text, store.actions.draft("session/7").materials], ["", [beds]], "the words are kept, the file is still in the box");

  // The same words for the task instead, chosen in the form. A file that comes while it is open goes too, once it is read.
  store.actions.edit("session/7", { text: "Go by this plan" });
  addTo(store, one(), "role");
  store.actions.edit(note, { kind: "task" });
  store.actions.edit("session/7", { reading: new Map([["frost.csv", new File([], "frost.csv")]]) });
  assert.equal(filesOf(store, one(), "task").reading, true);
  store.actions.edit("session/7", { reading: undefined, materials: [beds, frost] });
  assert.deepEqual(filesOf(store, one(), "task"), { along: [beds, frost], reading: false, left: ["torn.pdf"] });
  await carry(store, one(), at("task/2"), "task");
  assert.deepEqual(sent.at(-1), { row: "task/2", verb: "redirect", payload: { text: "Go by this plan", subtree: false, materials: [beds, frost] } });
  assert.deepEqual([store.actions.draft("session/7").text, store.actions.draft("session/7").materials, [...store.actions.draft("session/7").unreadable!.keys()]], ["", undefined, ["torn.pdf"]]);

  // Told to the agent after all, they go the way of every message.
  store.actions.edit("session/7", { text: "Look here", materials: [beds] });
  addTo(store, one(), "task");
  await carry(store, one(), at("task/2"), "now");
  assert.deepEqual(sent.at(-1), { row: "session/7", verb: "send", payload: { text: "Look here", materials: [beds] } });
  assert.equal(store.actions.draft("session/7").materials, undefined);

  // Words written in the form alone have nothing to do with what waits in the box. It is named, and left there.
  store.actions.edit("session/7", { materials: [beds] });
  store.actions.edit(note, { kind: "task", text: "Water at dusk" });
  assert.deepEqual(filesOf(store, one(), "task").left, ["beds.csv", "torn.pdf"]);
  await carry(store, one(), at("task/2"), "task");
  assert.deepEqual([sent.at(-1)!.payload, store.actions.draft("session/7").materials], [{ text: "Water at dusk", subtree: false }, [beds]]);
});
