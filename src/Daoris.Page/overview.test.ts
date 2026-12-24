// What stands beside an ordinary conversation before anyone asks for it: where it works, what it was given and who it worked with, each on a line of its own.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { keepLook } from "./src/core/look.ts";
import { Store } from "./src/core/store.ts";
import { row, taskRow } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";
import type { Row, SettingsView } from "./src/gen/views.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const [{ Window }, { setLanguage, ui }] = await Promise.all(["places/window.tsx", "core/translate.ts"]
  .map(path => vite.ssrLoadModule("/src/" + path))).finally(() => vite.close()) as Record<string, any>[] as any;

const asked = (session: string, role: string, more: object = {}) => ({ seq: 1, request: { session, role, brief: "Plan the beds", folder: "D:/work/garden", place: { names: [] }, lessons: [], ...more } }) as never;
const talk = (id: string, text: string, fields: Partial<Row>) => row("session/" + id, "session", { text, who: "Meadow · Spring", section: "active", signal: "live",
  detail: { key: "views.state.Working" }, folder: "D:/work/garden", ...fields });

test("two instruction files with the same name show their own folders without opening a tooltip", async () => {
  const lead = talk("7", "Calendar", { evidence: { ...asked("7", "writer") as object, opening: {
    run: 1, cast: { provider: "orchard" }, brought: ["D:/work/NOTES.md", "NOTES.md"].map(path => ({ name: "NOTES.md", from: "project", part: "instructions", path })),
  } } as never });
  const rows = [lead, row("sessions", "list", { children: [lead.id] }), row("place/" + lead.id, "page")];
  const store = new Store(async () => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: lead.id, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: lead.id });
  const visible = renderToStaticMarkup(createElement(Window, { store })).replace(/<[^>]*>/g, " ").replace(/\s+/g, " ");
  assert.match(visible, /NOTES\.md [^·]*work.*NOTES\.md [^·]*garden/);
});

test("an ordinary conversation has its overview beside it, in single lines that lead on, and folds each group to one line", async () => {
  const lead = talk("7", "Planting calendar", { sessions: ["session/8"], groups: { role: "tender", workspace: "school", room: "seedlings" }, from: { place: "session/3", line: "line/2" } as never,
    evidence: asked("7", "tender", { files: [{ name: "beds.csv", path: "attachments/1/beds.csv", bytes: 12 }], lessons: [{ id: "a", text: "Sow late" }] }) });
  const rows = [lead, talk("8", "Frost dates", { who: "Orchard · Summer", groups: { role: "reader" }, evidence: asked("8", "reader", { parent: { session: "7" } }) }),
    talk("3", "Last year", { section: "earlier", signal: "ok", branches: [{ place: "session/7", line: "line/2" }] as never, evidence: asked("3", "tender") }),
    row("line/1", "message", { evidence: { seq: 2, fill: { live: { model: "Spring", tokens: 50_000, window: 200_000 } } } as never }),
    row("sessions", "list", { children: ["session/7", "session/3"] }), row("place/session/7", "page", { children: ["line/1"] })];
  const store = new Store(async request => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(),
    async () => { throw Error("unused"); });
  await store.open({ place: "session/7" });
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    const html = renderToStaticMarkup(createElement(Window, { store })), column = html.slice(html.indexOf("</main>"));
    const group = (id: string) => column.match(new RegExp(`<section[^>]*data-rail-section="rail/${id}".*?</section>`, "s"))?.[0] ?? "";
    for (const [id, ...words] of [["place", "garden", "D:/work", "school", "seedlings"], ["given", "beds.csv"], ["context", ui("context.setting"), "tender", "25%"], ["team", "reader", "Orchard"], ["related", "Last year"]])
      for (const word of words) assert.ok(group(id!).includes(word), `${lang}: ${id} says ${word}`);
    assert.ok(!column.includes(`data-rail-section="rail/outputs"`), "nothing was made yet, so nothing claims it was");
    assert.equal(column.match(/<button[^>]*>(?:(?!<\/button>).)*<button/s), null, "an act beside a line is no part of the line");
  }
  store.arrange({ folded: { "rail/place": true } });
  const foldedPlace = () => renderToStaticMarkup(createElement(Window, { store })).match(/data-rail-section="rail\/place".*?aria-expanded="false"(.*?)hidden=""/s)?.[1] ?? "";
  assert.match(foldedPlace(), /school \/ seedlings/, "a folded room keeps the project in sight");
  await store.open({ place: "session/3" });
  assert.match(foldedPlace(), /garden/, "a folded group still says where");
});

