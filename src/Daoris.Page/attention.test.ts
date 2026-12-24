// What waits for the person, as Home and a task's page draw it: who waits and why, one thing open at a time, and nothing asked twice.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { Store } from "./src/core/store.ts";
import { waiting } from "./src/core/team.ts";
import { row } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";
import type { Permission, PressReply, PressRequest, Row, WindowStatus } from "./src/gen/views.ts";

async function load() {
  const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components,
    optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  try {
    const [{ Attention, Requests, SignIn }, { Speaking }, { nextRequest }, { setLanguage, ui }] = await Promise.all(["/src/organisms/attention.tsx",
      "/src/assistant/speaking.tsx", "/@fs/" + components.alias[1]!.replacement.replace("$1/index.ts", "prompt/index.ts"), "/src/core/translate.ts"].map(path => vite.ssrLoadModule(path))) as Record<string, any>[] as any;
    return { Attention, Requests, SignIn, Speaking, nextRequest, setLanguage, ui };
  } finally { await vite.close(); }
}
const { Attention, Requests, SignIn, Speaking, nextRequest, setLanguage, ui } = await load();

const at = "2026-12-01T04:12:00Z", summer = "Orchard · Summer", spring = "Meadow · Spring";
const talk = (id: string, fields: Partial<Row>) => row("session/" + id, "session", { who: summer, within: "task/a", since: at, at, section: "active",
  evidence: { request: { session: id, role: "writer", brief: "", folder: "", place: { names: [] } } } as never, ...fields });
const asker = talk("7", { question: "Should the greenhouse be in it?", signal: "you", section: "needsYou", acts: ["send", "stop"], detail: { key: "views.state.WaitingOnPerson" } });
const runner = talk("8", { who: spring, within: "task/b", signal: "you" });
const task = (id: string, text: string, fields: Partial<Row> = {}, work: object = {}) => row("task/" + id, "task", { text, at, section: "active", signal: "live", sessions: [], ...fields,
  task: { repository: "", role: "writer", brief: "", notes: [], lessons: [], materials: [], blockers: [], steering: [], affected: [], targets: [], retrospectives: [], revision: 4,
    noteCount: 0, passed: 0, coverage: { key: "map.pending" }, branch: "", folder: "", ...work } as never });
const calendar = task("a", "Planting calendar", { sessions: [asker.id] }, { talk: { row: asker.id, verb: "send" } });
const soil = task("b", "Soil log", { sessions: [runner.id] });
const notice = task("c", "Open day notice", { signal: "you", section: "needsYou", detail: { key: "views.now.changes", args: { who: spring } },
  acts: ["accept", "claim", "redirect", "stop", "note"] }, { talk: { row: "task/c", verb: "redirect" },
  steering: ["stop", "redirect"].map(action => ({ action, single: true, count: 1 })),
  result: { text: "Gates open at ten", writer: "9", changes: 0, number: 1, reading: false, verdict: { key: "views.review.fix" }, findings: "The rain date is missing" } });
const card: Permission = { seq: 8, version: 9, session: "8", kind: "act.run@1", action: { key: "door.run" }, subject: "8", input: "npm test", doors: ["shell"], askedAt: at,
  choices: [{ key: "once" }, { key: "refuse" }, { key: "always", args: { scope: "garden" } }], deliversRefusalReason: true } as Permission;
const every = [asker, runner, calendar, soil, notice, row("attention", "attention", { children: [asker.id, notice.id] }), row("sessions", "list", { children: ["task/a", "task/b", "task/c"] })];

async function open(rows: Row[] = every, asks: Permission[] = [card], press?: (request: PressRequest) => Promise<PressReply>) {
  setLanguage("en");
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks };
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); }, press);
  await store.open({ place: "home" });
  return { store, status };
}
const draw = (store: Store, part = Attention, props = {}) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(part, { store, visit() {}, ...props })));
const plain = (html: string) => html.replace(/<[^>]+>/g, " ");
const cards = (html: string) => html.match(/<section[^>]* data-request=/g)?.length ?? 0;
const box = (html: string) => /role="textbox"/.test(html);

