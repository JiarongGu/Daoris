// Going on with somebody out of the conversation they were met in (note 167): alone and in no project, with the way back kept, and an agent that was only a role
// kept as a companion first. Over the Store, the draft keeper and the presses the window uses.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import * as along from "./src/core/along.ts";
import { draftKeeper } from "./src/core/drafts.ts";
import * as opening from "./src/core/opening.ts";
import { Store } from "./src/core/store.ts";
import { row } from "./src/gallery/row.ts";
import { providers, settings } from "./src/gallery/settings.ts";
import type { BoardLesson, PressReply, PressRequest, Row } from "./src/gen/views.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const [{ Home }, { Speaking }, { setLanguage, ui }, { alongEntries, KeepForm }] = await Promise.all(["/src/places/home.tsx", "/src/assistant/speaking.tsx", "/src/core/translate.ts", "/src/organisms/along.tsx"]
  .map(path => server.ssrLoadModule(path)));
setLanguage("en");

function memory() {
  const kept = new Map<string, string>();
  return { get length() { return kept.size; }, key: (i: number) => [...kept.keys()][i] ?? null, getItem: (key: string) => kept.get(key) ?? null,
    setItem: (key: string, value: string) => { kept.set(key, value); }, removeItem: (key: string) => { kept.delete(key); } };
}
const garden = { name: "garden", folder: "/work/garden", line: "main", workspace: "garden" };
const talk = (id: string, title: string, role: string, companion?: string, fields: Partial<Row> = {}) => row(id, "session", { version: 2, text: title, section: "earlier", signal: "ok", groups: { role, repository: "garden", workspace: "garden" },
  acts: ["send"], navigation: { position: 1, seen: 1, unread: false, pinned: false, archived: false, muted: false } as never,
  evidence: { seq: 1, request: { session: id.slice(8), role, companion, folder: "/work/garden", brief: "", place: { repository: "garden", workspace: "garden", names: [] }, lessons: [] } } as unknown as Row["evidence"], ...fields });
const said = (place: string, n: number, voice: "person" | "agent", text: string, fields: Partial<Row> = {}) => row(`${place}/entry/${n}`, "entry", { voice, text,
  evidence: { seq: n, entry: { n, kind: voice === "person" ? "message" : "text", text } } as unknown as Row["evidence"], ...fields });
const named = talk("session/70", "The sign", "writer", "wren"), nobody = talk("session/80", "The calendar", "builder");
const lines = [said("session/80", 1, "person", "Put the date first."), said("session/80", 2, "agent", "Done, the date is first."), row("session/80/entry/3", "entry", { voice: "agent", text: "Ran a check.",
  evidence: { seq: 3, entry: { n: 3, kind: "intent", text: "" } } as unknown as Row["evidence"] })];

/// The window on a host with real settings files behind it.
async function desktop({ storage = memory(), rows = [named, nobody], over = {} as Record<string, (press: PressRequest) => PressReply | undefined>, place = "home" } = {}) {
  const home = settings("settings"), presses: PressRequest[] = [], visits: unknown[][] = [];
  let all = [row("place/home", "page", { version: 3 }), row("settings", "settings", { acts: ["read", "write", "start"] }), row("accounts", "accounts", { providers: providers("settings") }),
    row("map/garden", "repository", { repository: garden as never }), ...rows, ...lines, row("place/session/80", "page", { children: lines.map(({ id }) => id) })];
  const store = new Store(async request => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: request.place, seq: 1, rows: all } }), paint => paint(),
    async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0, learned: [] }), async press => {
      if (press.verb !== "read") presses.push(press);
      const reply = over[press.verb]?.(press);
      if (reply) return reply;
      if (press.verb === "read") return { retryable: false, settings: home.read(press.payload as object) };
      if (press.verb === "write") return home.write(press.payload as object);
      return { retryable: false, ...press.verb === "start" && { session: "90" } };
    }, undefined, draftKeeper(storage));
  await store.open({ place });
  await store.editor.inspect("machine");
  const visit = (...at: unknown[]) => { visits.push(at); };
  return { store, home, storage, visits, visit, draft: () => store.actions.draft("home"), sent: (verb: string) => presses.filter(press => press.verb === verb).map(({ row, payload }) => ({ row, payload: payload as Record<string, unknown> })),
    met: (id = "session/70") => along.metIn(store, store.read().rows.get(id)!),
    async shows(...next: Row[]) { all = [...all.filter(({ id }) => !next.some(each => each.id === id)), ...next]; await store.open({ place }); } };
}
const drawn = (store: Store, what: unknown, props: object = {}): string => renderToStaticMarkup(createElement(Speaking, { store }, createElement(what as never, { store, visit() {}, ...props })));

