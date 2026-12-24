// Another model, effort or account picked in the conversation itself (note 195): what a pick asks of the host, when it waits, what stands under the words, and
// what a person reads where it cannot be done. Over the Store and the presses the window uses.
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
const [{ openSwitch }, { switched }, { Window }, { setLanguage, ui }, { choosingAt, inUse, readAccounts, waitsFor }, { offersOf }, { relayingAt }, { catalogueOf }, { handover }, { RunSwitch, EffortPicker }, { row }] = await Promise.all(["/src/gallery/switching.ts", "/src/gallery/frames.ts",
  "/src/places/window.tsx", "/src/core/translate.ts", "/src/core/choosing.ts", "/src/core/pressing.ts", "/src/core/relaying.ts", "/src/molecules/models.ts", "/src/assistant/lines.ts", "@daoris/ui/prompt", "/src/gallery/row.ts"].map(load));
setLanguage("en");

const summer: Cast = { provider: "Orchard", model: "Summer 5.1", effort: "medium" }, autumn: Cast = { provider: "Meadow", model: "Autumn 5.1", effort: "high" };
/// The element that opens at `at`, whole.
function whole(html: string, at: number, tag: string) {
  const marks = new RegExp(`<(/?)${tag}\\b`, "g");
  let depth = 0;
  marks.lastIndex = at;
  for (let mark; (mark = marks.exec(html));) if ((depth += mark[1] ? -1 : 1) === 0) return html.slice(at, mark.index);
  return "";
}
const plain = (html: string) => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ").trim();
const tick = (ms = 40) => new Promise(done => setTimeout(done, ms));
async function open(id: string) {
  const { store, sent, finish, listed }: { store: Store; sent: PressRequest[]; finish: () => void; listed: () => void } = await openSwitch(id, (paint: () => void) => paint(), 0);
  const here = () => store.read().rows.get(switched)!, moves = () => sent.filter(({ verb }) => verb === "move").map(({ row, payload }) => ({ row, payload }));
  const drawn = () => renderToStaticMarkup(createElement(Window, { store }));
  /// The end of the line under the words: the gauge, and the group that changes who is at work.
  const foot = () => {
    const html = drawn(), at = html.search(/<span[^>]*class="du-prompt-run-switch"/), group = at < 0 ? "" : whole(html, at, "span"), gauge = html.match(/<button[^>]*class="du-context-gauge".*?<\/button>/s)?.[0] ?? "";
    return { group, gauge, chips: [...group.matchAll(/<button[^>]*>.*?<\/button>/gs)].map(([html]) => ({ html, text: plain(html), label: html.match(/aria-label="([^"]*)"/)?.[1] })) };
  };
  const notices = () => { const html = drawn(); return [...html.matchAll(/<div class="du-prompt-notice"/g)].map(({ index }) => plain(whole(html, index, "div"))); };
  return { store, sent, finish, listed, here, moves, drawn, foot, notices };
}

test("what a person picks goes out as they picked it, and what they left to Daoris is left out", async () => {
  const { store, here, moves } = await open("switch");
  assert.deepEqual(inUse(store.read().rows, here()), { ...summer, account: undefined }, "an account Daoris chose is not one the person chose");
  store.actions.edit(switched, { text: "And the sign at the gate?" });
  store.choosing.take(switched, autumn);
  assert.deepEqual(moves(), [{ row: switched, payload: autumn }]);
  assert.ok(!("account" in (moves()[0]!.payload as object)));
  await tick();
  assert.deepEqual(inUse(store.read().rows, here()), { ...autumn, account: undefined });
  // The default effort is no level, so it goes out as nothing.
  store.choosing.take(switched, { ...autumn, effort: undefined, account: "night" });
  assert.deepEqual(moves()[1]!.payload, { provider: "Meadow", model: "Autumn 5.1", account: "night" });
  await tick();
  assert.deepEqual(inUse(store.read().rows, here()), { provider: "Meadow", model: "Autumn 5.1", effort: undefined, account: "night" }, "the one they chose is held to");
  assert.equal(store.actions.draft(switched).text, "And the sign at the gate?", "the words being written are left alone");
  store.choosing.take(switched, { provider: "Meadow", model: "Autumn 5.1", account: "night" });
  assert.equal(moves().length, 2, "what is at work already is no change");
});

test("a pick made while it works waits for the turn, can be taken back or replaced, and is asked once", async () => {
  const { store, here, moves, finish, notices } = await open("switch-waiting");
  assert.deepEqual([moves().length, store.choosing.at(switched), waitsFor(here())], [0, autumn, "turn"]);
  assert.ok(notices().some(text => text.includes("Autumn 5.1 · high") && text.includes(ui("choose.now")) && text.includes("Cancel")), notices().join("\n"));
  store.choosing.take(switched, { ...summer, effort: "high" });
  assert.equal(store.choosing.at(switched)!.effort, "high", "the last pick stands");
  store.choosing.take(switched, summer);
  assert.equal(store.choosing.at(switched), undefined, "picking the one at work takes it back");
  store.choosing.take(switched, autumn);
  store.choosing.drop(switched);
  assert.ok(!notices().some(text => text.includes("Autumn 5.1")));
  store.choosing.take(switched, autumn);
  finish();
  assert.deepEqual(moves().map(({ payload }) => payload), [autumn]);
  assert.equal(store.choosing.at(switched), undefined);
  await tick();
  assert.equal(here().evidence.resolved!.model, "Autumn 5.1");
  assert.equal(moves().length, 1);
});

/// The same conversation as the host tells it next.
const next = (store: Store, seq: number, ...rows: Row[]) => store.receive({ stream: 1, change: { seq, upsert: rows, remove: [] } });

test("messages in the queue go first and the notice says so, and a conversation that ends takes the pick with it", async () => {
  const { store, here, moves, notices } = await open("switch-waiting");
  const queued = { number: 9, text: "Then the date.", state: { key: "status.queued" }, author: { key: "views.entry.message" }, acts: ["unsay"] };
  next(store, 2, { ...here(), version: 2, queue: [queued] } as Row);
  assert.equal(waitsFor(here()), "queue");
  assert.ok(notices().some(text => text.includes(ui("choose.after.queue", { to: "Autumn 5.1 · high" })) && !text.includes(ui("choose.now"))), "stopping this turn only starts the next message");
  next(store, 3, { ...here(), version: 3, section: "earlier", signal: "rest", acts: ["resume"], queue: undefined });
  assert.deepEqual([store.choosing.at(switched), moves().length], [undefined, 0]);
});

test("a press over a picture that was already old waits for the next one, once, and any other refusal is told with its reason", async () => {
  const { store, here } = await open("switch"), asked: number[] = [];
  let answer: object = { refusal: { words: { key: "views.moveRefused" }, text: "a turn of it is running" }, retryable: false };
  (store.actions as unknown as { invoke: (request: PressRequest) => Promise<object> }).invoke = async ({ verb, version }) => { if (verb === "move") asked.push(version); return answer; };
  store.choosing.take(switched, autumn);
  await tick();
  assert.deepEqual([asked, store.choosing.at(switched)], [[1], autumn]);
  assert.equal(store.actions.operation(switched, "move"), undefined, "it goes on waiting, so nothing has failed yet");
  next(store, 2, { ...here(), version: 2, section: "active", signal: "live", acts: ["send", "interrupt"] });
  assert.deepEqual(asked, [1]);
  next(store, 3, { ...here(), version: 3, section: "earlier", signal: "ok", acts: ["send", "move"] });
  await tick();
  assert.deepEqual([asked, store.choosing.at(switched)], [[1, 3], undefined], "a second one is not tried behind the person's back");
  assert.equal(store.actions.operation(switched, "move")!.reply!.refusal!.words.key, "views.moveRefused");
  // Nothing says what became of this one, so it stays to be asked about and no other goes out over it.
  answer = { refusal: { words: { key: "views.unavailable" } }, retryable: true };
  store.choosing.take(switched, autumn);
  await tick();
  store.choosing.take(switched, { ...summer, effort: "low" });
  assert.deepEqual([asked.length, store.choosing.at(switched)?.effort], [3, "low"]);
});

test("until the host has answered the pick stands as on its way, and a change of mind meanwhile is not lost", async () => {
  const { store, here, foot } = await open("switch"), asked: unknown[] = [];
  let answer = (_: object) => {};
  (store.actions as unknown as { invoke: (request: PressRequest) => Promise<object> }).invoke = ({ verb, payload }) => verb !== "move" ? Promise.resolve({ retryable: false }) : (asked.push(payload), new Promise(done => { answer = done; }));
  store.choosing.take(switched, { ...summer, effort: "high" });
  assert.deepEqual([store.choosing.at(switched), store.choosing.asking(switched)], [undefined, { ...summer, effort: "high" }]);
  assert.deepEqual(foot().chips.map(({ text }) => text), ["Summer 5.1", "high"], "the old level does not come back while nobody has answered");
  store.choosing.take(switched, { ...summer, effort: "high" });
  assert.equal(store.choosing.at(switched), undefined, "it is on its way already");
  store.choosing.take(switched, summer);
  assert.deepEqual([asked.length, store.choosing.at(switched)], [1, summer], "back to what is still at work waits for what is on its way");
  answer({ retryable: false });
  await tick();
  assert.equal(asked.length, 1, "the picture has yet to tell of it");
  next(store, 2, { ...here(), version: 2, section: "active", signal: "live", acts: ["stop"], evidence: { ...here().evidence, resolved: { ...summer, effort: "high" } } });
  assert.equal(store.choosing.asking(switched), undefined);
  next(store, 3, { ...here(), version: 3, section: "earlier", signal: "ok", acts: ["send", "move"] });
  assert.deepEqual(asked, [{ ...summer, effort: "high" }, summer]);
});

test("one that could not take over leaves the one at work, the reason and the words where they are", async () => {
  const { store, here, notices, foot } = await open("switch-refused");
  await tick();
  store.actions.edit(switched, { text: "Shorter, please." });
  assert.equal(store.choosing.at(switched), undefined);
  assert.ok(notices().some(text => text.includes("the sign-in has expired")), notices().join("\n"));
  assert.equal(here().evidence.resolved!.model, "Summer 5.1");
  assert.match(foot().chips[0]!.text, /Summer 5\.1/);
  assert.equal(store.actions.draft(switched).text, "Shorter, please.");
});

test("the model and its effort stand under the words, apart from how full the window is, and say what is to come", async () => {
  for (const [lang, model, effort, dialogs] of [["en", "Model: Summer 5.1", "Effort: medium", 2], ["zh-Hans", "模型：Summer 5.1", "推理强度：medium", 2]] as const) {
    setLanguage(lang);
    const { store, foot, drawn } = await open("switch"), { group, gauge, chips } = foot();
    assert.deepEqual(chips.map(({ label }) => label), [model, effort]);
    assert.equal(group.match(/aria-haspopup="dialog"/g)?.length, dialogs);
    assert.ok(gauge.includes("42%") && !gauge.includes("Summer"), "the gauge tells the window alone: " + gauge);
    assert.ok(drawn().indexOf("du-context-gauge") < drawn().indexOf("du-prompt-run-switch"));
    assert.equal(choosingAt(store), undefined);
  }
  setLanguage("en");
  const waiting = (await open("switch-waiting")).foot();
  assert.deepEqual(waiting.chips.map(({ text }) => text), ["Autumn 5.1", "high"]);
  assert.ok(waiting.chips[0]!.label!.includes("Summer 5.1") && waiting.chips[0]!.label!.includes("Autumn 5.1"), waiting.chips[0]!.label);
});

test("every way to change the model leads to the list first, and the role's own order is one step on", async () => {
  const { store, here, moves } = await open("switch");
  offersOf(store, here()).find(({ verb }: { verb: string }) => verb === "move")!.run();
  assert.deepEqual([choosingAt(store), relayingAt(store), moves().length], [switched, undefined, 0]);
});

test("without any account of a maker that lists models, a program that named none is still the one at work and others can be picked", async () => {
  const { store, here, foot, moves } = await open("switch-program"), current = inUse(store.read().rows, here());
  assert.deepEqual(foot().chips.map(({ text }) => text), ["Heath", "Default"]);
  const { models, value, cast } = catalogueOf(store.read().rows, current);
  assert.deepEqual([value.model, models[0]!.id, models[0]!.efforts], ["Heath", "Heath", undefined]);
  assert.ok(models.some(({ maker }: { maker: string }) => maker === "Meadow") && !JSON.stringify(models).includes("Codex"));
  assert.deepEqual(cast({ model: "Heath", effort: "deep" }), { provider: "Heath", model: undefined, effort: "deep", account: undefined });
  store.choosing.take(switched, cast({ model: "Heath", effort: "deep" }));
  assert.deepEqual(moves()[0]!.payload, { provider: "Heath", effort: "deep" });
  // Alone on this computer it is a list of one, with a way to write a name.
  const only = new Map([row("accounts", "accounts", { providers: store.read().rows.get("accounts")!.providers!.filter(({ provider }) => provider === "Heath") })].map(row => [row.id, row]));
  const one = catalogueOf(only, current);
  assert.deepEqual([one.models.length, one.makers[0]!.named], [1, true]);
  const accounts = store.read().rows.get("accounts")!.providers!;
  const empty = { ...accounts[0]!, provider: "Idle", accounts: [], catalog: [] };
  const live = catalogueOf(only, current, undefined, [empty, ...accounts]);
  assert.equal(live.makers[0]!.name, "Heath", "the program in use comes before an unconfigured maker");
  assert.ok(live.makers.findIndex(m => m.name === "Meadow") < live.makers.findIndex(m => m.name === "Idle"));
});

test("accounts nobody has read are read when a list is opened and not before, once", async () => {
  const { store, sent, listed, here } = await open("switch-unread"), asked = () => sent.filter(({ row, verb }) => row === "accounts" && verb === "inspect").length;
  const levels = () => catalogueOf(store.read().rows, inUse(store.read().rows, here())).models[0]!.efforts;
  assert.deepEqual([asked(), levels()], [0, undefined]);
  void readAccounts(store);
  void readAccounts(store);
  assert.equal(asked(), 1);
  listed();
  await tick();
  assert.deepEqual(catalogueOf(store.read().rows, inUse(store.read().rows, here())).models.find(({ id }: { id: string }) => id === "Orchard · Summer 5.1")!.efforts, ["minimal", "low", "medium", "high"]);
  void readAccounts(store);
  assert.equal(asked(), 1, "they have answered");
});

test("an account the person chose stays chosen when only the effort changes", () => {
  const accounts = row("accounts", "accounts", { providers: [{ provider: "Meadow", accounts: ["day", "night"].map(name => ({ name, enabled: true, ready: true, busy: false, canConnect: true, phase: "signedIn", usage: [], models: ["Autumn 5.1"], catalog: [{ name: "Autumn 5.1", efforts: ["low", "high"] }] })) }] as never });
  const { value, cast } = catalogueOf(new Map([[accounts.id, accounts]]), { ...autumn, account: "night" });
  assert.equal(value.account, "Meadow/night");
  assert.deepEqual(cast({ ...value, effort: "low" }), { provider: "Meadow", model: "Autumn 5.1", effort: "low", account: "night" });
  assert.equal(cast({ ...value, account: null }).account, undefined);
  // One that has been turned off since is not in the list, and is still what holds until another is picked.
  const gone = catalogueOf(new Map(), { ...autumn, account: "night" });
  assert.equal(gone.cast(gone.value).account, "night");
});

test("where the account changed along with the effort, the hand-over tells both", () => {
  const line = row("session/75/limit/9", "limit", { detail: { key: "views.move.ran", args: { from: "Orchard · Summer", to: "Orchard · Summer" } },
    evidence: { seq: 9, move: { session: "75", from: { provider: "Orchard", model: "Summer", effort: "low", account: "day" }, to: { provider: "Orchard", model: "Summer", account: "night" }, why: "agent", pinned: false, except: [] } } as never });
  const { from, to } = handover(line, "Handed over");
  assert.match(from.model, /day · low/);
  assert.match(to.model, /night · Default/);
});

test("the effort list says what the default is, keeps a level nobody reported in sight, and does not offer what cannot be set", () => {
  const draw = (props: object) => renderToStaticMarkup(createElement(EffortPicker, { efforts: [], onChange() {}, ...props }));
  const fixed = draw({ value: undefined, model: { id: "a", name: "A", efforts: [] } });
  assert.match(fixed, /aria-disabled="true"/);
  assert.doesNotMatch(fixed, /<button[^>]* disabled/, "the reason can still be read from the keyboard");
  const group = renderToStaticMarkup(createElement(RunSwitch, { label: "Model and effort", name: "Summer 5.1", onOpen() {}, effort: { efforts: [], value: "deep", onChange() {} } }));
  assert.match(group, /role="group"[^>]*aria-label="Model and effort"/);
  assert.match(group, /deep/);
});