test("one thing is open where it can be answered, and the rest still say who waits, for which task and why", async () => {
  const { store } = await open(), html = draw(store), text = plain(html);
  assert.equal(cards(html), 1, "a permission runs out, so it is the one that is open");
  for (const words of [spring, ui("door.run"), ui("ask.task", { task: "Soil log" }), "npm test", ui("once"), ui("refuse")]) assert.ok(text.includes(words), words);
  for (const words of [ui("attention.asks", { who: summer }), "Planting calendar", "Should the greenhouse be in it?", ui("views.now.changes", { who: spring }), "Open day notice"])
    assert.ok(text.includes(words), "a line of its own: " + words);
  assert.ok(!box(html), "nothing is written into a line that is not open");
  assert.equal(draw((await open([row("sessions", "list")], [])).store).includes(ui("needsYou")), false);
});

test("a refused start keeps its retry time on the open card and the line, even with a previous reading", async () => {
  const retry = { ...notice, retryAt: at, detail: { key: "views.now.cannotStart", args: { why: "No account" } } };
  for (const asks of [[], [card]]) {
    const { store } = await open([retry, runner, row("attention", "attention", { children: [retry.id] })], asks);
    assert.ok(draw(store).includes("Retry scheduled for"));
  }
});

test("what is being answered stays open when something else arrives, and the one after it comes up once it is settled", () => {
  assert.equal(nextRequest(["a", "b"], undefined, []), "a");
  assert.equal(nextRequest(["new", "a", "b"], "a", ["a", "b"]), "a");
  assert.equal(nextRequest(["new", "b", "c"], "a", ["a", "b", "c"]), "b");
  assert.equal(nextRequest(["a", "b"], "c", ["a", "b", "c"]), "b");
  assert.equal(nextRequest([], "a", ["a"]), undefined);
});

test("a task's page leaves out what its own box already asks, and keeps what its parts wait for", async () => {
  const inside = new Set(["task/a", asker.id, runner.id, notice.id]);
  const { store } = await open();
  assert.deepEqual(waiting(store.read(), inside, "task/a").waits.map(({ id }) => id), [notice.id]);
  assert.deepEqual(waiting(store.read()).waits.map(({ id }) => id), [asker.id, notice.id]);
  const html = draw(store, Attention, { within: inside, own: "task/a" });
  assert.ok(html.includes("Open day notice") && !html.includes(ui("once")) && !html.includes("greenhouse"));
});

test("an answered question is not asked again, and the next question of the same agent is", async () => {
  const sent: PressRequest[] = [];
  const { store } = await open(every, [], async request => { if (["send", "accept"].includes(request.verb)) sent.push(request); return { retryable: false, outcome: { key: "views.done.send" } }; });
  store.actions.edit(asker.id, { text: "Yes, but leave it out of March" });
  assert.ok(box(draw(store)));
  await store.actions.run(asker.id, asker.version, "send");
  assert.equal((sent[0]!.payload as { text: string }).text, "Yes, but leave it out of March");
  const html = draw(store);
  assert.ok(html.includes(ui("attention.arrived")) && !box(html), "the answer is with the agent, so nothing asks for it again");
  store.receive({ stream: 1, change: { seq: 2, remove: [], upsert: [{ ...asker, version: asker.version + 1, question: "Which bed comes first?" }] } });
  assert.ok(box(draw(store)) && draw(store).includes("Which bed comes first?"));
});

test("what an agent offers to pick from is one press where it waits, and its line says the question and not the last choice", async () => {
  const sent: PressRequest[] = [], choosing = { ...asker, question: "It fits twice.\nWhere does the **greenhouse** go?\n1. Its own page (recommended)\n2. In the calendar" };
  const rows = [choosing, ...every.filter(({ id }) => id !== choosing.id)], choices = (html: string) => html.match(/<button[^>]*data-choice=""[^>]*>/g) ?? [];
  const { store } = await open(rows, [], async request => { if (request.verb === "send") sent.push(request); return { retryable: true, refusal: { words: { key: "views.pressTimeout" } } }; });
  const html = draw(store);
  assert.equal(choices(html).length, 2);
  assert.ok(!choices(html).some(tag => tag.includes("aria-disabled")) && box(html), "words of one's own can still be written");
  assert.equal(plain(html).split("In the calendar").length, 2, "a choice is not said twice");
  await store.actions.run(choosing.id, choosing.version, "send", { text: "Its own page" });
  assert.ok(choices(draw(store)).every(tag => tag.includes("aria-disabled")), "one answer at a time, also while nobody knows whether it arrived");
  assert.match(plain(draw((await open(rows)).store)), /Where does the greenhouse go\?/, "a line that is not open says the question");
});

