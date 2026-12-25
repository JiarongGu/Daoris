// Several companions in one chat with the person: whom the words are for, whose each line is, and how several are asked from the start.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement, createRef } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { activityOf, entriesOf } from "./src/assistant/entries.ts";
import { listOf } from "./src/assistant/list.ts";
import { audienceOf, pendingFor } from "./src/core/circle.ts";
import { carry, cite, citeOf, goTo, lookAt, lookedAt, noteOf } from "./src/core/context.ts";
import { everyone, gather, hand } from "./src/core/opening.ts";
import type { Draft } from "./src/core/press.ts";
import { talkOf } from "./src/core/pressing.ts";
import { Store } from "./src/core/store.ts";
import { setLanguage, ui } from "./src/core/translate.ts";
import { row } from "./src/gallery/row.ts";
import type { BoardLesson, ChatSeat, PressReply, Quote, Row, SettingsView } from "./src/gen/views.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const { Home } = await server.ssrLoadModule("/src/places/home.tsx");
const { Box } = await server.ssrLoadModule("/src/assistant/box.tsx");
const { Context } = await server.ssrLoadModule("/src/organisms/context.tsx");
const { LessonEntry } = await server.ssrLoadModule("/src/molecules/lesson.tsx");
const { Speaking } = await server.ssrLoadModule("/src/assistant/speaking.tsx");
const { layOut } = await server.ssrLoadModule("/@fs/" + import.meta.dirname.replaceAll("\\", "/") + "/../Daoris.UI/src/conversation/core/story.ts") as typeof import("../Daoris.UI/src/conversation/core/story");
const spoken = await server.ssrLoadModule("/src/core/translate.ts");

const companions = [["wren", "Wren"], ["rook", "Rook"], ["finch", "Finch"]].map(([id, name]) => ({ id: id!, name: name!, instructions: "Listens first." }));
const settings = { companions, casts: ["writer", "scout"].map(role => ({ role, cast: { provider: "Orchard", model: "Summer" }, next: [] })), settings: [], scopes: [], general: {} } as unknown as SettingsView;
const minute = (n: number) => `2026-05-01T09:${String(n).padStart(2, "0")}:00Z`;
const chat = "session/1", rooks = "session/2";
const seat = (id: string, companion: string, named: string, role: string, more: Partial<ChatSeat> = {}): ChatSeat =>
  ({ row: id, companion, named, role, who: "Orchard · Summer", section: "earlier", signal: "ok", at: minute(9), acts: ["send"], ...more });
const request = (session: string, companion?: string) => ({ seq: 1, request: { session, role: "writer", companion, place: { names: [] } } }) as unknown as Row["evidence"];
const agentLine = (id: string, from: string, replies: string, text: string, at: number) => row(id, "entry", { voice: "agent", who: "Orchard · Summer", seat: from, replies, text, since: minute(at),
  evidence: { seq: at, entry: { n: at, kind: "text", text } } as never });
const personLine = (id: string, to: string[], text: string, at: number, more: Partial<Row> = {}) => row(id, "entry", { voice: "person", words: { key: "views.entry.message" }, to, text, since: minute(at),
  evidence: { seq: at, entry: { n: at, kind: "message", text } } as never, ...more });

// Both are asked where to plant. Wren answers and is asked on, and only then comes Rook's answer to the first question.
const both = "session/1/entry/1", more = "session/1/entry/4";
const lines = [personLine(both, [chat, rooks], "Where do the tulips go?", 1), agentLine("session/1/entry/2", chat, both, "By the north wall.", 2), personLine(more, [chat], "Why there?", 3),
  agentLine("session/2/entry/2", rooks, both, "Under the pear tree.", 4), agentLine("session/1/entry/5", chat, more, "It stays cool.", 5)];