test("the overview and the line under the message box tell one reading of the context, and neither makes up a window", async () => {
  setLanguage("en");
  const lead = talk("7", "Planting calendar", { groups: { role: "tender" }, evidence: asked("7", "tender") });
  const drawn = async (live: object) => {
    const rows = [lead, row("line/1", "message", { evidence: { seq: 2, fill: { live: { model: "Spring", ...live } } } as never }),
      row("sessions", "list", { children: ["session/7"] }), row("place/session/7", "page", { children: ["line/1"] })];
    const store = new Store(async request => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); });
    await store.open({ place: "session/7" });
    const html = renderToStaticMarkup(createElement(Window, { store }));
    const rail = html.match(/<section[^>]*data-rail-section="rail\/context".*?<\/section>/s)![0], line = html.match(/<button[^>]*class="[^"]*du-context-gauge.*?<\/button>/s)![0];
    return { rail, line, words: [rail, line].map(part => part.replace(/<[^>]*>/g, " ")) };
  };
  for (const [tokens, says, tone] of [[50_000, "25%", "neutral"], [199_200, "99.6%", "warning"], [210_000, "105%", "danger"]] as const) {
    const { rail, words } = await drawn({ tokens, window: 200_000 });
    for (const part of words) assert.ok(part.includes(says), `${says} in ${part}`);
    assert.match(rail, new RegExp(`role="meter"[^>]*du-foundation-status-${tone}`), says);
  }
  // A provider that names no window has its count told and no share of it.
  const { rail, words } = await drawn({ tokens: 50_000 });
  for (const part of words) assert.ok(part.includes("50k") && !part.includes("%"), part);
  assert.doesNotMatch(rail, /aria-valuenow/);
});

test("the order a person gave the groups and what they put away hold after a restart, for conversations and tasks apart, and what waits for them still shows", async () => {
  const shelf = new Map<string, string>(), storage = { getItem: (name: string) => shelf.get(name) ?? null, setItem: (name: string, text: string) => { shelf.set(name, text); } };
  const lead = talk("7", "Planting calendar", { sessions: ["session/8"], groups: { role: "tender" }, evidence: asked("7", "tender") });
  const mate = (fields: Partial<Row>) => talk("8", "Frost dates", { groups: { role: "reader" }, evidence: asked("8", "reader", { parent: { session: "7" } }), ...fields });
  const work = taskRow("1", "Open day", "2026-12-01T11:52:00Z", { section: "active", signal: "live", sessions: ["session/9"] }, { brief: "Write the notice" });
  const open = async (place: string, fields: Partial<Row> = {}) => {
    const rows = [lead, mate(fields), work, talk("9", "Notice", { within: "task/1", evidence: asked("9", "writer") }), row("sessions", "list", { children: ["session/7", "task/1"] })];
    const store = new Store(async request => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); });
    keepLook(store, storage);
    await store.open({ place });
    return store;
  };
  const shown = (store: Store) => [...renderToStaticMarkup(createElement(Window, { store })).matchAll(/<section[^>]*data-rail-section="rail\/(\w+)"[^>]*>/g)]
    .flatMap(([tag, id]) => tag.includes(` hidden=""`) ? [] : id);
  const first = await open("session/7");
  assert.deepEqual(shown(first), ["place", "team", "context"]);
  first.arrange({ rails: { session: { order: ["rail/context", "rail/team", "rail/place"], hidden: ["rail/team"] } } });
  assert.deepEqual(shown(await open("session/7")), ["context", "place"]);
  assert.deepEqual(shown(await open("session/7", { signal: "you", section: "needsYou" })), ["context", "team", "place"], "a colleague that waits for the person is not kept out of sight");
  assert.deepEqual(shown(await open("task/1")), ["team", "request"], "a task keeps an order of its own");
});

