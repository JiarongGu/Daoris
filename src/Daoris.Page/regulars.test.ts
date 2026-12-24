// Whom a project usually works with (note 156): offered first where work starts and goes on there, in the role they have there, and chosen in Settings.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { audienceOf } from "./src/core/circle.ts";
import { formOf } from "./src/core/tasks.ts";
import { giveTo } from "./src/core/handing.ts";
import { assign, choose, gather, sites } from "./src/core/opening.ts";
import { handOut } from "./src/core/pressing.ts";
import { postsOf, retire } from "./src/core/posts.ts";
import { regularsAt } from "./src/core/regulars.ts";
import { change, draftState, draftTitle, regularSetting, settingsRows } from "./src/core/settings.ts";
import { Store } from "./src/core/store.ts";
import { ui } from "./src/core/translate.ts";
import { row } from "./src/gallery/row.ts";
import { openFixture } from "./src/gallery/rows.ts";
import type { Row, SettingsView } from "./src/gen/views.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const page = (path: string) => server.ssrLoadModule(path);
const [{ Speaking }, { setLanguage }, { Regulars }, { RegularsHere }, { Companions }, { Who }] = await Promise.all(["/src/assistant/speaking.tsx", "/src/core/translate.ts", "/src/organisms/regulars.tsx",
  "/src/organisms/setting/regulars.tsx", "/src/organisms/companions.tsx", "/src/molecules/directory.tsx"].map(page));
setLanguage("en");
const drawn = (store: Store, what: unknown, props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(what as never, { store, visit() {}, ...props })));
const plain = (html: string) => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");

const companions = ["Wren", "Rook", "Finch"].map(name => ({ id: name.toLowerCase(), name, instructions: "Listens first." }));
const regulars = [{ workspace: "club", people: [{ companion: "finch", role: "scout", for: "Checks the figures" }] },
  { workspace: "club", room: "stage", people: [{ companion: "rook", role: "guide" }, { companion: "finch", role: "scout", for: "Checks the figures" }] }];
const settings = { companions, regulars, casts: ["writer", "scout", "guide"].map(role => ({ role, cast: { provider: "Orchard" }, next: [] })), settings: [], scopes: [], general: {} } as unknown as SettingsView;
const talk = (id: string, place: { workspace?: string; room?: string }, companion?: string, more: Partial<Row> = {}) => row(id, "session", { version: 2, text: "Open day", section: "earlier", signal: "ok", at: "2026-05-01T09:00:00Z",
  since: "2026-05-01T09:00:00Z", groups: { role: "writer", ...place }, acts: ["send", "split"], evidence: { seq: 1, request: { session: id.slice(8), role: "writer", companion, place: { ...place, names: [] }, folder: "", brief: "", lessons: [] } } as unknown as Row["evidence"], ...more });

async function open(rows: Row[], place: string) {
  const store = new Store(async () => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: 1, rows } }) as never, paint => paint(),
    async () => { throw Error("unused"); }, async ({ verb }) => ({ retryable: false, settings: verb === "read" ? settings : undefined }));
  await store.open({ place });
  await store.roles.ask({});
  Object.assign(store.read(), { settings });
  return store;
}

test("whoever is usual where the work is comes first, in the role they have there and not the one they last had elsewhere", async () => {
  const elsewhere = talk("session/9", {}, "finch"), store = await open([talk("session/1", { workspace: "club" }, "wren"), elsewhere, row("place/home", "page", { version: 1 })], "session/1");
  const outside = (one: Row) => audienceOf(store.read(), one).people.filter(({ seat }) => !seat).map(({ companion, role }) => [companion, role]);
  assert.deepEqual(outside(store.read().rows.get("session/1")!), [["finch", "scout"], ["rook", "writer"]]);
  assert.deepEqual(outside(elsewhere), [["wren", "writer"], ["rook", "writer"]], "in no project nobody comes first");
  store.actions.edit("home", { workspace: "club", room: "stage", direct: true, role: "writer", companion: "wren" });
  gather(store, ["wren", "rook", "finch"]);
  assert.deepEqual(store.actions.draft("home").others, [{ companion: "rook", role: "guide" }, { companion: "finch", role: "scout" }]);
});

test("a closed companion card names each project once even if a room has its own duties", async () => {
  const store = await openFixture("settings-posts", paint => paint());
  store.actions.edit("settingsSearch", { key: "" });
  const line = plain(drawn(store, Companions, { view: store.read().settings!, query: "Wren" }));
  assert.match(line, /Wren.*(?:garden and orchard|orchard and garden).*1/);
  assert.ok(!line.includes("Planning"));
});

