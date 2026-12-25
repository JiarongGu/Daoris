import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { change, companionDraft, companionName, companionText, delegatePlace, draftState, heldBy, limitSteps, lockOf, reorder, scopeName, sections, settingsRows, unfinished } from "./src/core/settings.ts";
import { delegatePlaces, delegatesOf, givers, handingDraft, mayAssign, resetDraft, splitOf, withDelegates, withSplit, type Handing } from "./src/core/delegating.ts";
import { ui as labelOf } from "./src/core/translate.ts";
import type { Store } from "./src/core/store.ts";
import { row } from "./src/gallery/row.ts";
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

test("a role's card says whom it can give work to, whether it may, and who can give work to it", async () => {
  const store = await open("settings-roles"), view = () => store.read().settings!;
  const shown = () => draw(store).replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");
  await store.editor.visit("roles", { key: "lead" });
  assert.ok(shown().includes(ui("roles.handing.allow")));
  assert.deepEqual(chosen(draw(store), "roles.lead.doors.split"), [ui("permissions.allow")]);
  assert.ok(shown().includes(ui("roles.receives.none")), "nobody names the lead");

  await store.editor.visit("roles", { key: "builder" });
  assert.ok(shown().includes(ui("roles.handing.nobody")));
  assert.deepEqual(givers(view(), "builder"), ["lead · " + labelOf("roles.samePlace")]);
  assert.ok(shown().includes("lead · " + ui("roles.samePlace")));
  assert.ok(shown().includes(ui("roles.handsTo", { who: "builder and reviewer" })), "a closed card says it too");

  // Asking for advice needs no permission to give work away, and each says so for itself.
  await store.editor.visit("roles", { key: "lead" });
  settingOf(store, "roles.lead.doors.split").effective.value = "false";
  assert.ok(shown().includes(ui("roles.handing.refused")) && !shown().includes(ui("roles.handsTo", { who: "builder and reviewer" })));
  assert.deepEqual(givers(view(), "builder"), []);
  settingOf(store, "roles.lead.doors.split").effective.value = "ask";
  assert.ok(shown().includes(ui("roles.handing.ask")));
  assert.deepEqual(givers(view(), "builder"), ["lead · " + labelOf("roles.samePlace") + " · " + labelOf("roles.asksFirst")]);

  // Changing what it gave out goes by the same choice, and its row says which setting that is and where.
  const split = settingOf(store, "roles.lead.doors.split"), from = () => settingsRows(view()).find(({ row }) => row.key === "roles.lead.doors.redirect")!.current.from;
  const redirect = { ...split, key: "roles.lead.doors.redirect", path: ["roles", "lead", "doors", "redirect"], modified: false, declarations: [], effective: { ...split.effective } };
  view().settings.push(redirect);
  const follows = labelOf("settings.follows", { action: labelOf("door.split") });
  assert.equal(from(), follows);
  redirect.effective.path = "defaults.doors.split";
  assert.equal(from(), follows + " · " + labelOf("settings.defaults"));
  redirect.effective.path = redirect.key;
  assert.equal(from(), labelOf("settings.here"));
  // A project's own file can decide it too. The rule in that file follows nothing.
  redirect.effective = { file: "/work/daoris.json", path: "rules.act.split@1", value: "ask" };
  assert.equal(from(), follows + " · " + labelOf("settings.outside"));
  redirect.path = ["roles", "lead", "doors", "outside/repositories/orchard/0"];
  redirect.key = redirect.path.join(".");
  assert.equal(settingsRows(view()).find(({ row }) => row.key === redirect.key)!.current.from, labelOf("settings.outside"));
});

