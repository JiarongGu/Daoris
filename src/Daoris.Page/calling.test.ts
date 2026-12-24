// Calling the person back: what an agent's question offers to pick from, and which of the things that wait bring the person back, once each.
import { test } from "node:test";
import assert from "node:assert/strict";
import { configureBridge, eventBus } from "@shenora/react";
import { askedIn } from "./src/core/navigation.ts";
import { answerWords, asked } from "./src/core/asked.ts";
import { calling, type Call } from "./src/core/calling.ts";
import { connect } from "./src/core/host.ts";
import { Store } from "./src/core/store.ts";
import { setLanguage, ui } from "./src/core/translate.ts";
import { entriesOf } from "./src/assistant/entries.ts";
import { row, taskRow } from "./src/gallery/row.ts";
import type { Permission, Row, SettingsView, WindowStatus } from "./src/gen/views.ts";

setLanguage("en");
const labels = (text: string) => asked(text).choices.map(({ label }) => label);

test("a question that ends in a list offers it, with what each choice means and which one the agent would take", () => {
  const { words, choices } = asked("March is planned.\n\nWhere should the **greenhouse** go?\n\n1. **Its own page** (recommended): the watering stays apart\n2. In the calendar — one list for everything\n3. Leave it out");
  assert.equal(words, "March is planned.\n\nWhere should the **greenhouse** go?");
  assert.deepEqual(choices.map(({ label, detail, recommended }) => [label, detail, !!recommended]), [
    ["Its own page", "the watering stays apart", true], ["In the calendar", "one list for everything", false], ["Leave it out", undefined, false]]);
  assert.deepEqual(labels("要不要把温室排进来？\n- 一起排\n- 单独排（推荐）"), ["一起排", "单独排"]);
  assert.deepEqual(labels("Should I go on? Here is what I could do:\n\n- Plan April\n- Stop here"), ["Plan April", "Stop here"]);
  assert.deepEqual(labels("请选一种排法：\n1. 按月\n2. 按苗床"), ["按月", "按苗床"]);
});

test("numbered or lettered choices above the question that closes the words are offered too", () => {
  const { words, choices } = asked("There are two ways.\n\n1. By month\n2. By bed\n\nWhich do you prefer?");
  assert.deepEqual([words, choices.map(({ label }) => label)], ["There are two ways.\n\nWhich do you prefer?", ["By month", "By bed"]]);
  assert.deepEqual(labels("A. 室内\nB. 门外\n\n摊位放哪边？选一个就行，放哪？"), ["室内", "门外"]);
  assert.deepEqual(labels("Where?\n\nA) Inside\n\nB) Outside"), ["Inside", "Outside"]);
});

test("a list that is no choice stays in the words, whole", () => {
  for (const text of [
    "Done:\n\n1. Moved the beds\n2. Fixed the dates\n\nShall I go on?",
    "Moved these:\n- the beds\n- the dates",
    "Which one?\n- only this",
    "Is this right?\n- [x] beds\n- [ ] dates",
    "Which script?\n1. ```sh\n   run a\n   ```\n2. b",
    "Which day?\n" + Array.from({ length: 12 }, (_, n) => `${n + 1}. day`).join("\n"),
    "Should the greenhouse be in it?",
  ]) assert.deepEqual(asked(text), { words: text, choices: [] }, text);
});

test("the answer an agent hears is the choice in its own words, with what the person added", () => {
  const { choices } = asked("Which?\n1. By month\n2. By bed");
  assert.equal(answerWords(choices, { options: [choices[1]!.id] }), "By bed");
  assert.equal(answerWords(choices, { options: [choices[0]!.id], text: "but skip June" }), "By month\nbut skip June");
  assert.equal(answerWords(choices, { options: [], delegated: true }), ui("attention.decideWords"));
});

const at = "2026-12-01T04:12:00Z", who = "Orchard · Summer", question = "It is planned.\nWhich beds come **first**?\n1. North\n2. South";
const talk = (id: string, fields: Partial<Row> = {}) => row("session/" + id, "session", { who, text: "Planting calendar", since: at, at, section: "active", signal: "live", acts: ["send"],
  evidence: { seq: 1, request: { session: id, role: "writer", brief: "", folder: "", place: { names: [] } } } as never, ...fields });
