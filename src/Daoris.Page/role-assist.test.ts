// A role drafted by an agent, from the wish to the saved card, over the Store and the presses the window uses.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { adopted, ask, desk, finish, newer, openRole, proposalOf, rename, revise, standing, takeUp, withTeam, type RoleBlock } from "./src/core/role-assist.ts";
import { draftKeeper } from "./src/core/drafts.ts";
import { draftState } from "./src/core/settings.ts";
import { Store } from "./src/core/store.ts";
import { ui as labelOf } from "./src/core/translate.ts";
import { row } from "./src/gallery/row.ts";
import { providers, settings } from "./src/gallery/settings.ts";
import { components } from "./vite.config.ts";
import type { PressReply, PressRequest, Row, WindowStatus } from "./src/gen/views.ts";

const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
const accounts = row("accounts", "accounts", { providers: providers("settings") });
const ranOn = { provider: "Meadow", account: "day", model: "Summer" };
const answer = (more: object = {}) => JSON.stringify({ name: "notes", description: "Writes release notes.", instructions: "Read the changes.\nAsk before publishing.",
  delegates: ["reviewer", "publisher"], agent: "Meadow · Spring", why: "Short notes need one pair of hands.", ...more });

function memory() {
  const kept = new Map<string, string>();
  return { get length() { return kept.size; }, key: (i: number) => [...kept.keys()][i] ?? null, getItem: (key: string) => kept.get(key) ?? null,
    setItem: (key: string, value: string) => { kept.set(key, value); }, removeItem: (key: string) => { kept.delete(key); } };
}

/// The window on a host with real settings files behind it, and one conversation whose agent says what the test has it say.
async function desktop({ storage = memory(), over = {} as Record<string, (press: PressRequest) => PressReply | undefined>, scope = "machine" } = {}) {
  const home = settings("settings"), presses: PressRequest[] = [];
  let rows: Row[] = [row("settings", "settings", { acts: ["read", "write", "start"] }), accounts];
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); },
    async press => {
      if (press.verb !== "read") presses.push(press);
      const reply = over[press.verb]?.(press);
      if (reply) return reply;
      if (press.verb === "read") return { retryable: false, settings: home.read(press.payload as object) };
      if (press.verb === "write") return home.write(press.payload as object);
      return { retryable: false, ...press.verb === "start" && { session: String(8 + presses.filter(({ verb }) => verb === "start").length) } };
    }, undefined, draftKeeper(storage));
  await store.open({ place: "settings" });
  store.actions.edit("settingsSearch", { scope });
  await store.editor.visit("roles");
  let version = 1;
  const says = async (fields: Partial<Row>) => {
    const id = fields.id ?? "session/9";
    rows = [...rows.filter(each => each.id !== id), row(id, "session", { version: ++version, section: "waiting", acts: ["send", "archive"], ...fields })];
    await store.open({ place: "settings" });
  };
  return { store, storage, presses, says, view: () => store.read().settings!, sent: (verb: string) => presses.filter(press => press.verb === verb),
    propose: () => { const { rows, settings } = store.read(); const { answer, assist } = standing(store); return proposalOf(rows, settings!, answer, ranOn, assist)!; } };
}
const wished = async (window: Awaited<ReturnType<typeof desktop>>, text = "Write our release notes") => {
  window.store.actions.edit(desk, { text });
  await ask(window.store, window.view());
};
const settle = () => new Promise(done => setTimeout(done, 5));

test("a wish starts one ordinary conversation in the scope on screen, tied to no folder, and nothing is saved", async () => {
  const window = await desktop({ scope: "workspaces/garden" }), { store } = window;
  await wished(window);
  const [start, ...others] = window.sent("start"), payload = start!.payload as Record<string, string>;
  assert.deepEqual([start!.row, payload.workspace, payload.folder, others.length], ["settings", "garden", undefined, 0]);
  for (const words of ["Write our release notes", "lead: Plans the season", "Meadow · Spring"]) assert.ok(payload.text!.includes(words), words);
  assert.equal(standing(store).stage, "drafting");
  assert.equal(store.actions.draft(desk).text, "");
  assert.equal(window.sent("write").length, 0);

  // For one project it goes by that project's settings, and still leaves the project's folder alone.
  const project = await desktop({ scope: "repositories/orchard" });
  await wished(project);
  const { repository, folder } = project.sent("start")[0]!.payload as Record<string, string>;
  assert.deepEqual([repository, folder], ["orchard", undefined]);
});