function table(seats = [seat(chat, "wren", "Wren", "writer"), seat(rooks, "rook", "Rook", "scout")], said = lines, root: Partial<Row> = {}): Row[] {
  return [row("place/" + chat, "page", { children: said.map(({ id }) => id) }), row("sessions", "sessions", { children: [chat] }), ...said,
    row(chat, "session", { version: 7, text: "Tulips", who: "Orchard · Summer", named: "Wren", section: "earlier", signal: "ok", since: minute(0), groups: { role: "writer" }, acts: ["send"], seats, sessions: [rooks], evidence: request("1", "wren"), ...root }),
    row(rooks, "session", { version: 3, who: "Orchard · Summer", named: "Rook", circle: chat, section: "earlier", signal: "ok", since: minute(0), groups: { role: "scout" }, acts: ["send"], evidence: request("2", "rook") })];
}
async function open(rows: Row[], place = chat, answer: () => PressReply | Promise<PressReply> = () => ({ retryable: false })) {
  setLanguage("en");
  spoken.setLanguage("en");
  const sent: { row: string; verb: string; payload: Partial<Draft> & { bring?: unknown } }[] = [], keys: string[] = [];
  const store = new Store(async ({ place }) => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: 1, rows } }) as never, paint => paint(),
    async () => { throw Error("unused"); }, async ({ row, verb, payload, operationId }) => { if (verb === "read") return { retryable: false, settings }; sent.push({ row, verb, payload: payload as Partial<Draft> }); keys.push(operationId); return verb === "send" ? answer() : { retryable: false }; });
  await store.open({ place });
  await store.roles.ask({});
  Object.assign(store.read(), { settings });
  sent.length = keys.length = 0;
  return { store, sent, keys, root: () => store.read().rows.get(chat)!, say: async (draft: Partial<Draft>) => { store.actions.edit(chat, draft); talkOf(store, store.read().rows.get(chat)!)?.send(); await new Promise(setImmediate); } };
}
const drawn = (store: Store, what: unknown, props: object) => (renderToStaticMarkup(createElement(Speaking, { store }, createElement(what as never, { store, visit() {}, ...props }))) as string);

test("the words go to whoever was spoken to last until the person names others, and someone new joins with them", async () => {
  const { store, sent, root, say } = await open(table());
  assert.deepEqual(audienceOf(store.read(), root()).chosen, [chat], "Wren was asked last");
  await say({ text: "And the roses?" });
  await say({ text: "All of you: when?", to: [] });
  await say({ text: "Finch, you know roses", to: ["companion/finch"] });
  assert.deepEqual(sent.map(({ row, verb, payload: { text, to, bring } }) => [row, verb, text, to, bring]), [
    [chat, "send", "And the roses?", [chat], []], [chat, "send", "All of you: when?", [chat, rooks], []],
    [chat, "send", "Finch, you know roses", [], [{ companion: "finch", role: "writer" }]]]);
  assert.equal(store.actions.draft(chat).text, "", "what was sent leaves the box");
  assert.deepEqual(store.actions.draft(chat).to, ["companion/finch"], "and whom the person talks to stays");
});

test("words for someone who cannot hear them wait in the box and go to nobody else", async () => {
  const gone = await open(table());
  await gone.say({ text: "Only for Robin", to: ["companion/robin"] });
  const asking = await open(table([seat(chat, "wren", "Wren", "writer"), seat(rooks, "rook", "Rook", "scout", { section: "needsYou", signal: "you", acts: [], detail: { key: "views.state.Working" } })]));
  await asking.say({ text: "Rook?", to: [rooks] });
  assert.deepEqual([gone.sent, asking.sent], [[], []]);
  assert.match(talkOf(asking.store, asking.root())!.blocked!, /^Rook/);
  assert.equal(asking.store.actions.draft(chat).text, "Rook?");
  // One whose session is over is asked in again, by the same name.
  const left = await open(table([seat(chat, "wren", "Wren", "writer"), seat(rooks, "rook", "Rook", "scout", { acts: [] })]));
  await left.say({ text: "Rook, once more", to: [rooks] });
  assert.deepEqual(left.sent[0]!.payload.bring, [{ companion: "rook", role: "scout" }]);
});

