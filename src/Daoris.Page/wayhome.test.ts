// The way out of Settings: one press leads to the work it was opened from, by its name, whatever was read there meanwhile. Back goes page by page. What the
// person had in hand, there and in Settings, is as they left it.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { change } from "./src/core/settings.ts";
import { Store } from "./src/core/store.ts";
import { row } from "./src/gallery/row.ts";
import { openFixture } from "./src/gallery/rows.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const { Window } = await server.ssrLoadModule("/src/places/window.tsx");
const { setLanguage, ui } = await server.ssrLoadModule("/src/core/translate.ts");
setLanguage("en");

const work = "session/7", at = (store: Store) => store.read().place;
const open = () => openFixture("navigation", paint => paint());
const page = ({ actions }: Store) => { const { kind, key } = actions.draft("settingsSearch"); return [kind, key]; };
const enter = async (store: Store, ...to: Parameters<Store["editor"]["visit"]>) => {
  await store.editor.visit(...to);
  await store.open({ place: "settings" });
};
const html = (store: Store): string => renderToStaticMarkup(createElement(Window, { store }));
/// The first control of the page, and what it says.
const first = (store: Store) => { const [, shown] = html(store).split("<main"); return shown!.match(/<button[^>]*>(.*?)<\/button>/s)![1]!.replace(/<[^>]*>/g, "").replaceAll("&quot;", '"'); };

test("one press leaves Settings for the work it was opened from, however many pages were read, and nothing in hand there is lost", async () => {
  const store = await open();
  store.actions.edit(work, { text: "half a thought" });
  store.choosePane({ tab: "file", path: "calendar.md" });
  await enter(store, "accounts");
  for (const kind of ["roles", "permissions", "all", "general"] as const) await store.editor.visit(kind);
  assert.equal(first(store), ui("settings.backTo", { title: "Check the planting calendar" }), "it stands before everything else and says where it leads");
  assert.ok(await store.comeBack());
  assert.deepEqual([at(store), store.actions.draft(work).text, store.pane()?.path], [work, "half a thought", "calendar.md"]);
  await store.travel(1);
  assert.equal(at(store), "settings", "Settings is still ahead");
});

test("Back goes through the pages of Settings, each as it was left, and a card that opens is no page", async () => {
  const store = await open(), { actions, editor } = store;
  await enter(store, "accounts");
  await editor.visit("roles", { scope: "workspaces/garden" });
  actions.edit("settingsSearch", { key: "builder" });
  await editor.visit("permissions", { role: "builder" });
  await store.travel(-1);
  assert.deepEqual([at(store), ...page(store), store.read().settings!.selected.id], ["settings", "roles", "builder", "workspaces/garden"]);
  await store.travel(-1);
  assert.deepEqual(page(store), ["accounts", ""]);
  await store.travel(1);
  assert.deepEqual(page(store), ["roles", "builder"]);
  await store.travel(-1);
  await store.travel(-1);
  assert.equal(at(store), work);
  // A conversation opened from a card is left for that card again, and Settings still knows where it was first opened.
  await enter(store, "companions", { key: "wren" });
  await store.open({ place: "session/1" });
  await editor.visit("general");
  await store.travel(-1);
  assert.deepEqual([at(store), ...page(store), store.origin().place], ["settings", "companions", "wren", work]);
});

test("the way out leads to the page of Home it was opened from, past a place that has gone, and Home where there was none", async () => {
  const known = ["session/7", "session/8"], gone = new Set<string>();
  const store = new Store(async ({ place }) => ({ status: { stream: 1, revision: 1, ready: true, asks: [] },
    snapshot: { place: place === "workspace" ? "settings" : place, seq: 1, rows: known.filter(id => !gone.has(id)).map(id => row(id, "session", { text: "Notes " + id })) } }),
    paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: "workspace" });
  assert.equal(first(store), ui("settings.back", { place: ui("views.home") }), "a window that opens on Settings has a way out as well");
  await store.comeBack();
  assert.equal(at(store), "home");
  await store.open({ place: "session/7" });
  for (const section of ["compose", "team", "attention"] as const) {
    await store.open({ place: "home" }, undefined, { section });
    await store.open({ place: "settings" });
    assert.equal(first(store), ui("settings.back", { place: ui(section === "compose" ? "press.branch" : section === "team" ? "nav.members" : "nav.inbox") }));
    await store.comeBack();
    assert.deepEqual([at(store), store.read().section], ["home", section]);
  }
  await store.open({ place: "session/8" });
  gone.add("session/8");
  await store.open({ place: "settings" });
  await store.comeBack();
  assert.deepEqual([at(store), store.read().section], ["home", "attention"], "what is no longer there gives way to the place before it");
});

test("a change left unsaved is still open after a look at the work, and the way to Settings says that it waits", async () => {
  const store = await open(), { editor } = store, waiting = () => html(store).includes(ui("settings.unsaved"));
  await enter(store, "roles", { key: "builder" });
  editor.begin(change(store.read().settings!, store.read().settings!.settings.find(({ key }) => key === "roles.builder.instructions")!));
  await store.comeBack();
  assert.equal(waiting(), false, "an editor nobody typed in holds nothing");
  await store.open({ place: "settings" });
  editor.edit({ text: '"Mine"' });
  await store.comeBack();
  assert.equal(waiting(), true);
  await store.travel(1);
  assert.deepEqual([store.actions.draft("settings").text, editor.left(store.actions.draft("settings"))], ['"Mine"', false]);
  editor.discard();
  await store.comeBack();
  assert.equal(waiting(), false);
});