test("an answer becomes a role for this place, what is not here is named, and words that are no role stay words", async () => {
  const window = await desktop(), { store } = window;
  await wished(window);
  await window.says({ question: "Here it is:\n```json\n" + answer() + "\n```" });
  assert.equal(standing(store).stage, "draft");
  const { name, block, dropped } = window.propose();
  assert.deepEqual([name, block.cast.cast, block.delegates, block.doors, dropped],
    ["notes", { provider: "Meadow", model: "Spring" }, [{ role: "reviewer" }], { split: "allow" }, ["publisher"]]);
  await window.says({ section: "earlier", detail: { key: "views.state.Replied" }, latest: answer() });
  assert.equal(standing(store).stage, "draft", "a normal reply waits for no decision");
  await window.says({ question: "Who reads these notes?" });
  assert.deepEqual([standing(store).stage, standing(store).answer], ["words", "Who reads these notes?"]);
  await window.says({ section: "earlier", acts: [] });
  assert.equal(standing(store).stage, "ended");
});

test("a draft suggests giving work only where nobody said anything of it, and what the person chose stays through a change of the draft", async () => {
  const saysOf = async (window: Awaited<ReturnType<typeof desktop>>, said: string) => {
    const row = window.view().settings.find(({ key }) => key === "defaults.doors.split")!;
    assert.ok(await window.store.editor.choose(row, said));
  };
  for (const said of ["false", '"ask"']) for (const scope of ["machine", "workspaces/garden"]) {
    const window = await desktop();
    await saysOf(window, said);
    await window.store.editor.inspect(scope);
    await wished(window);
    await window.says({ question: answer() });
    const { block } = window.propose();
    assert.deepEqual([block.delegates, block.doors], [[{ role: "reviewer" }], undefined], said + " at " + scope);
    assert.equal(withTeam(window.view(), { ...block, doors: { split: "allow" } }, ["reviewer", "lead"]).doors?.split, "allow", "a press of the person's own counts");
  }

  const window = await desktop(), { store } = window;
  await wished(window);
  await window.says({ question: answer() });
  const { block } = window.propose();
  assert.deepEqual(block.doors, { split: "allow" });
  assert.deepEqual([withTeam(window.view(), block, []).doors, withTeam(window.view(), { ...block, doors: { split: "ask" } }, []).doors], [undefined, { split: "ask" }]);
  takeUp(store, window.view(), window.propose());
  // What the suggestion went by changed while the form was open, so the save waits until the person has seen it.
  const row = window.view().settings.find(({ key }) => key === "defaults.doors.split")!, before = row.effective;
  row.effective = { file: "settings/machine.json", path: "defaults.doors.split", value: "false" };
  assert.equal(draftState({ store, view: window.view() }).reason, labelOf("settings.conflict"));
  row.effective = before;
  store.editor.edit({ text: JSON.stringify({ ...block, doors: { split: "ask" } }) });
  store.actions.edit(desk, { text: "Shorter, please" });
  await revise(store, window.view());
  store.editor.discard();
  await window.says({ question: answer({ description: "Shorter." }) });
  assert.deepEqual([window.propose().block.description, window.propose().block.doors], ["Shorter.", { split: "ask" }]);
});

test("an adopted role is one write to its own path, then its card opens and the conversation is put away", async () => {
  const window = await desktop(), { store } = window;
  await wished(window);
  await window.says({ question: answer() });
  takeUp(store, window.view(), window.propose());
  await store.editor.save();
  const [write, ...others] = window.sent("write"), payload = write!.payload as { path: string[]; kind: string };
  assert.deepEqual([payload.path, payload.kind, others.length], [["roles", "notes"], "role", 0]);
  const cast = window.view().casts.find(({ role }) => role === "notes")!;
  assert.deepEqual([cast.cast.provider, cast.cast.model], ["Meadow", "Spring"]);
  assert.ok(window.view().casts.some(({ role }) => role === "builder"));

  const done = adopted(store)!;
  assert.deepEqual([done.role, done.ready, done.ends], ["notes", true, true]);
  finish(store, done);
  await settle();
  assert.deepEqual([standing(store).stage, store.actions.draft("settingsSearch").key, window.sent("archive").length, adopted(store)!.ends], ["wish", "notes", 1, false]);
  await wished(window, "Another one");
  assert.deepEqual([standing(store).stage, adopted(store)?.ends], ["drafting", false]);
});

test("a refused save keeps the role in the editor and the conversation open", async () => {
  const window = await desktop({ over: { write: () => ({ retryable: false, refusal: { words: { key: "views.denied" }, text: "not a role" } }) } }), { store } = window;
  await wished(window);
  await window.says({ question: answer() });
  takeUp(store, window.view(), window.propose());
  await store.editor.save();
  assert.equal(adopted(store), undefined);
  assert.equal(openRole(store, window.view())?.path?.[1], "notes");
  assert.equal(standing(store).stage, "draft");
});

