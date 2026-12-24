import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { change, companionDraft, companionName, companionText, delegatePlace, draftState, heldBy, limitSteps, lockOf, reorder, scopeName, sections, settingsRows, unfinished } from "./src/core/settings.ts";
import { ui as labelOf } from "./src/core/translate.ts";
import type { Store } from "./src/core/store.ts";
import { openFixture } from "./src/gallery/rows.ts";
import { components } from "./vite.config.ts";

async function load() {
  const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components,
    optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  try {
    const { Settings } = await vite.ssrLoadModule("/src/places/settings.tsx");
    const { setLanguage, ui } = await vite.ssrLoadModule("/src/core/translate.ts");
    return { Settings, setLanguage, ui };
  } finally { await vite.close(); }
}
const { Settings, setLanguage, ui } = await load();
setLanguage("en");

const open = (state: string) => openFixture(state, paint => paint());
const draw = (store: Store) => renderToStaticMarkup(createElement(Settings, { store, visit: assert.fail }));
const settingOf = (store: Store, key: string) => store.read().settings!.settings.find(r => r.key === key)!;
/// One press on the page: whether it can be taken, by the words a reader hears.
const button = (html: string, name: string) => [...html.matchAll(/<button[^>]*>(?:(?!<\/button>).)*/gs)].map(([text]) => text)
  .find(text => (/ aria-label="([^"]*)"/.exec(text)?.[1] ?? text.replace(/<[^>]*>/g, "")).trim() === name);
const chosen = (html: string, setting: string) => {
  const row = html.slice(html.indexOf(`data-command="setting/${setting}"`)).split("</article>")[0]!;
  return [...row.matchAll(/aria-pressed="true"[^>]*>(?:<[^>]*>)*([^<]+)/g)].map(m => m[1]);
};

test("a room's settings name its project, follow its instructions and keep a like-named room apart", async () => {
  const store = await open("settings");
  await store.editor.visit("roles");
  for (const workspace of ["garden", "field"]) {
    await store.editor.inspect({ scopeKind: "room", workspace, name: "Planning" });
    const { selected } = store.read().settings!;
    assert.equal(selected.id, "rooms/" + workspace + "/Planning");
    const label = scopeName(selected);
    assert.ok(label.includes(workspace) && label.includes("Planning"));
    assert.equal(delegatePlace({ workspace, room: "Planning" }), workspace + " / Planning");
    assert.ok(draw(store).includes(label));
    assert.equal(settingOf(store, "defaults.instructions").effective.value === "春天", workspace === "garden");
  }
});

test("every section is one page of the shell, named by its tab, with the search and only its own settings", async () => {
  const store = await open("settings");
  for (const kind of sections) {
    await store.editor.visit(kind);
    const html = draw(store);
    assert.equal(html.match(/aria-selected="true" aria-controls="settings"/g)?.length, 1, kind);
    assert.match(html, RegExp(`id="settings-${kind}"[^>]*aria-selected="true"`), kind);
    assert.match(html, RegExp(`<div[^>]*data-command="${kind}"[^>]*role="tabpanel" id="settings" aria-labelledby="settings-${kind}"`), kind);
    assert.match(html, /<input[^>]*type="search"/, "a search leads to its field from any section");
  }
});

test("a companion is the person's own: added, renamed and removed by one id, from whatever project was last looked at", async () => {
  const store = await open("settings"), { editor } = store, view = () => store.read().settings!;
  await editor.visit("roles", { scope: "workspaces/garden" });
  await editor.visit("companions");
  assert.equal(view().selected.id, "machine");
  editor.begin(companionDraft(view(), { id: "lark", name: "Lark", instructions: "" }), "lark");
  assert.ok(draw(store).includes('data-command="companion/lark"'), "there is a card before any file holds them");
  editor.edit({ text: JSON.stringify({ name: "Lark", instructions: "Asks before guessing." }) });
  await editor.save();
  assert.deepEqual(view().companions.find(({ id }) => id === "lark"), { id: "lark", name: "Lark", instructions: "Asks before guessing." });
  editor.begin(companionDraft(view(), view().companions.find(({ id }) => id === "lark")!), "lark");
  editor.edit({ text: JSON.stringify({ name: "Finch", instructions: "Asks before guessing." }) });
  await editor.save();
  assert.deepEqual([companionName(view(), "lark"), view().companions.length], ["Finch", 3]);
  assert.equal(settingsRows(view(), "finch")[0]?.title, "Finch", "a search finds them by the name they have now");
  await editor.choose({ key: "companions.lark", path: ["companions", "lark"], modified: true, effective: { file: "", path: "" } });
  assert.equal(companionName(view(), "lark"), undefined);
});

