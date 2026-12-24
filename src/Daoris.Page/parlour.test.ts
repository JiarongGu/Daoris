// Who a new conversation is with (note 159): one companion or several, each with a face, what they do and the role they come in, chosen in one place and shown
// again wherever that conversation is.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement, createRef } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { activityOf, entriesOf } from "./src/assistant/entries.ts";
import { listOf } from "./src/assistant/list.ts";
import * as opening from "./src/core/opening.ts";
import type { Draft } from "./src/core/press.ts";
import { permissionOf } from "./src/molecules/card.ts";
import { Store } from "./src/core/store.ts";
import { row } from "./src/gallery/row.ts";
import type { Row, SettingsView } from "./src/gen/views.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const [{ Directory }, { Home }, { Box }, { Speaking }, { setLanguage, ui }] = await Promise.all(["/src/organisms/directory.tsx", "/src/places/home.tsx", "/src/assistant/box.tsx", "/src/assistant/speaking.tsx", "/src/core/translate.ts"].map(path => server.ssrLoadModule(path)));
setLanguage("en");

const picture = "data:image/svg+xml,%3Csvg/%3E";
const companions = [{ id: "wren", name: "Wren", instructions: "Listens first.\nThen asks." }, { id: "rook", name: "Rook", instructions: "" }, { id: "finch", name: "Finch", instructions: "Counts twice.", avatar: picture }];
const described = (role: string, value: string) => ({ key: `roles.${role}.description`, path: ["roles", role, "description"], effective: { path: `roles.${role}.description`, value }, declarations: [] });
const settings = { companions, regulars: [{ workspace: "club", people: [{ companion: "finch", role: "scout", for: "Checks the figures" }] }],
  casts: [["writer", "Orchard", "Summer"], ["scout", "Meadow", "Spring"]].map(([role, provider, model]) => ({ role, cast: { provider, model }, next: [] })),
  settings: [described("writer", "Puts words together."), described("scout", "Looks things up.")], scopes: [], general: {} } as unknown as SettingsView;
const accounts = row("accounts", "accounts", { providers: [["Orchard", true], ["Meadow", false]].map(([provider, ready]) => ({ provider, accounts: [{ enabled: true, ready }] })) as never });
const talk = (id: string, companion: string, named: string, fields: Partial<Row> = {}) => row(id, "session", { version: 2, text: "Open day", who: "Orchard · Summer", named, section: "earlier", signal: "ok", groups: { role: "writer" }, acts: ["send"],
  evidence: { seq: 1, request: { session: id.slice(8), role: "writer", companion, place: { names: [] }, folder: "", brief: "", lessons: [] } } as unknown as Row["evidence"], ...fields });

async function open(rows: Row[] = [], place = "home", view: SettingsView = settings) {
  const sent: { verb: string; payload: Partial<Draft> }[] = [];
  const all = [row("place/home", "page", { version: 3 }), row("settings", "settings"), row("sessions", "sessions", { children: rows.filter(({ kind }) => kind === "session").map(({ id }) => id) }), accounts, ...rows];
  const store = new Store(async ({ place }) => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: 1, rows: all } }) as never, paint => paint(),
    async () => { throw Error("unused"); }, async ({ verb, payload }) => { sent.push({ verb, payload: payload as Partial<Draft> }); return { retryable: false, settings: verb === "read" ? view : undefined }; });
  await store.open({ place });
  await store.roles.ask({});
  Object.assign(store.read(), { settings: view });
  return { store, sent, draft: () => store.actions.draft("home") };
}
const drawn = (store: Store, what: unknown = Home, props: object = {}): string => renderToStaticMarkup(createElement(Speaking, { store }, createElement(what as never, { store, visit() {}, ...props })));
const plain = (html: string) => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ").replaceAll("&#x27;", "'");
const chip = (html: string) => html.match(/<button[^>]*du-prompt-to-one[^>]*>.*?<\/button>/s)?.[0] ?? "";