// One piece of work that went from Claude on this system to Codex in the Linux beside it, as the host tells of it.
const ubuntu = "wsl:6f0c", systems = [{ id: "", name: "Windows" }, { id: ubuntu, name: "WSL: Ubuntu" }];
const claude = { provider: "claude", model: "opus-5", effort: "high", account: "home" }, codex = { provider: "codex", model: "astra", effort: "low", account: "hill" };
const accounts = (sites: object[] = systems, hill: object = { site: ubuntu }) => row("accounts", "accounts", { providers: [
  { provider: "claude", sites, accounts: [{ name: "home", enabled: true, usage: [] }] }, { provider: "codex", sites, accounts: [{ name: "hill", enabled: true, usage: [], ...hill }] },
].map(item => ({ byCode: false, ignoreCase: false, variables: [], reported: [], sharedResets: [], ...item })) as never });
const opened = (cast: object, site?: string) => ({ run: 1, cast, site });
const hand = (id: string, cast: object, fields: Partial<Row>, opening?: object, more: object = {}) => talk(id, "Bird guide", { within: "task/5", folder: "D:/daoris/copies/c" + id,
  groups: { role: "writer", repository: "guide" }, ...fields,
  evidence: { ...asked(id, "writer", { folder: "D:/daoris/copies/c" + id, lease: "c" + id, place: { names: [], repository: "guide" }, ...more }) as object, resolved: cast, opening } as never });
const over = { section: "earlier", signal: "ok" } as const, project = row("map/guide", "repository", { repository: { name: "guide", folder: "D:/Work/guide", line: "main" } });
const job = taskRow("5", "Bird guide", "2026-12-01T11:52:00Z", { section: "active", signal: "live", sessions: ["session/21", "session/22"], groups: { role: "writer", repository: "guide" } },
  { brief: "Make it fit for teachers", repository: "guide", branch: "main", folder: "D:/Work/guide", holder: "session/22" });
async function shows(place: string, rows: Row[], lines: Row[] = [], settings?: SettingsView) {
  const all = [...rows, project, ...lines, row("sessions", "list", { children: rows.flatMap(({ id }) => /^(task|session)/.test(id) ? id : []) }), row("place/" + place, "page", { children: lines.map(({ id }) => id) })];
  const store = new Store(async request => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: request.place, seq: 1, rows: all } }), paint => paint(),
    async () => { throw Error("unused"); }, async () => ({ retryable: false, settings }));
  await store.open({ place });
  const read = () => {
    const html = renderToStaticMarkup(createElement(Window, { store })), column = html.slice(html.indexOf("</main>"));
    const words = (part = "") => part.replace(/<[^>]*>/g, " ").replace(/\s+/g, " ").trim();
    return { html, dock: words(html.slice(html.indexOf("du-prompt-foot-start"), html.indexOf("du-prompt-foot-end"))),
      group: (id: string) => words(column.match(new RegExp(`<section[^>]*data-rail-section="rail/${id}".*?</section>`, "s"))?.[0]) };
  };
  return { store, read, ...read() };
}

test("the environment is that of the conversation on screen: its project, its system and its model, after a hand-over too", async () => {
  setLanguage("en");
  const rows = [accounts(), job, hand("21", claude, over), hand("22", codex, {}, opened(codex, ubuntu))];
  const now = await shows("session/22", rows), place = now.group("place");
  for (const word of ["guide", ui("rail.copy"), "main", "WSL: Ubuntu", "hill", "astra", "codex"]) assert.ok(place.includes(word), word + " in " + place);
  assert.doesNotMatch(place, /c22|Windows|opus/, "neither the number of the copy nor anything of the agent before");
  assert.match(now.dock, /guide.*main.*WSL: Ubuntu/, "the line under the words says it too");
  const before = await shows("session/21", rows, [row("line/1", "run", { evidence: { seq: 2, opening: opened(claude) } as never })]);
  for (const word of ["guide", "Windows", "opus-5"]) assert.ok(before.group("place").includes(word), word);
  assert.doesNotMatch(before.group("place") + before.dock, /WSL|astra/);
});