const waits = (id: string, fields: Partial<Row> = {}) => talk(id, { signal: "you", section: "needsYou", question, detail: { key: "views.state.WaitingOnPerson" }, ...fields });
const card = (seq: number, session: string) => ({ seq, version: 1, session, kind: "act.run@1", action: { key: "door.run" }, subject: session, input: "npm test\nmore", doors: ["shell"],
  askedAt: at, choices: [{ key: "once" }, { key: "refuse" }], deliversRefusalReason: true }) as Permission;

test("in the conversation the question offers its choices, and a visit finds the line it was asked on", () => {
  const line = row("session/7/entry/3", "entry", { voice: "agent", text: question }), session = waits("7");
  const rows = new Map([session, line, row("place/session/7", "page", { children: [line.id] })].map(each => [each.id, each]));
  const entry = entriesOf(session, { rows } as never).entries.find(({ kind }) => kind === "question") as { question: { detail: string; options: { label: string }[]; delegable?: boolean } };
  assert.deepEqual(entry.question.options.map(({ label }) => label), ["North", "South"]);
  assert.ok(entry.question.delegable && !entry.question.detail.includes("North"));
  assert.equal(askedIn(rows, session)?.id, line.id);
  assert.equal(askedIn(rows, { ...session, question: undefined }), undefined);
});

/// A window whose frames never come, as when it is minimised.
async function window(first: Row[], asks: Permission[] = []) {
  const calls: (Call | undefined)[] = [];
  let status: WindowStatus = { stream: 1, revision: 1, ready: true, asks }, rows = first, seq = 1, version = 1;
  const listed = (rows: Row[], waiting: string[], groups = rows.filter(({ within }) => !within).map(({ id }) => id)) =>
    [...rows, row("sessions", "list", { version: ++version, children: groups }), row("attention", "attention", { version, children: waiting })];
  const needing = (rows: Row[]) => rows.filter(({ signal, question, kind }) => signal === "you" && (question || kind === "task")).map(({ id }) => id);
  const store = new Store(async ({ place }) => ({ status, snapshot: { place, seq, rows: listed(rows, needing(rows)) } }), () => {}, async () => { throw Error("unused"); });
  store.hear(calling(call => calls.push(call)));
  await store.open({ place: "home" });
  return { store, calls,
    now(next: Row[], waiting = needing(next)) { rows = next; store.receive({ stream: status.stream, change: { seq: ++seq, remove: [], upsert: listed(next, waiting) } }); },
    ask(...asks: Permission[]) { store.status(status = { ...status, revision: status.revision + 1, asks }); },
    async restart(...asks: Permission[]) {
      store.status(status = { ...status, stream: status.stream + 1, revision: status.revision + 1, ready: false, asks: [] });
      store.status(status = { ...status, revision: status.revision + 1, ready: true, asks });
      await new Promise(resolve => setImmediate(resolve));
    } };
}
const settings = (notifications: boolean) => ({ general: { language: "en", theme: "system", layout: "reading", notifications } }) as SettingsView;

test("a question calls the person once, in the words the list uses, until it is answered, and the next one calls again", async () => {
  const { calls, now } = await window([talk("7")]);
  now([waits("7")]);
  assert.deepEqual(calls, [{ place: "session/7", title: ui("attention.asks", { who }), text: "Planting calendar\nWhich beds come first?" }]);
  now([waits("7", { version: 5, latest: "still" })]);
  assert.equal(calls.length, 1, "the same question under a newer picture is no news");
  now([talk("7")]);
  assert.deepEqual(calls.slice(1), [undefined], "once it is answered the call is taken back");
  now([waits("7", { question: "And June?" })]);
  assert.equal(calls.length, 3);
  assert.equal(calls[2]!.text, "Planting calendar\nAnd June?");
});

test("what waited before the window opened is on Home, and calls nobody", async () => {
  const { calls, now } = await window([waits("7")]);
  now([waits("7"), talk("8")]);
  assert.deepEqual(calls, []);
  now([waits("7"), waits("8")]);
  assert.deepEqual(calls.map(call => call?.place), ["session/8"]);
  assert.ok(calls[0]!.text!.endsWith(ui("calling.more", { number: "1" })), "it says that something else waits too");
});

