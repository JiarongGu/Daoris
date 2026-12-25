// How deeply the same model thinks, and who goes on, told as what they are (note 202): an effort is no hand-over, what comes stands apart from what is at work and
// from what really answered, and what a change costs is said from the record. Over the Store and the parts the window draws.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import type { Cast, PressRequest, Row } from "./src/gen/views.ts";
import type { Store } from "./src/core/store.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const load = (path: string) => server.ssrLoadModule(path);
const [{ openSwitch }, { switched }, { openCircle }, { Window }, { setLanguage, ui }, running, { entriesOf }, { noteOn }, { catalogueOf }, { inUse, choosingAt }, { relayOf }, { carriers }, { row }, { shortcut }, { ModelCatalogue, RunSwitch }] =
  await Promise.all(["/src/gallery/switching.ts", "/src/gallery/frames.ts", "/src/gallery/circle.ts", "/src/places/window.tsx", "/src/core/translate.ts", "/src/core/running.ts", "/src/assistant/entries.ts",
    "/src/molecules/switching.ts", "/src/molecules/models.ts", "/src/core/choosing.ts", "/src/organisms/relaying.tsx", "/src/core/context.ts", "/src/gallery/row.ts", "/src/core/shortcuts.ts", "@daoris/ui/prompt"].map(load));
const { levelIn } = await load("/@fs/" + import.meta.dirname.replaceAll("\\", "/") + "/../../packages/ui/src/prompt/pickers/catalogue.ts") as typeof import("../../packages/ui/src/prompt/pickers/catalogue");
setLanguage("en");