test("a colleague and the permission to give them work are one save, and one press takes the permission back", async () => {
  const store = await open("settings-roles"), { editor } = store, view = () => store.read().settings!;
  const now = () => [delegatesOf(view(), "builder"), mayAssign(view(), "builder")];
  await editor.visit("roles", { key: "builder" });
  assert.deepEqual(now(), [[], "false"]);
  editor.begin(handingDraft(view(), "builder"));
  assert.equal(editor.dirty(), false);
  editor.edit({ text: withDelegates(view(), "builder", store.actions.draft("settings").text, [{ role: "reviewer", workspace: "pond" }]) });
  const html = draw(store), words = html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");
  assert.deepEqual(chosen(html, "roles.builder.delegates"), [ui("permissions.allow")], "what the save will allow is there to read before it");
  assert.ok(words.includes("pond") && words.includes(ui("roles.savesTo.person")));
  assert.ok(await editor.save());
  assert.deepEqual(now(), [[{ role: "reviewer", workspace: "pond" }], "allow"]);
  assert.ok(draw(store).includes(ui("settings.saved")));

  assert.ok(await editor.choose(settingOf(store, "roles.builder.doors.split"), "false"));
  assert.deepEqual(now(), [[{ role: "reviewer", workspace: "pond" }], "false"]);
  // The person said no, so another colleague does not turn it into a yes.
  editor.begin(handingDraft(view(), "builder"));
  editor.edit({ text: withDelegates(view(), "builder", store.actions.draft("settings").text, [{ role: "reviewer" }]) });
  assert.ok(await editor.save());
  assert.deepEqual(now(), [[{ role: "reviewer" }], "false"]);
});

/// The form with these colleagues, as the page edits it.
const colleagues = (store: Store, role: string, ...roles: string[]) =>
  store.editor.edit({ text: withDelegates(store.read().settings!, role, store.actions.draft("settings").text, roles.map(role => ({ role }))) });
const handed = (store: Store) => (JSON.parse(store.actions.draft("settings").text) as Handing).split;

test("a refusal or a question somebody wrote stands when a colleague is chosen, wherever it was written", async () => {
  for (const said of ["false", '"ask"']) for (const scope of ["machine", "workspaces/garden"]) {
    const store = await open("settings-roles"), { editor } = store, view = () => store.read().settings!, may = said.replaceAll('"', "");
    await editor.visit("roles", { key: "builder" });
    assert.ok(await editor.choose(settingOf(store, "defaults.doors.split"), said));
    await editor.inspect(scope);
    editor.begin(handingDraft(view(), "builder"));
    colleagues(store, "builder", "reviewer");
    assert.equal(handed(store), undefined, said + " at " + scope);
    const words = draw(store).replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");
    assert.deepEqual(chosen(draw(store), "roles.builder.delegates"), [ui(may === "ask" ? "permissions.ask" : "permissions.refused")]);
    assert.ok(words.includes(ui("roles.may.stands", { from: ui("settings.defaults") + " · " + ui("settings.person") })), "the form says who said so");
    assert.ok(await editor.save());
    assert.deepEqual([delegatesOf(view(), "builder").length, mayAssign(view(), "builder"), settingOf(store, "roles.builder.doors.split").modified], [1, may, false]);
  }
});

test("changing colleagues there are already, or where one works, gives no permission nobody gave", async () => {
  const at = { key: "roles.builder.delegates", path: ["roles", "builder", "delegates"], effective: { file: "", path: "" }, modified: false };
  for (const [what, next] of Object.entries({
    "another place": [{ role: "reviewer", workspace: "pond" }, { role: "lead" }], "one fewer": [{ role: "lead" }], "one more": [{ role: "reviewer" }, { role: "lead" }, { role: "builder" }],
  })) {
    const store = await open("settings-roles"), { editor } = store, view = () => store.read().settings!;
    await editor.visit("roles", { key: "builder" });
    assert.ok(await editor.choose(at, '[{"role":"reviewer"},{"role":"lead"}]'));
    editor.begin(handingDraft(view(), "builder"));
    editor.edit({ text: withDelegates(view(), "builder", store.actions.draft("settings").text, next) });
    assert.equal(handed(store), undefined, what);
    assert.deepEqual(chosen(draw(store), "roles.builder.delegates"), [ui("permissions.refused")]);
    assert.ok(await editor.save());
    assert.deepEqual([delegatesOf(view(), "builder").length, mayAssign(view(), "builder")], [next.length, "false"], what);
  }
});