test("words to several wait for every answer, and what some did not get goes again to them alone", async () => {
  const answers: ((reply: PressReply) => void)[] = [];
  const { store, sent, keys, root, say } = await open(table(), chat, () => new Promise(resolve => answers.push(resolve)));
  const { actions } = store, draft = () => { const { text, to } = actions.draft(chat); return [text, to]; };
  const partly = (...missed: string[]): PressReply => ({ retryable: false, missed, refusal: { words: { key: "views.partlySent" }, text: "Rook: it is stopped" } });
  const settle = () => new Promise(setImmediate);
  await say({ text: "All of you: when?", to: [chat, rooks, "companion/finch"] });
  // Wren has the words on record before the others have answered.
  const shown = personLine("session/1/entry/6", [chat], "All of you: when?", 6);
  actions.reconcile(new Map([[shown.id, { ...shown, evidence: { ...shown.evidence, entry: { ...shown.evidence.entry!, operationId: keys[0], round: 30 } } }], [chat, root()]]));
  assert.deepEqual(draft(), ["All of you: when?", [chat, rooks, "companion/finch"]]);
  answers[0]!(partly(rooks, "companion/finch"));
  await settle();
  assert.deepEqual(draft(), ["All of you: when?", [rooks, "companion/finch"]]);
  const box = drawn(store, Box, { place: chat, editor: createRef(), go() {} });
  for (const words of [ui("views.partlySent"), "Rook: it is stopped", "Finch"]) assert.ok(box.includes(words), words);
  talkOf(store, root())!.send();
  await settle();
  assert.deepEqual([sent[1]!.payload.text, sent[1]!.payload.to, sent[1]!.payload.bring], ["All of you: when?", [rooks], [{ companion: "finch", role: "writer" }]]);
  assert.notEqual(keys[1], keys[0], "it is a message of its own");

  // The person has begun something else for Wren by the time the answer comes. Taking the words back brings whom they are still for.
  actions.edit(chat, { text: "Thank you, Wren", to: [chat] });
  answers[1]!(partly(rooks));
  await settle();
  assert.deepEqual(draft(), ["Thank you, Wren", [chat]]);
  actions.edit(chat, { text: "" });
  actions.takeBack(actions.returned(chat)[0]!.request.operationId);
  assert.deepEqual(draft(), ["All of you: when?", [rooks]]);

  // Appending a new message while both receipts are outstanding must not silently narrow its audience.
  await say({ text: "First.", to: [chat, rooks] });
  actions.edit(chat, { text: "First. Next question." });
  answers[2]!(partly(rooks));
  await settle();
  assert.deepEqual(draft(), ["Next question.", [chat, rooks]]);
  assert.equal(actions.returned(chat)[0]!.draft.text, "First.");
});

test("a conversation nobody was asked into sends as it always has, and a stop reaches everyone at work", async () => {
  const alone = await open(table().map(one => one.id === chat ? { ...one, seats: undefined, sessions: undefined } : one));
  await alone.say({ text: "And the roses?" });
  assert.deepEqual([alone.sent[0]!.payload.text, "to" in alone.sent[0]!.payload, "bring" in alone.sent[0]!.payload], ["And the roses?", false, false]);
  const busy = { section: "active", signal: "live", acts: ["send", "interrupt"] } as const;
  const two = await open(table([seat(chat, "wren", "Wren", "writer", busy), seat(rooks, "rook", "Rook", "scout", busy)], lines, busy as never));
  talkOf(two.store, two.root())!.stop!();
  assert.deepEqual(two.sent.map(({ row, verb }) => [row, verb]), [[chat, "interrupt"], [rooks, "interrupt"]]);
});

test("every line is by the one who said it, words for one say so, and a late answer shows the question it is to", async () => {
  const { store, root } = await open(table()), book = entriesOf(root(), { rows: store.read().rows, settings });
  const said = book.entries.flatMap(entry => entry.kind === "message" ? [entry.message] : []);
  assert.deepEqual(said.map(({ from, to }) => [from.kind === "person" ? "I" : from.name, to?.name]), [["I", undefined], ["Wren", undefined], ["I", "Wren"], ["Rook", undefined], ["Wren", undefined]]);
  assert.notEqual(said[1]!.from.id, said[3]!.from.id, "two on one model are still two");
  assert.deepEqual(said.map(({ quote }) => quote && [quote].flat()[0]!.message), [undefined, undefined, undefined, both, undefined]);
  assert.deepEqual(layOut(book.entries, undefined, book.entries, true).map(({ head }) => head?.name), [undefined, "Wren", undefined, "Rook", "Wren"], "a name stands over each of them");
  const again = book.entries.slice(0, 3).concat(book.entries.slice(4));
  assert.equal(layOut(again, undefined, again, true)[3]!.head?.name, "Wren", "also where the same one answers again");
  assert.deepEqual(listOf(store).items.map(({ id, participants }) => [id, participants?.map(({ name }) => name)]), [[chat, ["Wren", "Rook"]]], "one entry for all of them");
});