test("a workspace first named on the companion card can be opened before anyone has spoken there", async () => {
  const store = await openFixture("settings-posts", paint => paint()), { listOf } = await page("/src/assistant/list.ts");
  await store.editor.post("wren", { workspace: "Museum" }, {});
  const project = sites(store).find(site => site.kind === "none" && site.workspace === "Museum");
  assert.ok(project, "the opening can go straight there");
  assert.ok(listOf(store).projects.some(({ title }: { title: string }) => title === "Museum"), "so can the sidebar");
  choose(store, project);
  assert.equal(regularsAt(store.read().settings, { workspace: "Museum" })[0]?.companion, "wren");
});

test("choosing people before their project gives them the same duties, except for roles the person picked", async () => {
  const store = await open([row("place/home", "page", { version: 1 }), row("settings", "settings")], "home"), draft = () => store.actions.draft("home");
  const roles = () => [draft().role, ...draft().others?.map(one => one.role) ?? []];
  const stage = { kind: "none", workspace: "club", room: "stage" } as const;
  gather(store, ["rook", "finch"]);
  choose(store, stage);
  assert.deepEqual(roles(), ["guide", "scout"]);
  choose(store, { kind: "none" });
  assert.deepEqual(roles(), ["writer", "writer"], "a project duty does not become someone's usual role elsewhere");
  assign(store, "finch", "writer");
  gather(store, ["finch", "rook"]);
  choose(store, stage);
  assert.deepEqual(roles(), ["writer", "guide"], "an explicit choice follows the person even when it matched the default");
  gather(store, []);
  gather(store, ["rook", "finch"]);
  assert.deepEqual(roles(), ["guide", "scout"]);
});

test("beside a conversation stand those usual there, each can be given a part in that role or asked in, and what was written for another stays", async () => {
  const store = await open([talk("session/1", { workspace: "club", room: "stage" }, "wren"), row("place/home", "page", { version: 1 })], "session/1"), here = () => store.read().rows.get("session/1")!;
  const html = drawn(store, Regulars, { row: here() }), seen = plain(html);
  assert.match(seen, /Rook.*guide.*Finch.*scout.*Checks the figures/);
  assert.ok(!seen.includes("Wren"), "whoever is only talking here is no regular");
  assert.match(html, /aria-label="Give Finch a part"/);
  const give = (id: string) => giveTo(store, here(), id, handOut(store, here())!.run), parts = () => store.actions.draft(formOf("session/1")).parts!.map(({ companion, role, brief }) => [companion, role, brief]);
  give("finch");
  assert.deepEqual(parts(), [["finch", "scout", ""]]);
  store.actions.edit(formOf("session/1"), { parts: store.actions.draft(formOf("session/1")).parts!.map(part => ({ ...part, brief: "Check the seats." })) });
  give("rook");
  assert.deepEqual(parts(), [["finch", "scout", "Check the seats."], ["rook", "guide", ""]]);
  assert.match(plain(drawn(store, Who, { at: { workspace: "club" }, companion: "finch", choose() {} })), /Finch/);
});

test("a project's settings choose its companions, change what they do there and leave out one its workspace names, and each companion says where that is", async () => {
  const store = await openFixture("settings", paint => paint()), { editor } = store, view = () => store.read().settings!;
  const part = () => drawn(store, RegularsHere, { view: view() }), there = (at: object) => regularsAt(view(), at).map(({ companion, role }) => [companion, role]);
  const item = (id: string) => settingsRows(view()).find(({ group, leaf }) => group === "regulars" && leaf === id)!;
  await editor.visit("roles", { scope: "workspaces/garden" });
  assert.match(plain(part()), /Wren.*Keeps the planting dates right.*builder/);
  await editor.choose(regularSetting("moss"), "{}");
  choose(store, { kind: "none", workspace: "garden" });
  gather(store, ["wren", "moss"]);
  assign(store, "wren", "reviewer");
  store.actions.edit("home", { text: "Water the lilies." });
  await editor.choose(item("moss").row, JSON.stringify({ role: "reviewer" }));
  const draft = store.actions.draft("home");
  assert.deepEqual([draft.role, draft.others?.[0]?.role, draft.text], ["reviewer", "reviewer", "Water the lilies."]);
  assert.deepEqual(there({ workspace: "garden" }), [["wren", "builder"], ["moss", "reviewer"]]);
  assert.match(plain(drawn(store, Companions, { view: view(), query: "" })), /Wren/);
  await editor.visit("roles", { scope: "rooms/garden/Planning", workspace: "garden" });
  assert.equal(item("wren").row.modified, false, "a room goes by its workspace");
  await editor.choose(item("wren").row, "false");
  assert.deepEqual([there({ workspace: "garden", room: "Planning" }), there({ workspace: "garden" }).length], [[["moss", "reviewer"]], 2]);
  assert.match(plain(part()), /Wren.*Not usual here.*Bring back/);
  await editor.choose(item("wren").row);
  assert.equal(there({ workspace: "garden", room: "Planning" }).length, 2);
  for (const language of ["zh-Hans", "en"]) {
    setLanguage(language);
    assert.doesNotMatch(part(), /regulars\.(?!wren|moss)|companion\./, language);
  }
});