const summer: Cast = { provider: "Orchard", model: "Summer 5.1", effort: "medium" }, autumn: Cast = { provider: "Meadow", model: "Autumn 5.1", effort: "high" };
const plain = (html: string) => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ").trim(), tick = (ms = 40) => new Promise(done => setTimeout(done, ms));
/// The element that opens at `at`, whole.
function whole(html: string, at: number, tag: string) {
  const marks = new RegExp(`<(/?)${tag}\\b`, "g");
  let depth = 0;
  marks.lastIndex = at;
  for (let mark; (mark = marks.exec(html));) if ((depth += mark[1] ? -1 : 1) === 0) return html.slice(at, mark.index);
  return "";
}
function pageOf(store: Store) {
  const drawn = () => renderToStaticMarkup(createElement(Window, { store }));
  const group = () => { const html = drawn(), at = html.search(/<span[^>]*class="du-prompt-run-switch"/); return at < 0 ? "" : whole(html, at, "span"); };
  const chips = () => [...group().matchAll(/<button([^>]*)>.*?<\/button>/gs)].map(([html, attributes]) => ({ text: plain(html!), tone: attributes!.match(/data-tone="(\w+)"/)?.[1], label: attributes!.match(/aria-label="([^"]*)"/)?.[1] ?? "" }));
  const notices = () => { const html = drawn(); return [...html.matchAll(/<div class="du-prompt-notice"/g)].map(({ index }) => plain(whole(html, index, "div"))); };
  return { drawn, group, chips, notices, gauge: () => drawn().includes("du-context-gauge") };
}
async function open(id: string) {
  const { store, sent, finish }: { store: Store; sent: PressRequest[]; finish: () => void } = await openSwitch(id, (paint: () => void) => paint(), 0);
  const here = () => store.read().rows.get(switched)!, moves = () => sent.filter(({ verb }) => verb === "move").map(({ payload }) => payload);
  return { store, sent, finish, here, moves, ...pageOf(store) };
}
const next = (store: Store, seq: number, ...rows: Row[]) => store.receive({ stream: 1, change: { seq, upsert: rows, remove: [] } });

// A conversation as its page holds it, made of the lines given.
const id = "session/80", place = (...lines: Row[]) => new Map([row(id, "session", { who: "Orchard · Summer 5.1", evidence: { seq: 1, resolved: summer, request: { session: "80", role: "writer", place: { names: [] }, lessons: [] } } as never }),
  row("place/" + id, "page", { children: lines.filter(({ kind }) => kind !== "run").map(({ id }) => id) }), ...lines].map(row => [row.id, row]));
const moved = (n: number, from: Cast, to: Cast, more: object = {}, key = "views.move.ran") => row(`${id}/limit/${n}`, "limit", { words: { key: "views.limit.handover" }, detail: { key, args: { from: "Orchard · Summer 5.1 · " + from.effort, to: "Orchard · Summer 5.1 · " + to.effort, why: "no" } },
  evidence: { seq: n, move: { session: "80", from, to, why: "agent", pinned: false, except: [], byPerson: true, ...more } } as never });
const run = (n: number, how: string, cast = summer, fill = 61_000) => row(`${id}/run/${n}`, "run", { words: { key: "views.run", args: { number: String(n) } }, evidence: { seq: n, opening: { run: n, how, cast, fill, pinned: false } } as never });
const turn = (n: number, on: number, asked: Cast, ran?: Cast, ...inside: Row[]) => row(`${id}/turn/${n}`, "turn", { words: { key: "views.turn", args: { number: String(n) } }, ended: "2026-12-01T11:50:00Z", state: { key: "status.yielded" }, children: inside.map(({ id }) => id),
  evidence: { seq: n, turn: { run: on, turn: n, input: 1, session: "80" }, requested: asked, ran } as never });
const deep = { ...summer, effort: "high" };
const told = (rows: Map<string, Row>, line: string) => entriesOf(rows.get(id)!, { rows, receipts: [] }).entries.find((entry: { id: string }) => entry.id === line);

test("a change of effort is a line about the effort, and only another model or account is a hand-over", () => {
  const first = turn(1, 1, summer, summer, run(1, "cold")), change = moved(3, summer, deep);
  const line = told(place(first, change), change.id);
  assert.equal(line.kind, "step");
  assert.match(line.title, /Effort medium → high/);
  assert.match(line.title, new RegExp(ui("tune.next")));
  assert.doesNotMatch(line.title, /take over|took over|Orchard|request/i);
  assert.equal(line.from.id, told(place(first, change), first.id).turn.from.id, "whoever it is goes on in the same breath");
  assert.ok(line.facts.length > 0, "the record is still under it");
  const account = moved(3, { ...summer, account: "day" }, { ...summer, account: "night" }), model = moved(3, summer, autumn);
  for (const other of [account, model]) assert.equal(told(place(first, other), other.id).kind, "handoff");
  // Where a role's order changed it, that is said before.
  const own = { ...moved(3, summer, deep, { byPerson: undefined }), words: { key: "views.limit.move" } };
  assert.match(told(place(first, own), own.id).title, /^Moved on at a limit · Effort/);
  const back = moved(3, deep, summer, { back: "that level is not available" }, "views.move.back"), stays = told(place(first, back), back.id);
  assert.deepEqual([stays.kind, stays.title, stays.problem, stays.state], ["step", ui("tune.failed", { from: "medium", to: "high" }), "that level is not available", "failed"]);
});

test("the live run confirms an adjustment immediately, even with a later cold start or an earlier page missing", () => {
  const level = moved(3, summer, deep, { inPlace: true });
  const rows = place(level);
  assert.deepEqual(running.wentOn(rows, rows.get(id)!, level), { how: "kept" });
  const cold = place(level, turn(2, 2, deep, deep, run(2, "cold")), run(2, "cold"));
  assert.deepEqual(running.wentOn(cold, cold.get(id)!, level), { how: "kept" });
});

test("for a reopen, the run that answered says whether it had to read the conversation", () => {
  const first = turn(1, 1, summer, summer, run(1, "cold")), change = moved(3, summer, deep), went = (...after: Row[]) => { const rows = place(first, run(1, "cold"), change, ...after); return running.wentOn(rows, rows.get(id)!, change); };
  assert.equal(went(), undefined, "nothing has answered since");
  assert.deepEqual(went(turn(2, 1, deep, deep)), { how: "kept" });
  assert.deepEqual(went(turn(2, 2, deep, deep, run(2, "warm")), run(2, "warm")), { how: "kept" });
  assert.deepEqual(went(turn(2, 2, deep, deep, run(2, "cold")), run(2, "cold")), { how: "read", size: 61_000 });
  const started = { ...turn(2, 1, deep), ended: undefined, evidence: { seq: 2 } } as Row;
  assert.equal(went(started), undefined, "a turn that is only being opened has shown nothing yet");
  const later = place(change, turn(2, 7, deep, deep));
  assert.equal(running.wentOn(later, later.get(id)!, change), undefined, "the run it began with is not on the page, so nobody can say");
  const read = place(first, run(1, "cold"), change, turn(2, 2, deep, deep, run(2, "cold")), run(2, "cold"));
  assert.match(told(read, change.id).title, new RegExp(ui("tune.read", { size: "61K" }).replace(/[()]/g, "\\$&")));
  assert.match(told(place(first, run(1, "cold"), change, turn(2, 1, deep, deep)), change.id).title, new RegExp(ui("tune.kept")));
  // Another model read it too, and its card says how much.
  const other = moved(3, summer, autumn), taken = place(first, run(1, "cold"), other, turn(2, 2, autumn, autumn, run(2, "cold", autumn)), run(2, "cold", autumn));
  assert.equal(told(taken, other.id).handoff.note, ui("relay.took.read", { size: "61K" }));
});

test("a turn that ran at another effort than was chosen says so, and one whose maker reported none claims nothing", () => {
  const marked = (asked: Cast, ran?: object) => told(place(turn(1, 1, asked, ran as Cast)), `${id}/turn/1`).turn.wanted;
  assert.equal(marked(deep, summer), "high");
  assert.deepEqual([marked(deep, deep), marked(deep, { ...summer, effort: undefined }), marked({ ...summer, effort: undefined }, summer), marked({ ...summer, effort: "default" }, summer), marked(deep, { ...deep, effort: "High" }), marked(deep)], Array(6).fill(undefined));
  const { drawn } = { drawn: (wanted?: string) => running.strayed({ requested: { ...summer, effort: wanted }, ran: summer } as never) };
  assert.deepEqual([drawn("high"), drawn("medium")], [true, false]);
});

test("the line under the words keeps apart what is at work, what comes and what really answered", async () => {
  const { store, here, chips, drawn } = await open("switch-tuned");
  assert.deepEqual(chips().map(({ text, tone }) => [text, tone]), [["Summer 5.1", "neutral"], ["high", "warning"]]);
  assert.ok(chips()[1]!.label.includes(ui("tune.strayed", { effort: "high", ran: "medium" })), chips()[1]!.label);
  assert.match(plain(drawn()), /medium\s+high was chosen/, "the turn itself says it too");
  // Once another level is on its way the old difference is no longer the point.
  store.choosing.take(switched, { ...summer, effort: "low" });
  assert.equal(chips()[1]!.text, "low");
  assert.ok(!chips()[1]!.label.includes("really"), chips()[1]!.label);
  assert.equal(here().id, switched);
});

test("while only the effort changes the window stays in sight and nobody is waited for", async () => {
  const { store, here, chips, gauge, drawn } = await open("switch"), line = { ...moved(9, summer, deep, {}, "views.move.opening"), id: switched + "/limit/9" }, page = store.read().rows.get("place/" + switched)!;
  const opening = { ...here(), version: 2, section: "active", signal: "live", acts: ["stop"], detail: { key: "views.relay.opening", args: { from: "Orchard · Summer 5.1 · medium", to: "Orchard · Summer 5.1 · high" } } } as Row;
  next(store, 2, opening, line, { ...page, version: 2, children: [...page.children, line.id] });
  assert.ok(gauge());
  assert.deepEqual(chips().map(({ text }) => text), ["Summer 5.1", "high"], "the record already tells what comes, whatever is still at work");
  assert.match(plain(drawn()), new RegExp(ui("tune.changing", { to: "high" })));
  assert.doesNotMatch(plain(drawn()), /take over/);
  const relay = { ...line, evidence: { ...line.evidence, move: { ...line.evidence.move!, to: autumn } }, detail: { key: "views.move.opening", args: { from: "Orchard · Summer 5.1", to: "Meadow · Autumn 5.1" } } } as Row;
  next(store, 3, { ...opening, version: 3, detail: { key: "views.relay.opening", args: { from: "Orchard · Summer 5.1", to: "Meadow · Autumn 5.1" } } }, { ...relay, version: 3 });
  assert.ok(!gauge(), "another model has a window of its own, and it has not opened it");
  assert.match(plain(drawn()), /Waiting for Meadow · Autumn 5\.1 to take over/);
});

test("what waits is told as what it is, with who answers until then", async () => {
  const { store, notices } = await open("switch-tuning"), tune = notices().find(text => text.includes("effort"))!;
  assert.ok(tune.includes(ui("tune.after.queue", { to: "high" })) && tune.includes(ui("tune.until", { from: "medium" })), notices().join("\n"));
  assert.ok(!tune.includes(ui("tune.now")), "stopping this turn only starts the next message");
  const other = await open("switch-waiting"), model = other.notices().find(text => text.includes("Autumn 5.1"))!;
  assert.ok(model.includes(ui("choose.after.turn", { to: "Autumn 5.1 · high" })) && model.includes(ui("choose.until", { from: "Summer 5.1 · medium" })), model);
  other.store.choosing.take(switched, { ...summer, effort: "low" });
  assert.ok(other.notices().some(text => text.includes(ui("tune.after.turn", { to: "low" })) && text.includes(ui("tune.now"))), other.notices().join("\n"));
  store.choosing.drop(switched);
  assert.ok(!notices().some(text => text.includes("effort")));
});

test("a change that did not happen says what did not change, why, and what can be done", async () => {
  const { store, notices, moves, chips } = await open("switch-refused");
  await tick();
  const told = () => notices().find(text => text.includes("the sign-in has expired")) ?? "";
  assert.ok(told().startsWith(ui("choose.failed", { to: "Autumn 5.1 · high", from: "Summer 5.1 · medium" })), notices().join("\n"));
  assert.ok(told().includes(ui("retry")) && told().includes(ui("choose.another")));
  assert.equal(notices().filter(text => text.includes("sign-in has expired")).length, 1, "it is told once");
  store.choosing.take(switched, { ...summer, effort: "high" });
  await tick();
  assert.ok(told().startsWith(ui("tune.failed", { to: "high", from: "medium" })), notices().join("\n"));
  assert.deepEqual([moves().length, chips()[1]!.text], [2, "medium"]);
  // Nobody knows what became of one that was lost, so nothing is claimed about it.
  (store.actions as unknown as { invoke: () => Promise<object> }).invoke = async () => ({ refusal: { words: { key: "views.pressTimeout" } }, retryable: true });
  store.choosing.take(switched, autumn);
  await tick();
  assert.ok(notices().some(text => text.startsWith(ui("choose.unsure", { to: "Autumn 5.1 · high" })) && text.includes(ui("retry"))), notices().join("\n"));
  assert.ok(!notices().some(text => text.includes("Not changed")));
});

test("before anything is picked the list says what it would mean for this conversation", async () => {
  const { store, here } = await open("switch"), note = (cast: Cast, row = here()) => { const listed = catalogueOf(store.read().rows, inUse(store.read().rows, row)); return noteOn(store, row, listed)(listed.choiceOf(cast)); };
  assert.equal(note(summer).text, ui("choose.same"));
  assert.ok(note(deep).text.startsWith(ui("tune.same")) && note(deep).text.includes(ui("tune.may", { size: "84K" })), note(deep).text);
  assert.ok(note(autumn).text.includes(ui("choose.keeps")) && note(autumn).text.includes(ui("choose.reads", { size: "84K" })), note(autumn).text);
  assert.equal(note(autumn).tone, undefined);
  const busy = { ...here(), acts: ["send", "interrupt"] } as Row;
  assert.ok(note(deep, busy).text.startsWith(ui("tune.later.turn")) && note(autumn, busy).text.includes(ui("choose.later.turn")));
  // One whose window cannot hold what is here is told before, not after.
  const small = { ...here(), id: "session/76" } as Row, held = row("session/76/entry/1", "entry", { evidence: { seq: 1, fill: { run: 1, session: "76", live: { model: "Summer 5.1", tokens: 700_000, window: 1_000_000 } } } as never });
  next(store, 2, small, held, row("place/session/76", "page", { children: [held.id] }));
  const grove = note({ provider: "Grove", model: "Autumn 5.1" }, small);
  assert.deepEqual([grove.tone, grove.text.includes(ui("choose.small", { size: "700K", window: "400K" }))], ["warning", true], grove.text);
  // What a change here cost before is known, so it is told instead of what it may cost.
  const before = await open("switch-tuned"), listed = catalogueOf(before.store.read().rows, inUse(before.store.read().rows, before.here()));
  const again = noteOn(before.store, before.here(), listed)(listed.choiceOf({ ...summer, effort: "low" }));
  assert.ok(again.text.includes(ui("tune.last.read")) && !again.text.includes(ui("tune.may", { size: "61K" })), again.text);
});

test("a name and a level are found in one go, and a name that merely looks like one is left whole", () => {
  const models = [{ id: "a", name: "Summer 5.1", maker: "Orchard", efforts: ["low", "medium", "high"] }, { id: "b", name: "Autumn High", maker: "Meadow", efforts: ["low"] }, { id: "c", name: "Pebble", maker: "Brook" }];
  assert.deepEqual(levelIn(models, [], "summer high"), { query: "summer", level: "high" });
  assert.deepEqual(levelIn(models, [{ id: "high", name: "高" }], "summer med"), { query: "summer", level: "medium" });
  assert.deepEqual([levelIn(models, [], "autumn high"), levelIn(models, [], "high"), levelIn(models, [], "summer h"), levelIn(models, [], "winter high"), levelIn(models, [], "summer deep")], Array(5).fill(undefined));
  // A word that only stands in what is said about a model names nobody. A level half written still gives way to it.
  const praised = [{ ...models[0]!, detail: "Holds high standards, medium rare" }];
  assert.deepEqual([levelIn(praised, [], "summer high"), levelIn(praised, [], "summer med")], [{ query: "summer", level: "high" }, undefined]);
  assert.equal(typeof ModelCatalogue, "function");
});

test("in a chat of several each one's model stands under their own name, and only the one spoken to has it at hand", async () => {
  const { store } = await openCircle((paint: () => void) => paint()), { chips, group, notices } = pageOf(store), chat = "session/60";
  store.actions.edit(chat, { to: [chat, "session/61", "session/62"] });
  assert.match(plain(group()), new RegExp(ui("choose.several", { number: "3" })));
  assert.equal(chips().length, 1);
  store.actions.edit(chat, { to: ["session/61"] });
  assert.deepEqual(chips().slice(1).map(({ text }) => text), ["Autumn 5.1", "high"]);
  assert.match(group(), new RegExp(`aria-label="${ui("choose.title", { who: "Moss" })}"`));
  // Fern is writing, so theirs waits and says whose it is.
  store.choosing.take("session/62", { provider: "Orchard", model: "Summer 5.1", effort: "high" });
  assert.ok(notices().some(text => text.startsWith("Fern · " + ui("tune.after.turn", { to: "high" }))), notices().join("\n"));
  store.actions.edit(chat, { to: ["session/62"] });
  assert.deepEqual(chips().slice(1).map(({ text, tone }) => [text, tone]), [["Summer 5.1", "neutral"], ["high", "accent"]]);
  assert.equal(choosingAt(store), undefined);
  const { rows } = store.read();
  assert.deepEqual(["session/60", "session/61"].map(id => running.seatRow(rows, rows.get(chat)!, id).evidence.resolved.model), ["Summer 5.1", "Autumn 5.1"]);
});

test("who worked here is one model with the efforts it was put on, and the list of relays holds none of them", async () => {
  const of = (n: number, cast: Cast) => ({ run: n, cast, whole: true, entries: n, sent: n, brought: [] });
  assert.deepEqual(carriers([of(1, summer), of(2, deep), of(3, autumn)], { ...autumn, effort: "low" }).map(({ cast, efforts, again }: { cast: Cast; efforts: string[]; again: number }) => [cast.model, efforts, again]),
    [["Summer 5.1", ["medium", "high"], 1], ["Autumn 5.1", ["high", "low"], 0]]);
  const { store, here } = await open("switch-tuned"), { steps } = relayOf({ store, row: here(), page: switched }, undefined, { go() {}, visit() {} });
  assert.deepEqual(steps.map(({ to }: { to: string }) => to), ["Orchard · Summer 5.1"]);
});

test("the list opens from the keyboard anywhere in the conversation", () => {
  assert.equal(shortcut({ key: "M", ctrlKey: true, shiftKey: true, altKey: false, metaKey: false, isComposing: false, keyCode: 77 }), "model");
});

test("a difference that is told takes no more room than the level itself", () => {
  const draw = (props: object) => renderToStaticMarkup(createElement(RunSwitch, { label: "Model", name: "Summer 5.1", onOpen() {}, effort: { efforts: [], value: "high", onChange() {}, ...props } }));
  assert.match(draw({ strayed: "Really ran at medium" }), /aria-label="[^"]*high[^"]*Really ran at medium"[^>]*data-tone="warning"/);
  assert.doesNotMatch(draw({}), /data-tone="warning"/);
  assert.doesNotMatch(draw({ strayed: "Really ran at medium", now: "low" }).replace(/data-tone="neutral"/g, ""), /Really ran/, "what comes is told alone while it waits");
});