test("a permission calls to its conversation, and neither a restart nor a card over a question repeats a call", async () => {
  const { calls, now, ask, restart } = await window([talk("7"), talk("8")]);
  ask(card(8, "7"));
  assert.deepEqual(calls, [{ place: "session/7", title: ui("ask.wants", { who: "Orchard", action: ui("door.run") }), text: "Planting calendar\nnpm test" }]);
  await restart(card(8, "7"));
  assert.equal(calls.filter(Boolean).length, 1, "the same ask comes back after a restart");
  ask();
  assert.equal(calls.at(-1), undefined);
  now([talk("7"), waits("8")]);
  ask(card(9, "8"));
  now([talk("7"), waits("8", { question: undefined })], []);
  ask();
  now([talk("7"), waits("8")]);
  assert.deepEqual(calls.filter(Boolean).map(call => call!.title), [ui("ask.wants", { who: "Orchard", action: ui("door.run") }), ui("attention.asks", { who }),
    ui("ask.wants", { who: "Orchard", action: ui("door.run") })]);
});

test("a decision leads to its task", async () => {
  const plan = (fields: Partial<Row>) => taskRow("c", "Open day notice", at, { section: "active", signal: "live", sessions: [], ...fields }, {});
  const { calls, now } = await window([plan({})]);
  now([plan({ signal: "you", section: "needsYou", detail: { key: "views.now.changes", args: { who } } })]);
  assert.deepEqual(calls, [{ place: "task/c", title: ui("views.now.changes", { who }), text: ui("ask.task", { task: "Open day notice" }) }]);
});

test("the setting and a muted request keep it quiet, and turning notifications on again brings up nothing old", async () => {
  const { store, calls, now, ask } = await window([talk("7"), talk("8")]);
  Object.assign(store.read(), { settings: settings(false) });
  now([waits("7"), talk("8")]);
  assert.deepEqual(calls, []);
  Object.assign(store.read(), { settings: settings(true) });
  now([waits("7", { version: 9 }), talk("8")]);
  assert.deepEqual(calls, []);
  now([waits("7"), waits("8", { navigation: { muted: true } as never })]);
  ask(card(9, "8"));
  assert.deepEqual(calls, []);
  const quiet = taskRow("m", "Muted", at, { section: "active", signal: "live", sessions: ["session/9"], navigation: { muted: true } as never }, {});
  now([quiet, waits("9", { within: "task/m" })]);
  assert.deepEqual(calls, []);
});

test("the page hands its calls to the desktop, and the desktop leads the page back to the place", async t => {
  const sent: { type: string; payload: unknown }[] = [], rows = (waiting: Row[]) => [...waiting, row("sessions", "list", { children: waiting.map(({ id }) => id) }),
    row("attention", "attention", { version: waiting[0]!.version, children: waiting.filter(({ question }) => question).map(({ id }) => id) })];
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const bridge = configureBridge({ defaultTimeoutMs: 1000, fallback: ({ type, payload }) => {
    if (type === "OPEN") return { status, snapshot: { place: "home", seq: 1, rows: rows([talk("7")]) } };
    sent.push({ type, payload });
    return { retryable: false };
  } });
  globalThis.requestAnimationFrame = () => 0;
  t.after(() => { bridge.dispose(); delete (globalThis as { requestAnimationFrame?: unknown }).requestAnimationFrame; });
  const store = await connect(), went: unknown[][] = [];
  await new Promise(resolve => setImmediate(resolve));
  store.leads((...to) => went.push(to));
  eventBus.emit({ module: "VIEWS", type: "CHANGE", payload: { stream: 1, change: { seq: 2, remove: [], upsert: rows([waits("7", { version: 2 })]) } } });
  await new Promise(resolve => setImmediate(resolve));
  assert.deepEqual(sent.filter(({ type }) => type === "CALL").map(({ payload }) => (payload as Call).place), ["session/7"]);
  eventBus.emit({ module: "VIEWS", type: "VISIT", payload: { place: "session/7" } });
  eventBus.emit({ module: "VIEWS", type: "VISIT", payload: { place: "home" } });
  assert.deepEqual(went, [["session/7", "answer"], ["home", "attention"]]);
});