test("without a record of a run the account says where the next one goes, and a conversation that is over claims no system", async () => {
  setLanguage("en");
  const waits = await shows("session/22", [accounts(), job, hand("22", codex, {})]);
  assert.match(waits.group("place"), /WSL: Ubuntu/);
  assert.ok(waits.group("place").includes(ui("rail.system.set", { account: "hill" })), "and says that it is the account's setting");
  const ended = await shows("session/22", [accounts(), job, hand("22", codex, { ...over, acts: [] })]);
  assert.match(ended.group("place"), /astra/);
  assert.doesNotMatch(ended.group("place") + ended.dock, /WSL|Windows/);
  const previous = hand("22", codex, { ...over, acts: [] });
  previous.evidence = { ...previous.evidence, lastSite: ubuntu };
  const recorded = await shows("session/22", [accounts(systems, {}), job, previous]);
  assert.match(recorded.group("place"), /WSL: Ubuntu/);
  const moved = await shows("session/22", [accounts(systems, {}), job, hand("22", codex, {}, opened(codex, ubuntu))]);
  assert.ok(moved.group("place").includes(ui("rail.system.next", { account: "hill", system: "Windows" })), "an account that was moved meanwhile says where it goes on");
});

test("a task says which systems its agents are on and who is where", async () => {
  setLanguage("en");
  const rows = [accounts(), job, hand("21", claude, { groups: { role: "reader", repository: "guide" } }, opened(claude)), hand("22", codex, {}, opened(codex, ubuntu))];
  const { group } = await shows("task/5", rows);
  assert.match(group("place"), /guide D:\/Work .*main/);
  assert.match(group("place"), /WSL: Ubuntu writer/);
  assert.match(group("place"), /Windows reader/);
  for (const said of [/reader Windows/, /writer .*WSL: Ubuntu/]) assert.match(group("team"), said);
});

test("with one system on the computer nothing but the environment names it", async () => {
  const rows = [accounts([], {}), job, hand("21", claude, {}, opened(claude)), hand("22", codex, {}, opened(codex))];
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    const { group, dock } = await shows("session/22", rows), here = ui("accounts.here");
    assert.ok(group("place").includes(here), group("place"));
    assert.ok(![dock, group("team")].some(part => part.includes(here)));
  }
});

test("the details of the environment stay open from one conversation to the next, with the whole path of each", async () => {
  setLanguage("en");
  const rows = [accounts(), job, hand("21", claude, {}, opened(claude), { readOnly: true }), hand("22", codex, {}, opened(codex, ubuntu))], { store, read, group } = await shows("session/22", rows);
  assert.doesNotMatch(group("place"), /copies/);
  store.arrange({ folded: { "rail/place/details": false } });
  assert.match(read().group("place"), /D:\/daoris\/copies\/c22/);
  assert.ok(read().group("place").includes(ui("where.copy", { folder: "D:/Work/guide", branch: "main" })));
  await store.open({ place: "session/21" });
  assert.match(read().group("place"), /D:\/daoris\/copies\/c21/);
  assert.ok(read().group("place").includes(ui("rail.readOnly")) && !read().group("place").includes("joins main"), "a reader changes nothing");
});

test("before work begins the line under the words says when its agent runs on another system", async () => {
  setLanguage("en");
  const settings = { casts: [{ role: "writer", cast: codex, next: [] }, { role: "reader", cast: claude, next: [codex] }], settings: [], scopes: [], general: {}, companions: [], regulars: [] };
  const { store, read } = await shows("home", [accounts(), row("settings", "settings")], [], settings as unknown as SettingsView), said = ui("where.system", { system: "WSL: Ubuntu" });
  await store.roles.ask({});
  const note = (role?: string) => {
    store.actions.edit("home", { direct: !!role, role });
    return read().html.replace(/<[^>]*>/g, " ");
  };
  assert.ok(note("writer").includes(said));
  assert.ok(!note("reader").includes(said), "one that runs here needs no word about it");
  assert.ok(!note().includes(said), "and for a team nobody has been chosen yet");
});