test("a companion is seen by the picture they were given, which a change of name or words leaves alone, and by their letters without one", async () => {
  const store = await open("settings-companions"), { editor } = store, view = () => store.read().settings!, who = () => view().companions.find(({ id }) => id === "wren")!;
  const { avatar, instructions } = who(), faces = () => [...draw(store).matchAll(/<img src="([^"]*)"/g)].map(([, source]) => source);
  assert.ok(avatar);
  assert.deepEqual(faces(), [avatar, avatar], "in their own card, and nobody else is given a picture");
  editor.begin(companionDraft(view(), who()));
  editor.edit({ text: companionText({ ...who(), name: "Robin" }) });
  assert.ok(button(draw(store), ui("companions.picture.replace")) && button(draw(store), ui("companions.picture.remove")));
  await editor.save();
  assert.deepEqual(who(), { id: "wren", name: "Robin", instructions, avatar });
  editor.begin(companionDraft(view(), who()));
  editor.edit({ text: companionText({ ...who(), avatar: undefined }) });
  assert.deepEqual(faces(), [], "what is not saved yet can be seen");
  assert.ok(button(draw(store), ui("companions.picture.choose")) && !button(draw(store), ui("companions.picture.remove")));
  await editor.save();
  assert.deepEqual(who(), { id: "wren", name: "Robin", instructions }, "and nothing of it stays in the file");
});

test("a choice shows what was pressed at once, keeps it, and gives the inherited value back", async () => {
  const store = await open("settings"), { editor } = store, key = "general.theme";
  await editor.visit("general");
  const saving = editor.choose(settingOf(store, key), '"dark"');
  assert.deepEqual(chosen(draw(store), key), [ui("settings.dark")], "the press shows before the answer");
  await saving;
  assert.equal(settingOf(store, key).effective.value, "dark");
  assert.deepEqual(chosen(draw(store), key), [ui("settings.dark")]);
  await editor.choose(settingOf(store, key));
  assert.equal(settingOf(store, key).modified, false);
  assert.notDeepEqual(chosen(draw(store), key), [ui("settings.dark")]);
});

test("one draft is open at a time: the rest of the page says why it waits, and discarding frees it with nothing written", async () => {
  const store = await open("settings-roles"), { actions, editor } = store, key = "roles.builder.instructions", before = settingOf(store, key).effective.value;
  editor.begin(change(store.read().settings!, settingOf(store, key)));
  const view = () => ({ store, view: store.read().settings! });
  assert.equal(heldBy(view()), undefined, "an editor nobody typed in holds nothing back");
  editor.edit({ text: '"Mine"' });
  assert.equal(heldBy(view()), ui("settings.finish"));
  assert.equal(lockOf(view()), undefined, "a choice that applies at the press is not held back");
  assert.equal(draftState(view()).reason, undefined);
  assert.match(button(draw(store), ui("settings.edit") + " " + ui("settings.cast"))!, /aria-disabled="true"/);
  editor.discard();
  assert.equal(actions.draft("settings").scope, undefined);
  assert.equal(settingOf(store, key).effective.value, before);
  assert.equal(draw(store).includes('data-row="draft"'), false);
});