test("from their own card a companion is given a project, stands apart in one room of it and is taken out, while every other post and what they are at goes on", async () => {
  const store = await openFixture("settings-posts", paint => paint()), { editor } = store, view = () => store.read().settings!;
  const card = () => drawn(store, Companions, { view: view(), query: "" }), said = () => plain(card()), garden = { workspace: "garden" }, planning = { workspace: "garden", room: "Planning" };
  const there = (at: object, id = "wren") => regularsAt(view(), at).find(({ companion }) => companion === id), scopes = () => postsOf(store, "wren").posts.map(({ scope }) => scope);
  const file = async (scope: string) => JSON.parse((await store.actions.query("settings", 1, "read", { scope })).settings!.text || "{}").regulars;
  assert.equal(view().selected.id, "machine");
  assert.deepEqual(scopes(), ["workspaces/garden", "rooms/garden/Planning", "repositories/orchard"]);
  assert.match(said(), /garden Workspace.*Keeps the planting dates right.*Greenhouse log.*garden \/ Planning Room.*Not as at garden.*Reads the plan once more.*orchard Repository/);

  // A place they are not at yet: the file of that project is written, and the page stays with the companion.
  assert.ok(postsOf(store, "wren").free.some(({ scope }) => scope === "workspaces/field"));
  await editor.post("wren", { workspace: "field" }, { role: "reviewer" });
  assert.deepEqual([view().selected.id, there({ workspace: "field" }), await file("machine")], ["machine", { companion: "wren", role: "reviewer" }, undefined]);
  // What a room says like its workspace is not said twice, and leaving one out of a workspace that names them is said there.
  await editor.post("wren", planning, { role: "builder", for: "Keeps the planting dates right" });
  assert.deepEqual([await file("rooms/garden/Planning"), scopes().includes("rooms/garden/Planning")], [{}, false]);
  await editor.post("wren", planning);
  assert.deepEqual([await file("rooms/garden/Planning"), there(planning), there(garden)?.role], [{ wren: false }, undefined, "builder"]);
  assert.match(said(), /garden \/ Planning Saved Room Not usual here Bring back/);

  // The words of a post are the one draft Settings keeps. Another window's change to the same post is told, and nothing is written over it.
  editor.beginPost("wren", garden);
  editor.edit({ text: JSON.stringify({ role: "builder", for: "Waters the beds" }) });
  assert.equal(editor.left(store.actions.draft("settings")), false);
  assert.equal(draftState({ store, view: view() }).reason, undefined);
  await editor.visit("general");
  assert.deepEqual([editor.left(store.actions.draft("settings")), draftTitle(view(), store.actions.draft("settings"))], [true, "Usual companions · Wren · garden"]);
  await editor.resume();
  assert.deepEqual([editor.left(store.actions.draft("settings")), view().selected.id, store.actions.draft("settingsSearch").key], [false, "machine", "wren"]);
  const now = (await store.actions.query("settings", 1, "read", { scope: "workspaces/garden" })).settings!;
  await store.actions.query("settings", 1, "write", change(now, regularSetting("wren"), JSON.stringify({ role: "lead" })));
  await editor.inspect();
  assert.match(draftState({ store, view: view() }).now ?? "", /lead/);
  editor.keep();
  await editor.save();
  assert.deepEqual(there(garden), { companion: "wren", role: "builder", for: "Waters the beds" });

  // Out of one project: the others stand, and so does the conversation, which is told of still.
  await editor.post("wren", garden);
  assert.deepEqual(scopes(), ["workspaces/field", "repositories/orchard"]);
  assert.ok(store.read().rows.get("session/7")!.acts.includes("send"));
  assert.match(said(), /Also at work.*Greenhouse log/);
  await retire(store, "wren");
  assert.deepEqual([scopes(), there({ workspace: "field" })], [[], undefined]);
  assert.match(said(), /Only in the assistant/);
});
