import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { setupOf } from "./src/core/context.ts";
import { change, settingsRows, setupParts } from "./src/core/settings.ts";
import type { Store } from "./src/core/store.ts";
import type { Brought, ContextRun } from "./src/gen/views.ts";
import { openFixture } from "./src/gallery/rows.ts";
import { components } from "./vite.config.ts";

async function load() {
  const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components,
    optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  try {
    const { Settings } = await vite.ssrLoadModule("/src/places/settings.tsx");
    const { Setup } = await vite.ssrLoadModule("/src/organisms/context.tsx");
    const { setLanguage, ui } = await vite.ssrLoadModule("/src/core/translate.ts");
    return { Settings, Setup, setLanguage, ui };
  } finally { await vite.close(); }
}
const { Settings, Setup, setLanguage, ui } = await load();
setLanguage("en");

const words = (html: string) => html.replace(/<[^>]*>/g, " ").replace(/&#x27;/g, "'").replace(/\s+/g, " ");
const run = (provider: string, ...brought: Brought[]): ContextRun => ({ run: 1, cast: { provider }, whole: true, entries: 1, sent: 1, brought });
const notes: Brought = { part: "mcp", from: "personal", name: "notes", path: "/home/.claude.json" };
const rules: Brought = { part: "instructions", from: "project", name: "CLAUDE.md", path: "/work/CLAUDE.md" };

test("a role chooses what it brings from the person and from the project, each part by itself", async () => {
  const store = await openFixture("settings-roles", paint => paint()), { editor } = store;
  await editor.visit("roles", { key: "builder" });
  const draw = () => renderToStaticMarkup(createElement(Settings, { store, visit: assert.fail }));
  const settingOf = (key: string) => settingsRows(store.read().settings).find(i => i.row.key === key)!;
  const mine = settingOf("roles.builder.setup.personal"), theirs = settingOf("roles.builder.setup.project");
  assert.equal(mine.current.value, setupParts.map(part => ui("settings.part." + part)).join(", "));
  assert.equal(theirs.current.value, [ui("settings.part.instructions"), ui("settings.part.skills")].join(", "), "what would start a program waits for the choice");
  for (const { row } of [mine, theirs]) assert.ok(draw().includes(`data-command="setting/${row.key}"`), row.key);

  editor.begin(change(store.read().settings!, theirs.row));
  const editing = draw().split(`data-command="setting/${theirs.row.key}"`)[1]!;
  for (const part of setupParts) assert.ok(words(editing).includes(ui(`settings.part.${part}.help`)), part);
  editor.edit({ text: "[]" });
  await editor.save();
  assert.equal(settingOf("roles.builder.setup.project").current.value, ui("settings.setup.nothing"), "a role can bring nothing");
  assert.equal(settingOf("roles.builder.setup.personal").current.value, mine.current.value);
});

test("the last agent's setup is told by part, with what went wrong, what was left and how it differs from the maker before it", () => {
  const failed: Brought = { ...notes, state: "failed", detail: "no such program" }, tidy: Brought = { part: "skills", from: "personal", name: "tidy" };
  const found = setupOf([run("claude", rules, notes, tidy), run("codex", { ...rules, state: "always" }, failed, { ...tidy, state: "unchosen" }, { part: "settings", from: "personal", name: "model", state: "role" })]);
  assert.deepEqual(found.here.map(g => [g.part, g.items.map(i => i.name)]), [["instructions", ["CLAUDE.md"]]]);
  assert.deepEqual(found.wrong, [failed]);
  assert.deepEqual(found.left.map(i => i.name), ["tidy", "model"]);
  assert.equal(found.before?.provider, "claude");
  assert.deepEqual([found.gained, found.lost.map(i => i.name)], [[], ["notes", "tidy"]]);
  assert.equal(setupOf([run("claude", rules), run("claude")]).before, undefined, "one maker's agents bring what their role chose each time");
  assert.deepEqual(setupOf().here, []);
});

test("the context names each thing with where it is from, and says at once what is missing", async () => {
  const store: Store = await openFixture("context", paint => paint()), session = [...store.read().rows.values()].find(r => r.kind === "session" && r.evidence.request)!;
  const draw = (...runs: ContextRun[]) => words(renderToStaticMarkup(createElement(Setup, { session, store, open: assert.fail,
    reply: { entries: [], waiting: [], cuts: [], fill: 0, runs } })));
  const text = draw(run("claude", rules, { ...notes, state: "failed", detail: "no such program" }));
  for (const word of ["CLAUDE.md", "/work/CLAUDE.md", ui("context.setup.project"), "notes", ui("context.setup.failed"), "no such program"]) assert.ok(text.includes(word), word);
  assert.ok(draw(run("claude")).includes(ui("context.setup.none")));
  assert.equal(draw(), "", "an agent that has not started has brought nothing yet");
});