test("a companion goes from a project's conversation into one of their own, with the way back and nothing of the project", async () => {
  const window = await desktop(), { store, visit, draft } = window;
  store.actions.edit("home", { text: "About something else", repository: "garden", folder: "/work/garden", workspace: "garden", companion: "moss", role: "reviewer", others: [{ companion: "wren", role: "writer" }] });
  store.actions.edit("session/70", { text: "still writing here" });
  const [entry, ...more] = alongEntries(store, visit, window.met(), () => assert.fail("nobody is kept twice"));
  assert.deepEqual([entry.label, more.length], [ui("along.chat", { who: "Wren" }), 0]);
  entry.onSelect();
  assert.deepEqual(window.visits, [["home", "compose"]]);
  const { text, direct, companion, role, others, repository, workspace, folder, met } = draft();
  assert.deepEqual({ text, direct, companion, role, others, repository, workspace, folder, met },
    { text: "About something else", direct: true, companion: "wren", role: "writer", others: undefined, repository: undefined, workspace: undefined, folder: "", met: "session/70" });
  assert.match(drawn(store, Home), /data-command="origin".*?From “The sign”/s);

  await opening.hand(store, 3, true);
  const [{ payload }] = window.sent("start") as [{ payload: Record<string, unknown> }];
  assert.deepEqual([payload.companion, payload.met, payload.repository, payload.workspace, payload.folder], ["wren", "session/70", undefined, undefined, ""]);
  assert.deepEqual([draft().met, draft().companion, draft().text], [undefined, "wren", ""], "the next opening leads back to nowhere");
  assert.equal(store.actions.draft("session/70").text, "still writing here");
});

test("the way back stays through a closed window and while others join, and goes with whoever it was about", async () => {
  const window = await desktop();
  along.goAlong(window.store, window.visit, window.met()[0]!);
  const { store, draft } = await desktop({ storage: window.storage });
  assert.deepEqual([draft().companion, draft().met, draft().folder], ["wren", "session/70", ""]);
  opening.gather(store, ["wren", "moss"]);
  assert.equal(draft().met, "session/70");
  opening.gather(store, ["moss"]);
  assert.equal(draft().met, undefined);
  for (const other of [() => opening.address(store, "writer"), () => opening.everyone(store)]) {
    opening.meet(store, "wren", "writer", "session/70");
    other();
    assert.equal(draft().met, undefined);
  }
  // Made a task to be checked instead, it has gone out all the same.
  opening.meet(store, "wren", "writer", "session/70");
  opening.check(store, true);
  store.actions.edit("home", { text: "Letter the sign" });
  await opening.hand(store, 3, false);
  assert.deepEqual([draft().text, draft().met], ["", undefined]);
});

test("an agent that was only a role is kept by one entry of the person's own, wherever Settings stands, and is then the one to go on with", async t => {
  let lost = true;
  const window = await desktop({ over: { write: press => { if (!lost) return; lost = false; window.home.write(press.payload as object); throw Error("the window lost its host"); } } }), { store } = window;
  await store.editor.inspect("workspaces/garden");
  const [one] = window.met("session/80");
  assert.deepEqual([one!.companion, one!.role], [undefined, "builder"]);
  let kept: string | undefined;
  alongEntries(store, window.visit, [one!], (session: string) => { kept = session; })[0].onSelect();
  assert.equal(kept, "session/80");
  store.actions.edit(along.formOf(one!), { title: " Fern ", text: "Puts the date first." });
  // The answer to the first save is lost. It was saved, and nobody is made a second time.
  // A numeric prefix must not give the new companion an array index and move them ahead of everyone already there.
  t.mock.method(crypto, "randomUUID", () => "12345678-9abc-4def-8123-123456789abc", { times: 1 });
  const { companion, refusal } = await along.keep(store, one!);
  assert.equal(refusal, undefined);
  const [write, ...again] = window.sent("write");
  assert.deepEqual([write!.payload.scope, write!.payload.path, JSON.parse(write!.payload.text as string), again.length],
    ["machine", ["companions", companion], { name: "Fern", instructions: "Puts the date first.", met: "session/80" }, 0]);
  const { settings: view } = store.read();
  assert.equal(view!.selected.id, "workspaces/garden", "Settings stays where it was");
  assert.deepEqual(view!.companions.map(({ name }) => name), ["Wren", "Moss", "Fern"]);
  assert.deepEqual([window.met("session/80")[0]!.companion, window.met("session/80")[0]!.name, store.actions.draft(along.formOf(one!)).text], [companion, "Fern", ""]);
  along.goAlong(store, window.visit, window.met("session/80")[0]!);
  assert.deepEqual([window.draft().companion, window.draft().role, window.draft().met], [companion, "builder", "session/80"]);
});