test("while some are still answering the chat says who, and words one of them has yet to take up stand in their place", async () => {
  const waiting = personLine("session/2/entry/6", [rooks], "And yours, Rook?", 6, { state: { key: "status.queued" } });
  const { store, root } = await open(table([seat(chat, "wren", "Wren", "writer"), seat(rooks, "rook", "Rook", "scout", { section: "active", signal: "live", acts: ["send", "interrupt"] })], [...lines, waiting], { section: "active", signal: "live" }));
  const activity = activityOf(root(), store.read().rows, settings)!;
  assert.deepEqual([activity.who?.name, activity.steps?.map(({ title, state }) => [title, state])], ["Rook", [["Wren", "done"], ["Rook", "running"]]]);
  const last = entriesOf(root(), { rows: store.read().rows, settings }).entries.at(-1)!;
  assert.ok(last.kind === "message" && last.message.state === "queued" && last.message.to?.name === "Rook");
  const pending = (number: number, round?: number) => ({ number, round, text: waiting.text!, state: waiting.state!, author: waiting.words, acts: ["unsay"] });
  const same = row(rooks, "session", { queue: [pending(4, 12), pending(6), pending(8, 19)] });
  assert.equal(pendingFor(same, waiting)?.number, 6);
  const shared = { ...waiting, evidence: { ...waiting.evidence, entry: { ...waiting.evidence.entry!, n: 5, round: 19 } } };
  assert.equal(pendingFor(same, shared)?.number, 8);
});

test("the box names whom the words are for, and offers to ask someone in where one is alone", async () => {
  const { store } = await open(table()), props = { place: chat, editor: createRef(), go() {} }, box = drawn(store, Box, props);
  assert.match(box, /du-prompt-person[^>]*>.*?Wren/);
  store.actions.edit(chat, { to: [] });
  assert.ok(drawn(store, Box, props).includes(ui("chat.everyone")));
  const alone = await open(table().map(one => one.id === chat ? { ...one, seats: undefined, sessions: undefined } : one));
  assert.ok(!drawn(alone.store, Box, props).includes("du-prompt-to"), "nothing more stands over the words of a conversation with one");
});

test("several are asked from the start, each as what they last worked in, and it is no task", async () => {
  const { store, sent } = await open([row("place/home", "page", { version: 3 }), row("settings", "settings"), ...table()], "home");
  store.actions.edit("home", { text: "Where do the tulips go?", companion: "wren" });
  gather(store, ["wren", "rook", "finch"]);
  const page = drawn(store, Home, {});
  for (const { name } of companions) assert.ok(page.includes(name), name);
  await hand(store, 3, !!store.actions.draft("home").direct);
  const { verb, payload } = sent.find(({ verb }) => verb !== "select")!;
  assert.deepEqual([verb, payload.companion, payload.role, payload.others], ["start", "wren", "writer", [{ companion: "rook", role: "scout" }, { companion: "finch", role: "writer" }]]);
  gather(store, ["rook"]);
  assert.deepEqual([store.actions.draft("home").companion, store.actions.draft("home").role, store.actions.draft("home").others], ["rook", "scout", undefined], "one alone keeps their role");
  gather(store, ["rook", "wren"]);
  everyone(store);
  assert.equal(store.actions.draft("home").others, undefined, "the team is not a chat");
});