test("a draft that cannot be saved says why beside its button, in words and not only as a tip", async () => {
  const store = await open("settings-empty"), { editor } = store;
  await editor.visit("accounts");
  const [group] = store.read().rows.get("accounts")!.providers!, path = ["accounts", group!.provider];
  editor.begin(change(store.read().settings!, { key: path.join("."), path, json: "[]", effective: { file: "", path: "" }, modified: false },
    JSON.stringify([...group!.accounts.map(a => ({ name: a.name, env: {} })), { name: "", env: {} }])), group!.provider + "/" + group!.accounts.length);
  const html = draw(store);
  assert.match(button(html, ui("accounts.add"))!, /aria-disabled="true"/);
  assert.ok(html.replace(/<[^>]*>/g, " ").includes(ui("accounts.unnamed")));
});

test("a role can consult colleagues without needing permission to give away work", async () => {
  const store = await open("settings-roles");
  await store.editor.visit("roles", { key: "builder" });
  const view = store.read().settings!;
  const keys = ["delegates", "doors.ask", "doors.split"];
  view.settings = view.settings.filter(r => !keys.some(key => r.key === "roles.builder." + key));
  function set(key: string, value: string) {
    const path = ["roles", "builder", ...key.split(".")];
    view.settings.push({ key: path.join("."), path, effective: { file: "", path: "", value }, modified: false, additive: false, declarations: [] });
  }
  set("delegates", '[{"workspace":"gallery","role":"curator"}]');
  set("doors.ask", "allow");
  const shown = () => draw(store).replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");
  assert.ok(shown().includes("Consult colleagues · Allowed"), "asking works without split");
  assert.ok(shown().includes("Assign work · Unavailable"), "no such action here");
  set("doors.split", "ask");
  settingOf(store, "roles.builder.doors.ask").effective.value = "false";
  assert.ok(shown().includes("Consult colleagues · Refused"));
  assert.ok(shown().includes("Assign work · Ask before use"));
});

test("a role is edited where it stands, and one just named has its card and its agent before any file knows it", async () => {
  const store = await open("settings-roles"), { editor } = store, view = store.read().settings!;
  await editor.visit("roles", { key: "builder" });
  const html = draw(store);
  assert.match(html, /data-command="role\/builder"[^>]*data-open/);
  for (const leaf of ["instructions", "delegates", "onLimit"]) assert.ok(html.includes(`data-command="setting/roles.builder.${leaf}"`), leaf);
  assert.ok(button(html, ui("roles.permissions")) && button(html, ui("roles.more")), "a role leads to its permissions and to its keys");
  const cast = view.casts.find(c => c.role === "builder")!;
  editor.begin({ ...change(view, { key: "roles.scout.cast", path: ["roles", "scout", "cast"], effective: { file: "", path: "" }, modified: false },
    JSON.stringify({ cast: cast.cast, next: [] })) }, "scout");
  const adding = draw(store);
  assert.match(adding, /data-command="role\/scout"[^>]*data-open/);
  assert.ok(adding.includes('data-row="draft"') && !adding.includes("setting/roles.scout.instructions"));
});

test("a search without an answer can be cleared, and names what the other sections hold", async () => {
  const store = await open("settings"), { actions, editor } = store;
  await editor.visit("roles");
  actions.edit("settingsSearch", { text: "no such words anywhere" });
  assert.ok(button(draw(store), ui("settings.clear")));
  await editor.visit("general", { text: "Instructions" });
  const number = settingsRows(store.read().settings, "Instructions").length;
  assert.ok(number > 0 && button(draw(store), ui("settings.elsewhere", { number: String(number) })));
});

test("lists move and drop in place, and a colleague without a name holds the save", () => {
  assert.deepEqual(reorder(["a", "b", "c"], 2, 0), ["c", "a", "b"]);
  assert.deepEqual(reorder(["a", "b"], 0, -1), ["b"]);
  assert.equal(new Set(limitSteps).size, limitSteps.length);
  assert.ok(unfinished("delegates", '[{"role":" "}]'));
  assert.equal(unfinished("delegates", '[{"role":"reader"}]'), undefined);
  assert.equal(delegatePlace({ projects: "any" }), labelOf("roles.allProjects"));
  assert.equal(delegatePlace({ workspace: "garden", projects: true }), labelOf("roles.anyProject", { workspace: "garden" }));
  assert.equal(delegatePlace({}), labelOf("roles.samePlace"));
  assert.equal(unfinished("instructions", '""'), undefined);
});