test("a save that is refused says why, and what was written stays under the same id", async () => {
  const window = await desktop({ over: { write: () => ({ retryable: false, refusal: { words: { key: "views.denied" }, text: "not this time" } }) } }), { store } = window, [one] = window.met("session/80");
  store.actions.edit(along.formOf(one!), { title: "Fern", text: "Slowly." });
  const first = await along.keep(store, one!), second = await along.keep(store, one!);
  assert.match(first.refusal!, /not this time/);
  assert.equal(first.companion, second.companion);
  assert.deepEqual([store.actions.draft(along.formOf(one!)).title, window.met("session/80")[0]!.companion], ["Fern", undefined]);
});

test("a draft of the habits reads what the two said and nothing else, and never writes over the person's own words", async () => {
  const window = await desktop(), { store } = window, [one] = window.met("session/80"), form = () => store.actions.draft(along.formOf(one!));
  const answered = (latest: string) => window.shows(talk("session/90", "Draft", "builder", undefined,
    { version: 3, section: "earlier", detail: { key: "views.state.Replied" }, latest, acts: ["send"] }));
  await along.ask(store, one!);
  const [{ row: from, payload }] = window.sent("start") as [{ row: string; payload: Record<string, unknown> }];
  assert.deepEqual([from, Object.keys(payload).sort()], ["settings", ["role", "text"]], "no folder, project or companion goes along");
  assert.match(payload.text as string, /Me: Put the date first\..*Companion: Done, the date is first\./s);
  assert.ok(!/Ran a check|\/work\/garden/.test(payload.text as string));
  assert.equal(along.draftOf(store, one!).stage, "drafting");
  const written = JSON.stringify({ name: "Reed", instructions: "Puts the date first." });
  await answered(written);
  assert.equal(along.draftOf(store, one!).stage, "draft");
  store.actions.edit(along.formOf(one!), { title: "Fern", text: "My own words." });
  assert.ok(drawn(store, KeepForm, { one }).includes(ui("along.drafted")), "it is offered beside what the person wrote");
  assert.equal(form().text, "My own words.");
  along.take(store, one!);
  assert.deepEqual([form().title, form().text, along.draftOf(store, one!).stage], ["Fern", "Puts the date first.", "wish"]);
  assert.equal(window.sent("archive")[0]?.row, "session/90");
});

test("only what the role learned in this very conversation is offered, never a rule of the project", async () => {
  const lesson = (id: string, more: Partial<BoardLesson>): BoardLesson => ({ id, text: id, why: "", source: "session/80", role: "builder", sessions: [], at: "", author: { key: "" }, audience: { key: "" }, state: { key: "views.lesson.inForce" }, ...more });
  const window = await desktop(), { store } = window, [one] = window.met("session/80");
  const offered = along.practicesOf(store.read().rows, one!, [lesson("own", {}), lesson("rule", { role: undefined }), lesson("elsewhere", { source: "session/12" }), lesson("ended", { state: { key: "views.lesson.withdrawn" } }), lesson("hers", { companion: "wren" })]);
  assert.deepEqual(offered.map(({ id }) => id), ["own"]);
  along.add(store, one!, "own");
  along.add(store, one!, "own");
  assert.equal(store.actions.draft(along.formOf(one!)).text, "own");
});

test("in a chat of several each is offered by name, and one the person is alone with in no project already is not", async () => {
  const seat = (row: string, companion?: string, role = "writer") => ({ row, role, companion, section: "earlier", signal: "ok", at: "", acts: ["send"] }) as never;
  const chat = talk("session/60", "The evening", "writer", "wren", { seats: [seat("session/60", "wren"), seat("session/61", "moss", "reviewer")] }), alone = talk("session/50", "Tea", "writer", "wren", { groups: { role: "writer" } });
  const window = await desktop({ rows: [named, nobody, chat, alone] });
  assert.deepEqual(window.met("session/60").map(({ name, role, from }) => [name, role, from]), [["Wren", "writer", "session/60"], ["Moss", "reviewer", "session/60"]]);
  assert.deepEqual(window.met("session/50"), []);
});