test("what came of somebody's words is kept for the one it changed, with the lines it came from and whose they are", async () => {
  const answered = personLine("session/1/entry/7", [chat], "> Under the pear tree.\n\nSo which is it?", 6);
  const { store, sent, root } = await open(table(undefined, [...lines, answered])), { rows } = store.read();
  const line = (id: string) => citeOf(rows.get(id), root(), settings)!;
  assert.deepEqual(["session/2/entry/2", "session/1/entry/7"].map(id => [line(id).who, line(id).text]),
    [[{ key: "views.who", args: { name: "Rook" } }, "Under the pear tree."], [{ key: "views.entry.message" }, "So which is it?"]], "the passage above the person's words is not theirs");
  assert.equal(citeOf(row("session/1/entry/9", "entry", { voice: "agent", text: "looks", evidence: { seq: 9, entry: { n: 9, kind: "thought", text: "looks" } } as never }), root(), settings), undefined, "only what was said");

  // Two lines are chosen, one is let go of again, and one is shortened to the words that mattered.
  for (const id of ["session/2/entry/2", both, "session/1/entry/2", "session/1/entry/2"]) cite(store, root(), line(id));
  const key = noteOf(root()), note = store.actions.draft(key);
  assert.deepEqual([note.kind, note.cites?.map(({ line }) => line)], ["companion", ["session/2/entry/2", both]]);
  store.actions.edit(key, { text: "Look for shade that is already there.", why: "I had only thought of walls.", cites: note.cites!.map((one, i) => i ? one : { ...one, text: "the pear tree" }) });
  const form = drawn(store, Context, { session: root(), open() {} });
  for (const words of [ui("lesson.cites"), "the pear tree", "Where do the tulips go?", ui("context.reach.companion.help", { companion: "Wren" })]) assert.ok(form.includes(words), words);
  assert.ok(!form.includes(ui("context.reach.now")), "words for the agent alone say nothing of where they came from");

  // It turns out to be the other's lesson, and goes to them with all that was chosen.
  lookAt(store, root(), rooks);
  assert.equal(lookedAt(store, root()).id, rooks);
  assert.ok(drawn(store, Context, { session: root(), open() {} }).includes(ui("context.reach.companion.help", { companion: "Rook" })));
  await carry(store, lookedAt(store, root()), undefined, "companion");
  assert.deepEqual(JSON.parse(JSON.stringify(sent)), [{ row: rooks, verb: "learn", payload: { audience: "companion", text: "Look for shade that is already there.", why: "I had only thought of walls.",
    quotes: [{ line: "session/2/entry/2", text: "the pear tree" }, { line: both }] } }]);
  assert.equal(store.actions.draft(key).cites, undefined, "what was sent leaves the form");
});

test("a lesson says whose words moved its owner, leads back to the line and is put right where it is read", async () => {
  const { store, root } = await open(table()), { rows } = store.read();
  const quotes: Quote[] = [{ session: "2", entry: 2, seq: 4, at: minute(4), author: "session:2", companion: "rook", named: "Rook then", text: "Under the pear tree." },
    { session: "2", entry: 1, seq: 1, at: minute(1), author: "person", text: "tulips", round: 19 }, { session: "1", entry: 2, seq: 2, at: minute(2), author: "session:1", companion: "wren", named: "Wren", text: "By the north wall." }];
  const lesson = { id: "31", companion: "wren", text: "Look for shade.", why: "I had only thought of walls.", quotes, at: minute(8), source: rooks, sessions: [], state: { key: "views.lesson.inForce" },
    audience: { key: "views.lesson.companion" }, author: { key: "views.entry.session", args: { name: "1" } } } as BoardLesson;
  const page = drawn(store, LessonEntry, { lesson, row: root(), link() {} });
  assert.ok(page.includes(ui("lesson.after", { who: "Rook then and " + ui("views.entry.message") })), "her own words changed nothing");
  for (const { text } of quotes) assert.ok(page.includes(text), text);
  assert.ok(page.includes(ui("tasks.lesson.replace")) && page.includes(ui("tasks.lesson.withdraw")));
  const visits: unknown[] = [];
  for (const quote of quotes.slice(0, 2)) goTo(rows, quote, (...to) => visits.push(to));
  assert.deepEqual(visits, [[chat, undefined, { row: "session/2/entry/2", round: undefined }], [chat, undefined, { row: "session/2/entry/1", round: 19 }]]);
  store.actions.edit("act/" + chat, { kind: "learn", replaces: "31", text: lesson.text, why: "Said better." });
  assert.ok(drawn(store, LessonEntry, { lesson, row: root(), link() {} }).includes(ui("tasks.confirm")));
  // Letting it go asks for no reason either, and says from when this conversation goes without it.
  store.actions.edit("act/" + chat, { text: "", why: undefined, withdraw: true });
  const letGo = drawn(store, LessonEntry, { lesson, row: root(), link() {} });
  for (const words of [ui("tasks.effect.forget"), ui("context.from.change")]) assert.ok(letGo.includes(words), words);
  assert.match(letGo, new RegExp(`<button(?![^>]*disabled)[^>]*>(?:<[^>]*>)*${ui("tasks.confirm")}`));
});