test("naming one companion begins a talk with them, in the role they have there, and the start says who it is with", async () => {
  const { store, draft } = await open();
  store.actions.edit("home", { workspace: "club", text: "How many chairs?" });
  opening.gather(store, ["finch"]);
  assert.deepEqual([draft().direct, draft().companion, draft().role, draft().others], [true, "finch", "scout", undefined], "no task is made of a word with somebody");
  const page = drawn(store);
  assert.match(plain(page.match(/<h1.*?<\/h1>/s)![0]), /Finch/);
  assert.ok(chip(page).includes("Finch") && chip(page).includes(picture), "their own picture stands beside Send");
});

test("a conversation with one companion is theirs in every line, in what it is at and in the list, whatever model it runs on", async () => {
  const lines = [row("session/1/entry/1", "entry", { voice: "person", words: { key: "views.entry.message" }, text: "How many chairs?", evidence: { seq: 1, entry: { n: 1, kind: "message", text: "" } } as never }),
    row("session/1/entry/2", "entry", { voice: "agent", who: "Orchard · Summer", text: "Forty.", evidence: { seq: 2, entry: { n: 2, kind: "text", text: "" } } as never })];
  const { store } = await open([talk("session/1", "finch", "Finch", { section: "active", signal: "live", detail: { key: "views.state.Working" } }), row("place/session/1", "page", { children: lines.map(({ id }) => id) }), ...lines], "session/1");
  const { rows } = store.read(), session = rows.get("session/1")!, said = entriesOf(session, { rows, settings }).entries.at(-1)!;
  assert.ok(said.kind === "message");
  assert.deepEqual([said.message.from.name, said.message.from.role, said.message.from.model], ["Finch", "writer", "Summer"]);
  assert.equal(activityOf(session, rows, settings)?.who?.id, said.message.from.id);
  assert.equal(listOf(store).items[0]!.participants?.[0]?.id, said.message.from.id);
  assert.equal(permissionOf({ session: "1", card: 1, role: "writer", action: { key: "ask.wants" }, choices: [], doors: [] } as never, session).from.id, said.message.from.id);
});

test("one list has everyone with their face, what they do and where they are usual, and the roles anyone can take", async () => {
  const { store } = await open([talk("session/1", "rook", "Rook")]);
  store.actions.edit("home", { workspace: "club" });
  await store.roles.ask(opening.startsAt(store)!);
  const cards = () => drawn(store, Directory).split('class="du-prompt-seat"').slice(1), about = (card: string) => card.match(/ title="([^"]*)"/)![1]!.replaceAll("\n", " | "), html = cards();
  assert.equal(html.length, 5);
  for (const [at, words] of [[0, /^Finch \| scout \| Checks the figures \| Usually at club$/], [1, /^Rook \| writer$/], [2, /^Wren \| Listens first\.$/], [3, /^writer \| Puts words together\. \| Orchard · Summer$/], [4, /^scout \| Looks things up\. \| Not signed in · Meadow · Spring$/]] as const) assert.match(about(html[at]!), words);
  assert.ok(html[0]!.includes(picture));
  assert.ok(plain(html[4]!).includes("Looks things up."), "what a role is for stays in sight while nobody is signed in for it");
  opening.gather(store, ["wren"]);
  assert.deepEqual(cards().map(card => /<button[^>]*du-prompt-seat-also/.test(card)), [true, true, false, false, false], "a role is taken by nobody else beside it");
});