test("an answer that did not arrive keeps its words and offers the same one again", async () => {
  const { store } = await open(every, [], async () => ({ retryable: true, refusal: { words: { key: "views.pressTimeout" } } }));
  store.actions.edit(asker.id, { text: "Yes" });
  await store.actions.run(asker.id, asker.version, "send");
  const html = draw(store);
  assert.ok(html.includes(ui("views.pressTimeout")) && html.includes(ui("retry")) && box(html));
  assert.equal(store.actions.draft(asker.id).text, "Yes");
});

test("one answer to a permission is given at a time: an unconfirmed one can only be repeated, and a refused one leaves every choice", async () => {
  const locked = (html: string) => (html.match(/<button[^>]*data-choice=""[^>]*>/g) ?? []).filter(tag => tag.includes("aria-disabled")).length;
  let reply: PressReply = { retryable: true, refusal: { words: { key: "views.pressTimeout" } } };
  const { store } = await open(every, [card], async () => reply);
  assert.equal(locked(draw(store)), 0);
  await store.actions.run("ask/8", card.version, "answer", { answer: "once" });
  assert.equal(locked(draw(store)), 3);
  assert.ok(draw(store).includes(ui("retry")));
  reply = { retryable: false, refusal: { words: { key: "views.unavailable" } } };
  await store.actions.retry(store.actions.operation("ask/8", "answer")!.request.operationId);
  assert.equal(locked(draw(store)), 0);
  assert.ok(draw(store).includes(ui("views.unavailable")));
});

test("a decision shows what it rests on, and an act says what it does before it is confirmed for the task the person saw", async () => {
  const sent: PressRequest[] = [], rows = [...every.filter(({ id }) => id !== "attention"), row("attention", "attention", { children: [notice.id] })];
  const { store } = await open(rows, [], async request => { if (["send", "accept"].includes(request.verb)) sent.push(request); return { retryable: false }; });
  const html = draw(store);
  for (const words of [ui("views.now.changes", { who: spring }), "The rain date is missing", "Gates open at ten"]) assert.ok(plain(html).includes(words), words);
  assert.match(html, /data-command="accept".*data-command="claim"/s);
  assert.ok(box(html), "a word about what should change goes from here too");
  assert.ok(store.tasks.begin(notice, "accept"));
  assert.ok(plain(draw(store)).includes(ui("tasks.effect.accept")) && draw(store).includes(ui("tasks.confirm")));
  store.receive({ stream: 1, change: { seq: 2, remove: [], upsert: [{ ...notice, version: 2, task: { ...notice.task!, revision: 5 } }] } });
  assert.ok(draw(store).includes(ui("tasks.changed")) && !draw(store).includes(ui("tasks.confirm")), "another version is not accepted unseen");
  assert.equal(sent.length, 0);
});

test("the live cards alone stand over Settings, and signing in is one press from wherever nothing can run", async () => {
  const { store } = await open();
  const html = draw(store, Requests);
  assert.ok(html.includes(ui("once")) && !html.includes("greenhouse") && !html.includes(ui("attention.conversation")));
  assert.equal(draw(store, SignIn), "");
  const providers = ["Pond", "River", "Meadow", "Hill"].map(provider => ({
    provider, accounts: [], variables: [], byCode: false, ignoreCase: false, reported: [], sharedResets: [], sites: [],
  }));
  const empty = await open([row("notice/signIn", "notice"), row("accounts", "accounts", { providers })], []);
  const links = plain(draw(empty.store, SignIn));
  assert.ok(links.includes("Pond") && links.includes("Meadow") && !links.includes("Hill") && links.includes(ui("accounts.manage")));
  const signedOut = await open([row("notice/signIn", "notice", { words: { key: "views.signIn" } })], []);
  assert.match(plain(draw(signedOut.store, SignIn)), new RegExp(ui("views.signIn") + ".*" + ui("accounts.manage"), "s"));
});