test("a colleague added and taken out again leaves nothing behind, and a choice of the person's stays through both", async () => {
  const store = await open("settings-roles"), { editor } = store, view = () => store.read().settings!;
  await editor.visit("roles", { key: "builder" });
  editor.begin(handingDraft(view(), "builder"));
  colleagues(store, "builder", "reviewer");
  assert.equal(handed(store), "allow");
  assert.ok(draw(store).includes(ui("roles.may.suggested")), "a suggestion is told as one");
  colleagues(store, "builder");
  assert.deepEqual([handed(store), editor.dirty()], [undefined, false]);

  for (const may of ["ask", "false"] as const) {
    colleagues(store, "builder", "reviewer");
    editor.edit({ text: withSplit(store.actions.draft("settings").text, splitOf(may)) });
    colleagues(store, "builder");
    colleagues(store, "builder", "lead");
    assert.equal(String(handed(store)), may);
  }
});

test("the permission that came with the colleagues goes with the last of them, saved or reset, and a question stays", async () => {
  for (const way of ["emptied", "reset"]) {
    const store = await open("settings-roles"), { editor } = store, view = () => store.read().settings!;
    await editor.visit("roles", { key: "builder" });
    editor.begin(handingDraft(view(), "builder"));
    colleagues(store, "builder", "reviewer");
    assert.ok(await editor.save());
    editor.discard();
    if (way === "reset") editor.begin(resetDraft(view(), "builder"));
    else { editor.begin(handingDraft(view(), "builder")); colleagues(store, "builder"); }
    const html = draw(store);
    assert.ok(html.includes('data-row="draft"') && html.includes(ui("roles.may.leaves")), way + " tells it before the save");
    assert.ok(await editor.save());
    assert.deepEqual([delegatesOf(view(), "builder"), mayAssign(view(), "builder"), settingOf(store, "roles.builder.doors.split").modified], [[], "false", false], way);

    // What the person set for this role themselves is not theirs to lose with a colleague.
    await editor.choose(settingOf(store, "roles.builder.doors.split"), '"ask"');
    editor.begin(handingDraft(view(), "builder"));
    colleagues(store, "builder", "reviewer");
    colleagues(store, "builder");
    assert.equal(handed(store), undefined);
    assert.equal(mayAssign(view(), "builder"), "ask");
    editor.discard();
  }
});

test("a change of the permission elsewhere is shown before the colleagues are saved over it", async () => {
  const store = await open("settings-roles"), { editor } = store, view = () => store.read().settings!;
  await editor.visit("roles", { key: "lead" });
  editor.begin(handingDraft(view(), "lead"));
  editor.edit({ text: withDelegates(view(), "lead", store.actions.draft("settings").text, [{ role: "builder" }]) });
  settingOf(store, "roles.lead.doors.split").effective.value = "false";
  const { now, reason } = draftState({ store, view: view() });
  assert.equal(reason, labelOf("settings.conflict"));
  assert.ok(now!.includes(labelOf("permissions.refused")));
});

test("work can be given to any place there is something in, a project that only a conversation has named included", async () => {
  const store = await open("settings");
  await store.editor.visit("roles");
  store.read().rows.set("session/99", row("session/99", "session", { groups: { workspace: "pond" } }));
  const places = delegatePlaces(store), whole = places.filter(({ projects, room, repository }) => !projects && !room && !repository).map(({ workspace }) => workspace);
  assert.ok(!store.read().settings!.scopes.some(({ choices }) => choices.some(({ name }) => name === "pond")), "no settings file is needed for it");
  assert.ok(["garden", "pond"].every(name => whole.includes(name)));
  assert.deepEqual([places[0], places.at(-1)], [{}, { projects: "any" }]);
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