test("what a companion does can be checked by another, stays so for whoever takes it over, and a talk with several never is", async () => {
  const { store, draft } = await open([talk("session/1", "wren", "Wren", { groups: { role: "writer", repository: "D:/Work/notes" }, evidence: { seq: 1, request: { session: "1", role: "writer", companion: "wren", folder: "D:/Work/notes", place: { names: [] } } } as never })]);
  opening.gather(store, ["wren"]);
  assert.deepEqual([draft().direct, draft().folder, draft().guessed], [true, "D:/Work/notes", true], "a talk goes on where the last one was");
  const toggle = () => drawn(store).match(/<button[^>]*data-command="check"[^>]*>/)?.[0];
  assert.match(toggle()!, /aria-pressed="false"/);
  opening.check(store, true);
  assert.deepEqual([draft().direct, draft().companion, draft().role, draft().folder], [undefined, "wren", "writer", undefined], "a task goes nowhere the person did not choose");
  assert.match(toggle()!, /aria-pressed="true"/);
  opening.gather(store, ["rook"]);
  assert.deepEqual([draft().direct, draft().companion], [undefined, "rook"]);
  opening.gather(store, ["rook", "finch"]);
  assert.deepEqual([draft().direct, toggle()], [true, undefined]);
  opening.assign(store, "finch", "scout");
  assert.deepEqual([draft().role, draft().others], ["writer", [{ companion: "finch", role: "scout" }]]);
  opening.gather(store, []);
  assert.deepEqual([draft().direct, draft().companion, draft().others, draft().role], [undefined, undefined, undefined, undefined], "nobody in particular is the team");
});

test("everybody chosen has a seat and is named over the box, a role that cannot run says so, and nobody named yet leaves a seat to fill", async () => {
  const { store, sent, draft } = await open(), seats = () => drawn(store, Directory).match(/class="du-prompt-seat"[^>]*data-kind="person".*?(?=class="du-prompt-seat"|<\/section|$)/gs) ?? [];
  assert.ok(!drawn(store).includes("du-prompt-seat"));
  for (const name of ["writer", "scout"]) assert.ok(plain(drawn(store, Directory)).includes(name));
  assert.equal(seats().length, 3);
  assert.ok(seats().every(seat => seat.includes('aria-pressed="false"') && !seat.includes("du-prompt-seat-also")), "with nobody chosen there is nobody to join");
  opening.gather(store, ["wren", "finch"]);
  store.actions.edit("home", { text: "Hello", others: [{ companion: "finch", role: "scout" }] });
  assert.deepEqual(seats().map(seat => [/aria-pressed="true"/.test(seat), seat.includes("du-prompt-seat-also")]).sort(), [[false, true], [true, true], [true, true]]);
  const page = drawn(store), head = page.match(/<h1.*?<\/h1>/s)![0];
  assert.ok(plain(head).includes("Wren and Finch") && head.includes(picture));
  assert.match(page.match(/<button[^>]*du-prompt-to-part[^>]*>/)![0], /data-tone="warning"/, "Meadow has nobody signed in");
  await opening.hand(store, 3, !!draft().direct);
  assert.deepEqual(sent.filter(({ verb }) => verb === "start").map(({ payload }) => [payload.companion, payload.role, payload.others]), [["wren", "writer", [{ companion: "finch", role: "scout" }]]]);
  const empty = await open([], "home", { ...settings, companions: [], regulars: [] });
  assert.ok(plain(drawn(empty.store, Directory)).includes(ui("companions.add")));
});

test("a companion can be asked into an open talk from a menu that shows who they are, and one with an agent alone has no face over it", async () => {
  const { store } = await open([talk("session/1", "finch", "Finch"), row("place/session/1", "page")], "session/1");
  assert.ok(!drawn(store, Box, { place: "session/1", editor: createRef(), go() {} }).includes("du-prompt-to\""));
  store.actions.edit("session/1", { to: ["companion/wren"] });
  const box = drawn(store, Box, { place: "session/1", editor: createRef(), go() {} });
  assert.match(box, /du-prompt-person.*Wren/s);
  const { Window } = await server.ssrLoadModule("/src/places/window.tsx"), header = (html: string) => html.slice(html.indexOf("du-conversation-header"), html.indexOf("du-conversation-header-acts"));
  assert.ok(header(renderToStaticMarkup(createElement(Window, { store }))).includes(picture));
  const other = await open([{ ...talk("session/2", "", "" ), named: undefined }, row("place/session/2", "page")], "session/2");
  assert.ok(!header(renderToStaticMarkup(createElement(Window, { store: other.store }))).includes("du-conversation-header-people"));
});