test("asking for a change carries what the person rewrote, and the next answer never replaces it unasked", async () => {
  const window = await desktop(), { store } = window;
  await wished(window);
  await window.says({ question: answer() });
  takeUp(store, window.view(), window.propose());
  const block = JSON.parse(openRole(store, window.view())!.text) as RoleBlock;
  store.editor.edit({ text: JSON.stringify({ ...block, instructions: "Only what users see." }) });
  rename(store, window.view(), "herald");
  store.actions.edit(desk, { text: "Make it shorter" });
  await revise(store, window.view(), window.propose());
  const { text } = window.sent("send")[0]!.payload as { text: string };
  for (const words of ["Make it shorter", "Only what users see.", "herald"]) assert.ok(text.includes(words), words);
  assert.deepEqual([standing(store).stage, store.actions.draft(desk).text], ["drafting", ""]);

  await window.says({ question: answer({ instructions: "One line." }) });
  assert.deepEqual([standing(store).stage, newer(standing(store))], ["draft", true]);
  const open = openRole(store, window.view())!;
  assert.deepEqual([open.path![1], (JSON.parse(open.text) as RoleBlock).instructions], ["herald", "Only what users see."]);
});

test("a refused start leaves the wish where it was, and a dropped draft gives it back", async () => {
  let refuse = true;
  const window = await desktop({ over: { start: () => refuse ? { retryable: false, refusal: { words: { key: "views.denied" } } } : undefined } }), { store } = window;
  await wished(window);
  assert.deepEqual([standing(store).stage, store.actions.draft(desk).text], ["wish", "Write our release notes"]);
  refuse = false;
  await ask(store, window.view());
  const { session } = standing(store).assist!;
  await window.says({ id: "session/" + session, section: "active", acts: ["stop", "archive"] });
  finish(store);
  await settle();
  assert.deepEqual([standing(store).stage, store.actions.draft(desk).text, window.sent("stop").length], ["wish", "Write our release notes", 1]);
});

test("a window opened again finds the draft its agent finished meanwhile", async () => {
  const first = await desktop();
  await wished(first);
  const again = await desktop({ storage: first.storage });
  await again.says({ question: answer() });
  assert.deepEqual([standing(again.store).stage, standing(again.store).assist?.wish, again.propose().name], ["draft", "Write our release notes", "notes"]);
});

async function load() {
  const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components,
    optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  try {
    const { RoleAssist } = await vite.ssrLoadModule("/src/organisms/role-assist.tsx"), { setLanguage, ui } = await vite.ssrLoadModule("/src/core/translate.ts");
    return { RoleAssist, setLanguage, ui };
  } finally { await vite.close(); }
}

test("the page says which model ran, only once it is known, and offers what each stage allows", async () => {
  const { RoleAssist, setLanguage, ui } = await load();
  const window = await desktop(), { store } = window, asked = { provider: "Meadow", model: "Spring" };
  const page = () => renderToStaticMarkup(createElement(RoleAssist, { store, view: window.view() }));
  const shows = (keys: string[], hides: string[] = []) => {
    for (const language of ["en", "zh-Hans"]) {
      setLanguage(language);
      const html = page();
      for (const key of keys) assert.ok(html.includes(ui(key)), language + " " + key);
      for (const key of hides) assert.ok(!html.includes(">" + ui(key) + "<"), language + " " + key);
    }
  };
  shows(["assist.role.go"], ["assist.role.adopt"]);
  await wished(window);
  const evidence = { seq: 9, resolved: asked };
  await window.says({ section: "active", acts: ["stop"], evidence });
  shows(["assist.role.drafting", "assist.role.drop"], ["assist.role.adopt", "assist.role.go"]);
  await window.says({ question: answer(), evidence });
  setLanguage("en");
  assert.ok(page().includes(ui("assist.role.unreported", { agent: "Meadow · Spring" })));
  await window.says({ question: answer(), evidence: { ...evidence, ran: ranOn } });
  assert.match(page(), /Drafted by [^<]*Summer/);
  assert.ok(page().includes(">" + ui("assist.role.adopt") + "<"));
  shows(["assist.role.adopt", "assist.role.edit", "assist.role.change"]);
  takeUp(store, window.view(), window.propose());
  shows(["settings.instructions", "save"], ["assist.role.adopt"]);
  store.editor.discard();
  await window.says({ question: "Who reads them?", evidence });
  shows(["assist.role.said", "assist.role.answer"], ["assist.role.adopt"]);
  await window.says({ section: "earlier", acts: [], evidence: { ...evidence, close: { failed: "The account ran out." } } } as unknown as Partial<Row>);
  shows(["assist.role.ended", "assist.role.retry"]);
  assert.ok(page().includes("The account ran out."));
});
