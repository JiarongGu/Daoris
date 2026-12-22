import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, rmSync } from "node:fs";
import { join } from "node:path";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { configureBridge, IpcErrorCodes, ShenoraError } from "@shenora/react";
import { connect } from "./src/core/host.ts";
import { Store } from "./src/core/store.ts";
import * as navigation from "./src/core/navigation.ts";
import { castDraft, change, recast } from "./src/core/settings.ts";
import { setLanguage as searchLanguage } from "./src/core/translate.ts";
import { Actions } from "./src/core/press.ts";
import { steering, typedRepository } from "./src/core/tasks.ts";
import { attach } from "./src/core/materials.ts";
import { fixture, openFixture, row } from "./src/gallery/rows.ts";
import type { OpenRequest, PressReply, PressRequest, RoleCast, Row, WindowStatus } from "./src/gen/views.ts";

// Vite replaces the optimised dependencies as a set. A parallel gallery must never serve this server's set.
const scratch = join(import.meta.dirname, "../../_fixtures");
mkdirSync(scratch, { recursive: true });
async function loadWindow() {
  const cacheDir = mkdtempSync(join(scratch, "window-vite-"));
  try {
    const vite = await createServer({ cacheDir, server: { middlewareMode: true, hmr: false, watch: null }, root: import.meta.dirname });
    try {
      const { Window } = await vite.ssrLoadModule("/src/places/window.tsx");
      const { Casting } = await vite.ssrLoadModule("/src/molecules/casting.tsx");
      const { Diff } = await vite.ssrLoadModule("/src/atoms/diff.tsx");
      const { setLanguage, ui } = await vite.ssrLoadModule("/src/core/translate.ts");
      const { AccountDraft } = await vite.ssrLoadModule("/src/organisms/accounts.tsx");
      return { Window, Casting, Diff, AccountDraft, setLanguage, ui };
    } finally { await vite.close(); }
  } finally { rmSync(cacheDir, { recursive: true, force: true, maxRetries: 5 }); }
}
const { Window, Casting, Diff, AccountDraft, setLanguage, ui } = await loadWindow();
const at = "2026-12-01T04:12:00Z";
const gallery = (state: string) => openFixture(state, paint => paint());
const id = "session/7", page = "place/" + id;
const session = row(id, "session", {
  text: "Keep {brief} 原样", latest: "Latest words", section: "active", detail: { key: "views.state.Working" }, folder: "/work/garden",
  evidence: { seq: 7, request: { session: "7", role: "tender", brief: "Keep {brief} 原样", folder: "/work/garden", place: { names: [] } },
    resolved: { provider: "orchard", model: "apple" } },
});
const list = row("sessions", "list", { children: [id] });
const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [
  { seq: 8, version: 9, kind: "act.pick@1", action: { key: "views.action", args: { name: "pick" } }, subject: "7", doors: ["basket"], choices: [{ key: "refuse" }], deadline: at, deliversRefusalReason: false },
] };
const context = async () => ({ entries: [], waiting: [], fill: 0 });

async function snapshot(place: string, rows: Row[], invoke?: ConstructorParameters<typeof Store>[3], initial = status) {
  const store = new Store(async request => ({ status: initial, snapshot: { place: request.place, seq: 1, rows } }),
    paint => paint(), context, invoke);
  await store.open({ place });
  return store;
}

test("a native panel follows changes and withdrawal without leaving Home", async () => {
  const panel = row("panel/gallery", "panel", { version: 2, panel: { title: "Field report", text: "# Cherry", file: "notes.md" } });
  const store = await snapshot("home", [list, session, row("place/home", "page"), row("panels","panels", { children: [panel.id] }), panel]);
  const html = () => renderToStaticMarkup(createElement(Window, { store }));
  assert.match(html(), /Field report.*<h3>Cherry<\/h3>/s);
  store.receive({ stream: 1, change: { seq: 2, upsert: [{ ...panel, version: 3,
    panel: { title: "Field report", text: "Apricot" } }], remove: [] } });
  assert.match(html(), /Apricot/);
  assert.doesNotMatch(html(), /Cherry/);
  store.receive({ stream: 1, change: { seq: 3, upsert: [], remove: [{ id: panel.id, version: 4 }] } });
  assert.doesNotMatch(html(), /Field report/);
});

test("back and forward follow opened places, survive refresh and retry, and fork only on a new visit", async () => {
  let refused = false;
  const store = new Store(async request => refused ? { status } : {
    status, snapshot: { place: request.place === "workspace" ? "session/7" : request.place, seq: 1, rows: [] }
  }, paint => paint(), context);
  await store.open({ place: "workspace" });
  assert.equal(store.canTravel(-1), false);
  await store.open({ place: "session/9" });
  await store.retry();
  await store.more();
  refused = true;
  assert.equal(await store.travel(-1), false);
  assert.equal(store.read().place, "session/9");
  assert.equal(store.canTravel(1), false);
  refused = false;
  await store.retry();
  assert.equal(store.read().place, "session/7");
  assert.equal(store.canTravel(-1), false);
  await store.travel(1);
  assert.equal(store.read().place, "session/9");
  await store.travel(-1);
  await store.open({ place: "settings" });
  assert.equal(store.canTravel(1), false);
  await store.travel(-1);
  assert.equal(store.read().place, "session/7");
});

test("a final newline adds no selectable diff line", () => {
  const count = (text: string) => renderToStaticMarkup(createElement(Diff, { text, send() {} })).match(/type="checkbox"/g)?.length;
  assert.equal(count("+one\n \n-two\n"), count("+one\n \n-two"));
});

test("a stale view and a changed artifact list tell the reader what to refresh in either language", () => {
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    assert.match(ui("views.stale"), lang === "en" ? /view/i : /视图/);
    assert.match(ui("inspect.staleIndex"), lang === "en" ? /artifact list/i : /产物列表/);
  }
  setLanguage("en");
});

test("the session keeps one pane through visits and sending a selection preserves the draft", async () => {
  const sent: PressRequest[] = [];
  const store = await snapshot(id, [session, list], async press => { sent.push(press); return { retryable: false }; });
  store.actions.edit(id, { text: "unfinished" });
  store.choosePane({ tab: "file", path: "a.md" });
  store.choosePane({ tab: "changes", path: "a.md" });
  const markup = () => renderToStaticMarkup(createElement(Window, { store }));
  assert.equal(markup().match(/role="tabpanel"/g)?.length, 1);
  await store.open({ place: "home" });
  assert.equal(store.pane(), undefined);
  await store.open({ place: id });
  assert.equal(store.pane()?.tab, "changes");
  await store.actions.sendLines(session, "a.md", "+changed");
  assert.deepEqual(sent.at(-1)?.payload, { text: "a.md\n+changed" });
  assert.equal(store.actions.draft(id).text, "unfinished");
});

test("a session's list entry is named by its title alone, its preview and state stay apart from that name", async () => {
  const preview = "Composed material the agent was given\nwith every line of it";
  const titled = { ...session, text: "Plant the beds (#4)", latest: preview };
  const store = await snapshot("home", [titled, list], async () => ({ retryable: false }));
  const markup = renderToStaticMarkup(createElement(Window, { store }));
  const entry = markup.match(/<button[^>]*aria-label="Plant the beds \(#4\)"[^>]*>/)?.[0];
  assert.ok(entry, "the entry's accessible name is the title");
  assert.ok(markup.includes(">tender · orchard · apple"), "long folders must not hide who worked on the task");
  assert.match(entry, /aria-description="[^"]*tender · orchard · apple/, "the reader and writer can share a title");
  assert.ok(!entry.includes("Composed material"), "the preview is not part of the entry's name or tooltip");
  assert.ok(markup.includes(preview.split("\n")[0]), "the preview is still shown");
});

test("the opening carries the request to start or just records the work for later", async () => {
  const calls: PressRequest[] = [];
  const { actions, tasks } = new Store(assert.fail, f => f(), context, async request => {
    calls.push(request);
    return { retryable: false, taskId: "42" };
  });
  const draft = { branch: "next", folder: "/work", repository: "garden", title: "Label", text: "  {原文}\n" };
  actions.edit("home", draft);
  actions.edit("board", { text: "different task" });
  await tasks.open(4, true);
  assert.deepEqual(actions.draft("board"), { text: "", key: "task/42" });
  actions.edit("home", { ...draft, role: "editor" });
  await tasks.open(5, false);
  const words = { title: draft.title, brief: draft.text, repository: "garden" };
  assert.deepEqual(calls.map(c => [c.row, c.verb, JSON.parse(JSON.stringify(c.payload))]), [
    ["home", "open", { ...words, start: true }], ["home", "open", { ...words, role: "editor" }],
  ]);
});

test("a task's form shows no folder row, and a stale destination in the draft is replaced by the registration's", async () => {
  const home = row("place/home", "home", { children: ["map/garden"] });
  const garden = row("map/garden", "map", { repository: { name: "garden", folder: "/work/garden", line: "trunk", workspace: "w" } });
  const store = await snapshot("home", [home, garden], async () => ({ retryable: false }));
  store.actions.edit("home", { task: false, repository: "garden", folder: "/stale", branch: "old" });
  store.actions.edit("home", { task: true, folder: "/stale", branch: "old" });
  const markup = renderToStaticMarkup(createElement(Window, { store }));
  assert.match(markup, new RegExp(ui("tasks.title")));
  assert.doesNotMatch(markup, new RegExp(ui("folder") + "</"));
  assert.doesNotMatch(markup, /\/stale/);
});

test("the person's words alone open plain work: nothing left empty is sent and no claim follows", async () => {
  const sent: { verb: string; payload: unknown }[] = [];
  const home = row("place/home", "home");
  const store = await snapshot("home", [home], async request => {
    sent.push({ verb: request.verb, payload: request.payload });
    return { retryable: false, taskId: "42" };
  });
  store.actions.edit("home", { task: true, title: " ", role: "", repository: "", text: "帮我写读书会通知" });
  const markup = renderToStaticMarkup(createElement(Window, { store }));
  assert.ok(markup.includes(ui("brief")) && markup.includes(ui("tasks.openStaff")));
  assert.ok(!markup.includes(ui("tasks.inherits")), "ordinary requests have no branch requirements");
  assert.ok(!markup.includes(">" + ui("press.open") + "<"), "the two buttons would do the same thing");
  assert.ok(markup.indexOf(ui("brief")) < markup.indexOf(ui("tasks.title")));
  await store.tasks.open(1, true);
  assert.deepEqual(sent.map(s => s.verb), ["open"]);
  assert.deepEqual(JSON.parse(JSON.stringify(sent[0].payload)), { brief: "帮我写读书会通知" });
});

const file = (name: string, body: string | Uint8Array) => new File([body], name);

test("a conversation waits for files, sends them once and keeps later edits", async () => {
  const sent: PressRequest[] = [];
  const store = await snapshot(id, [{ ...session, acts: ["send"] }, row("place/" + id, "page")],
    async request => { sent.push(request); return { retryable: false }; });
  const { actions } = store;
  actions.edit(id, { text: "Use the table" });
  const picking = attach(actions, id, [file("table.csv", "1,中\r\n")]);
  await actions.run(id, 7, "send");
  assert.equal(sent.length, 0);
  await picking;
  assert.match(await render(store, "en"), /table\.csv/);
  await actions.run(id, 7, "send");
  assert.deepEqual((sent[0]!.payload as { materials: unknown }).materials, [{ name: "table.csv", text: "1,中\r\n" }]);
  assert.equal(actions.draft(id).materials, undefined);
  actions.edit(id, { text: "Next" });
  await attach(actions, id, [file("next.txt", "later")]);
  await actions.sendLines(session, "notes", "separate");
  assert.equal(actions.draft(id).materials?.[0]?.name, "next.txt");
});

test("picked files join the opening by name, an unreadable one is named instead of dropped, and only the unchanged draft is cleared", async () => {
  const sent: unknown[] = [], replies: PromiseWithResolvers<PressReply>[] = [];
  const store = await snapshot("home", [row("place/home", "home")],
    async request => { sent.push(JSON.parse(JSON.stringify(request.payload))); const reply = Promise.withResolvers<PressReply>(); replies.push(reply); return reply.promise; });
  const { actions } = store;
  actions.edit("home", { task: true, text: "Write the bulletin" });
  await attach(actions, "home", [file("tide.csv", "day,high\n1,2.1\n"), file("note.txt", ""), file("bad.bin", new Uint8Array([0xff, 0xfe, 0x00]))]);
  const markup = await render(store, "en");
  for (const words of ["tide.csv", "note.txt", ui("materials.empty"), ui("materials.unreadable", { names: "bad.bin" })])
    assert.ok(markup.includes(words), words);
  const old = file("tide.csv", "old");
  const pending = Promise.withResolvers<ArrayBuffer>();
  old.arrayBuffer = () => pending.promise;
  const earlier = attach(actions, "home", [old]);
  await attach(actions, "home", [file("tide.csv", "day,high\n1,2.3\n")]);
  pending.resolve(new TextEncoder().encode("old").buffer);
  await earlier;
  assert.deepEqual(actions.draft("home").materials, [{ name: "tide.csv", text: "day,high\n1,2.3\n" }, { name: "note.txt", text: "" }]);
  assert.ok(!(await render(store, "en")).includes("bad.bin"), "a later pick reports only its own failures");
  const first = store.tasks.open(1, true);
  replies[0].resolve({ retryable: false, taskId: "7" });
  await first;
  assert.deepEqual(sent[0], { brief: "Write the bulletin", materials: [{ name: "tide.csv", text: "day,high\n1,2.3\n" }, { name: "note.txt", text: "" }] });
  assert.equal(actions.draft("home").materials, undefined);
  await attach(actions, "home", [file("tide.csv", "x")]);
  actions.edit("home", { text: "Second" });
  const second = store.tasks.open(2, true);
  await attach(actions, "home", [file("late.txt", "y")]);
  replies[1].resolve({ retryable: false, taskId: "8" });
  await second;
  assert.deepEqual(actions.draft("home").materials?.map(m => m.name), ["tide.csv", "late.txt"]);
});

test("the board and quick search find the same prior work by its evidence and project", async () => {
  const card = (id: string, workspace: string, text: string) => row(id, "task", {
    text: "Exhibit card", task: { workspace, repository: "", role: "editor", revision: 2,
      brief: "Prepare admission", notes: [{ author: { key: "views.entry.console" }, text: "Use the corrected copy" }],
      lessons: [], materials: [{ name: "programme.txt", text: "White Camellia", revision: 1 }],
      result: { text, writer: "5", changes: 1, reading: false } },
  });
  const rows = [row("sessions", "list"), row("place/home", "page"), row("board", "board", { children: ["task/1", "task/2"] }),
    card("task/1", "north", "JR-471"), card("task/2", "south", "JR-740")];
  const store = await snapshot("home", rows);
  for (const text of ["jr-471", "north corrected", "admission north", "camellia north", "north programme.txt"]) {
    store.actions.edit("board", { text });
    const html = await render(store, "en");
    assert.ok(html.includes("JR-471") && !html.includes("JR-740"), text);
    const links = navigation.find(store.read(), text).links;
    assert.deepEqual(links.filter(l => l.target?.startsWith("task/")).map(l => l.target), ["task/1"], text);
  }
});

test("a redirect names the current material it replaces and carries its words with the new text", async () => {
  const materials = [{ name: "tide.csv", text: "day,high\n1,2.1\n", revision: 2 }, { name: "note.txt", text: "Moon", revision: 1 }];
  const task = { repository: "", role: "editor", brief: "Bulletin", notes: [], lessons: [], revision: 3, materials,
    result: { text: "High tide 2.1 m", writer: "5", changes: 0, reading: false } };
  const rows = [row("sessions", "list"), row("place/home", "page"), row("board", "board", { children: ["task/1"] }),
    row("task/1", "task", { text: "Tide bulletin", task, acts: ["redirect"] })];
  const store = await snapshot("home", rows);
  store.actions.edit("task/1", { kind: "redirect", tree: 3, text: "Use the new table" });
  await attach(store.actions, "task/1", [file("tide.csv", "day,high\n1,2.4\n")]);
  const markup = renderToStaticMarkup(createElement(Window, { store }));
  assert.ok(markup.includes(ui("materials.replaces", { number: "2" })));
  for (const words of ["Moon", ui("materials.revision", { number: "1" })]) assert.ok(markup.includes(words), words);
  assert.ok(markup.includes(`download="Tide bulletin.txt"`) && markup.includes("data:text/plain;charset=utf-8," + encodeURIComponent("High tide 2.1 m")));
  assert.deepEqual(JSON.parse(JSON.stringify(steering("redirect", store.actions.draft("task/1")))),
    { text: "Use the new table", materials: [{ name: "tide.csv", text: "day,high\n1,2.4\n" }] });
});

for (const manual of ["absent", "pending", "answered"]) test("late Open on returning Home with a manual claim " + manual, async () => {
  const opened = Promise.withResolvers<PressReply>(), claimed = Promise.withResolvers<PressReply>();
  const places: string[] = [], claims: string[] = [];
  const store = new Store(async ({ place }) => {
    places.push(place);
    return { status, snapshot: { place, seq: 1, rows: [] } };
  }, f => f(), context, request => {
    if (request.verb === "open") return opened.promise;
    claims.push(request.row);
    return claimed.promise;
  });
  await store.open({ place: "home" });
  store.actions.edit("home", { task: true, repository: "lib" });
  const opening = store.tasks.open(1, true);
  await store.open({ place: "settings" });
  await store.open({ place: "home" });
  if (manual !== "absent") void store.tasks.run("task/42", 2, "claim", {});
  const answer = () => claimed.resolve({ retryable: false, session: "7" });
  if (manual === "answered") answer();
  opened.resolve({ retryable: false, taskId: "42" });
  await opening;
  if (manual !== "answered") answer();
  await claimed.promise;
  store.receive({ stream: 1, change: { seq: 2, remove: [], upsert: [session] } });
  assert.deepEqual(claims, manual === "absent" ? [] : ["task/42"]);
  assert.equal(store.actions.operation("task/42", "claim")?.reply?.session, manual === "absent" ? undefined : "7");
  assert.equal(places.at(-1), manual === "absent" ? "home" : id);
});

test("history reopens the bookmarked page and retries its empty continuation with the same key until refresh", async () => {
  const calls: PressRequest[] = [];
  const { actions, tasks } = new Store(assert.fail, f => f(), context, async request => {
    calls.push(request);
    if (calls.length === 2) throw Error("lost");
    return { retryable: false, history: { start: request.payload.cursor ?? "fresh", entries: [], cursor: "next" } };
  });
  const task = row("task/a", "task", { task: { repository: "garden", revision: 14,
    bookmark: { revision: 9, start: "middle", previous: "start", limit: 2 } } });
  await tasks.readRecord(task);
  await tasks.readRecord(task, "continue");
  assert.equal(tasks.history(task.id)?.start, "middle");
  await actions.retry(calls[1].operationId);
  assert.notEqual(calls[0].operationId, calls[1].operationId);
  assert.deepEqual(calls[1], calls[2]);
  assert.equal(tasks.history(task.id)?.start, "next");
  await tasks.readRecord(task, "refresh");
  assert.deepEqual(calls.map(c => [c.version, c.payload.cursor, c.payload.limit]),
    [[9, "middle", 2], [9, "next", 2], [9, "next", 2], [14, undefined, undefined]]);
});

test("a failed requirements preview keeps its recovery controls while a different line gets its own preview", async () => {
  const calls: PressRequest[] = [];
  const store = await snapshot("home", [row("place/home", "page")],
    async request => {
      calls.push(request);
      return calls.length === 1 ? { retryable: true, refusal: { words: { key: "views.unavailable" } } }
        : { retryable: false, inherited: { head: request.payload.branch + "-tip", checks: [] } };
    });
  setLanguage("en");
  const preview = async (branch: string) => {
    const destination = { repository: "garden", folder: "/work", branch };
    store.actions.edit("home", { ...destination, task: true });
    await store.tasks.requirements("home", destination).preview();
  };
  const render = () => renderToStaticMarkup(createElement(Window, { store }));
  await preview("previous");
  store.actions.edit("home", { branch: "current" });
  const changed = render();
  assert.ok(changed.includes(ui("retry")) && changed.includes(ui("discard")) && changed.includes("previous"));
  assert.doesNotMatch(changed, /<button[^>]*disabled[^>]*>Preview requirements/);
  await preview("current");
  assert.ok(render().includes("current-tip") && render().includes(ui("retry")));
  await store.actions.retry(calls[0].operationId);
  assert.deepEqual(calls[2], calls[0]);
  assert.ok(render().includes("current-tip") && !render().includes("previous-tip"));
});

test("a superseded read cannot change the window and General applies before the next frame", async t => {
  const previous = Promise.withResolvers<void>();
  const root = { dataset: {}, lang: "en" };
  const bridge = configureBridge({ fallback: async r => {
    if (r.type === "OPEN") return { status };
    const { scope } = r.payload.payload;
    const fresh = scope === "machine";
    if (!fresh) await previous.promise;
    return { retryable: false, settings: { selected: { id: scope }, general: fresh
      ? { language: "zh-Hans", theme: "dark", layout: "wide", notifications: false }
      : { language: "en", theme: "light", layout: "reading", notifications: true } } };
  } });
  globalThis.document = { documentElement: root };
  globalThis.requestAnimationFrame = () => 0;
  t.after(() => { bridge.dispose(); delete globalThis.requestAnimationFrame; delete globalThis.document; searchLanguage("en"); });
  const store = await connect();
  const first = store.editor.inspect("rooms/garden");
  await store.editor.inspect("machine");
  previous.resolve();
  await first;
  assert.equal(root.lang, "zh-Hans");
  assert.equal(root.dataset.layout, "wide");
  assert.equal(root.dataset.theme, "dark");
  assert.equal(store.read().settings?.selected.id, "machine");
});

test("settings search and the palette show the same inherited and modified words in both languages", async t => {
  const store = await gallery("settings");
  await store.editor.inspect("workspaces/garden");
  assert.ok(!navigation.find(store.read(), "Save settings").links.some(l => l.target === "write"));
  t.after(() => searchLanguage("en"));
  for (const [language, words] of [["en", "Modified"], ["zh-Hans", "已修改"]]) {
    searchLanguage(language);
    const markup = await render(store, language);
    const term = words + " instructions";
    assert.ok(markup.includes(words));
    assert.match(markup, /春天/);
    const found = navigation.find(store.read(), term).links;
    assert.equal(found.length, 1);
    assert.equal(found[0].place, "settings");
    assert.ok(markup.includes(found[0].title));
    assert.ok(navigation.find(store.read(), "machine.json autumn").links.some(l => l.target === found[0].target));
  }
});

test("a refused switch leaves both the visible scope and its workspace as the next save's refresh target", async () => {
  const gallery = fixture("settings", f => f());
  await gallery.editor.inspect("repositories/orchard", "garden");
  const visible = gallery.read().settings!;
  const target = { scope: "repositories/orchard", workspace: "garden" };
  const reads = [];
  const store = new Store(async () => ({ status, snapshot: { place: "settings", seq: 1, rows: [] } }),
    f => f(), context, async ({ verb, payload }) => {
      if (verb === "read") {
        reads.push(payload);
        if (payload.scope === target.scope) return { retryable: false, settings: visible };
      }
      return { retryable: false, refusal: { words: { key: "views.denied" }, text: "invalid a/b" } };
    });
  await store.open({ place: "settings" });
  await store.editor.inspect(target.scope, target.workspace);
  assert.match(renderToStaticMarkup(createElement(Window, { store })), /<option value="field">field<\/option>/);
  await store.editor.inspect({ scopeKind: "workspace", name: "a/b" });
  store.actions.reconcile(new Map());
  assert.equal(store.read().settings, visible);
  assert.match(await render(store, "en"), /invalid a\/b/);
  await store.editor.save();
  assert.deepEqual(reads.at(-1), target);
});

test("Permissions keeps the verdict beside its source and shows each recorded grant ending in both languages", async () => {
  const store = await gallery("settings-permissions");
  for (const [language, verdict, revoked] of [["en", "Deny", "Revoked"], ["zh-Hans", "拒绝", "已撤销"]]) {
    store.actions.edit("settingsSearch", { key: "" });
    const rules = await render(store, language);
    assert.ok(rules.includes(verdict) && rules.includes("/work/limits.json"));
    assert.match(rules, /act\.publish@1.*act\.pub\*/s);
    store.actions.edit("settingsSearch", { key: "history" });
    const history = await render(store, language);
    assert.ok(history.includes(revoked) && history.includes("#52") && history.includes("builder"));
  }
});

test("permission history keeps ending order across out-of-order arrivals and a late update", async () => {
  const store = await gallery("settings-history");
  const receipt = (card: number, ending: number, version = ending) => row("receipt/" + card, "receipt", {
    version, evidence: { seq: ending }, receipt: { card: { ...status.asks[0], seq: card },
      outcome: { key: "views.allowedOnce" }, revocations: [], retained: [] },
  });
  store.receive({ stream: 1, change: { seq: 2, remove: [], upsert: [receipt(61, 71), receipt(62, 73), receipt(63, 72)] } });
  store.receive({ stream: 1, change: { seq: 3, remove: [], upsert: [receipt(61, 71, 74)] } });
  assert.match(await render(store, "en"), /#62.*#63.*#61/s);
});

test("a grant still effective for another session shows that session and the reason", async () => {
  const store = await gallery("settings-history");
  const receipt = [...store.read().rows.values()].find(r => r.receipt)!.receipt!;
  receipt.revocations = [];
  receipt.retained = [{ door: "all", session: "other", reason: "switch blocked" }];
  for (const [language, label] of [["en", "Still effective"], ["zh-Hans", "仍然生效"]]) {
    const html = await render(store, language);
    assert.ok(html.includes(label) && html.includes("other") && html.includes("switch blocked"));
  }
});

test("history search uses the action as displayed in the current language", async () => {
  const store = await gallery("settings-history");
  const receipt = [...store.read().rows.values()].find(r => r.receipt)!.receipt!;
  for (const [language, key, text] of [["en", "door.ask", "Ask a question"], ["zh-Hans", "door.helper", "启动助手"]]) {
    receipt.card.action = { key };
    store.actions.edit("settingsSearch", { kind: "permissions", key: "history", text });
    assert.ok((await render(store, language)).includes("#52"), text);
    store.actions.edit("settingsSearch", { text: text + " missing" });
    assert.ok(!(await render(store, language)).includes("#52"));
  }
});

test("the gallery gives the saved builder verdict only to the full scripted cast", async () => {
  const store = fixture("settings-roles", f => f());
  await store.editor.inspect("machine");
  const saved = store.read().settings!.casts.find(c => c.role === "builder")!;
  const casting = (value: RoleCast) => store.editor.casting(1, "machine", undefined, value);
  assert.ok((await casting(saved))?.every(v => v.canSave));
  assert.equal(await casting({ ...saved, cast: { ...saved.cast, model: undefined } }), undefined);
  assert.equal(await casting({ ...saved, next: [saved.next[0], { ...saved.next[1], account: "night" }] }), undefined);
});

test("choosing another driver for a cast entry keeps none of the earlier driver's account, model or effort", () => {
  const entry = { provider: "Meadow", account: "day", model: "Summer", effort: "high" };
  assert.deepEqual(recast(entry, { provider: "Grove" }), { provider: "Grove" });
  assert.deepEqual(recast(entry, { model: "Spring" }), { ...entry, model: "Spring" });
});

test("Account edits show a driver's own variables in the system's spelling", () => {
  const text = JSON.stringify([{ name: "day", env: { Profile: "other", PROFILE: "right", PATH: "unrelated", Route: "alias", ROUTE: "shadowed" } }]);
  const form = (ignoreCase: boolean) => renderToStaticMarkup(createElement(AccountDraft, {
    provider: { variables: [ignoreCase ? "ROUTE" : "PROFILE"], ignoreCase }, text, edit: assert.fail,
  }));
  assert.match(form(false), /value="right"/);
  assert.doesNotMatch(form(false), /value="other"|value="unrelated"/);
  assert.match(form(true), /value="alias"/);
});

test("Accounts draws every driver the row carries, each by what its driver can do", async () => {
  const store = await gallery("settings-accounts");
  const providers = store.read().rows.get("accounts")!.providers!;
  assert.ok(providers.length > 2, "the example assumes no number of drivers");
  setLanguage("en");
  const html = renderToStaticMarkup(createElement(Window, { store }));
  for (const { provider } of providers) assert.ok(html.includes(`>${provider}</h`), provider);
  assert.equal(html.split(ui("accounts.noDriver")).length - 1, providers.filter(p => p.problem).length);
  assert.equal(html.split(ui("accounts.noSignIn")).length - 1, providers.flatMap(p => p.accounts).filter(a => a.phase === "noSignIn").length);
});

test("a signed-out account and a missing model are both explained in the cast editor", () => {
  const store = fixture("settings-roles", f => f());
  const value = { cast: { provider: "Meadow", account: "day" }, next: [] };
  const verdicts = [{ problem: "accounts.signedOut", saveProblem: "roles.resolve", canSave: false, discovered: false, models: [] }];
  for (const language of ["en", "zh-Hans"]) {
    setLanguage(language);
    const html = renderToStaticMarkup(createElement(Casting, { store, value, verdicts, edit: assert.fail }));
    assert.ok(html.includes(ui("accounts.signedOut")));
    assert.ok(html.includes(ui("roles.resolve")));
  }
});

test("All, Roles and Edit file keep the revision they started with when only the inherited declaration changes", async () => {
  const store = fixture("settings-permissions", f => f());
  await store.open({ place: "settings" });
  await store.editor.inspect("workspaces/garden", undefined, { permissionRole: "builder" });
  const view = store.read().settings!;
  const cell = view.settings.find(r => r.key === "roles.builder.doors.publish")!;
  const role = view.casts.find(c => c.role === "builder")!;
  assert.ok(cell.path);
  setLanguage("en");
  const markup = () => renderToStaticMarkup(createElement(Window, { store }));
  for (const kind of ["", "roles", "permissions"]) {
    store.actions.edit("settingsSearch", { kind });
    view.revision = "exact";
    view.excluded = [{ file: view.selected.file, path: "plugins.garden.rules", value: '{"act.pick@1":false}' }];
    const draft = kind === "roles" ? castDraft(view, role) : change(view, kind === "permissions" ? undefined : cell);
    store.editor.edit(draft);
    assert.equal(draft.revision, "exact");
    const editing = markup();
    if (kind === "roles") assert.match(editing, /role="group"[^>]*aria-label="Primary"/);
    else assert.match(editing, /<textarea/);
    if (!draft.path) assert.ok(editing.includes("plugins.garden.rules") && editing.includes("act.pick@1") && editing.includes(view.selected.file));
    view.revision = "wildcard";
    const stale = markup();
    assert.match(stale, /Discard this draft/);
    assert.match(stale, /<button[^>]*disabled[^>]*>Save<\/button>/);
    store.editor.discard();
  }
});

test("a conflict shows exact disk text without a rounded version of the value", async () => {
  const store = await gallery("settings");
  store.read().settings!.text = '{"doors":{"post": 9007199254740993}}';
  store.editor.edit({ scope: "machine", path: ["doors", "post"], replaces: "old", text: "{}" });
  const html = await render(store, "en");
  assert.match(html, /post&quot;: 9007199254740993/);
  assert.doesNotMatch(html, /9007199254740992/);
});

test("a watch refresh and a stale write keep the draft on its original hash and expose the newer text", async () => {
  let hash = "old";
  const gallery = fixture("settings", f => f());
  await gallery.editor.inspect("machine");
  const view = row("settings", "settings", { acts: ["read", "write"] });
  const store = new Store(async () => ({ status, snapshot: { place: "settings", seq: 1, rows: [view] } }),
    f => f(), context, async press => {
      const settings = { ...gallery.read().settings!, text: hash, hash, activeHash: hash };
      if (press.verb === "read") return { retryable: false, settings };
      assert.equal((press.payload as { replaces: string }).replaces, "old");
      return { retryable: false, refusal: { words: { key: "views.denied" }, text: "stale hash" } };
    });
  await store.open({ place: "workspace" });
  const draft = { scope: "machine", replaces: store.read().settings!.hash, text: "my draft" };
  store.editor.edit(draft);
  hash = "newer";
  store.receive({ stream: 1, change: { seq: 2, upsert: [{ ...view, version: 3 }], remove: [] } });
  await store.editor.save();
  assert.deepEqual(store.actions.draft("settings"), draft);
  const html = await render(store, "en");
  for (const text of ["my draft", "newer", "stale hash"]) assert.ok(html.includes(text), text);
});

test("only a focused, uncovered foot reports a visible position and a new manual mark survives that visit", () => {
  const nav = { position: 47, seen: 35, completed: 46, unread: true, archived: false, muted: false, pinned: false };
  const visible = { focused: true, visible: true, foot: true, ready: true };
  for (const flag of Object.keys(visible))
    assert.equal(navigation.readPosition(nav, { ...visible, [flag]: false }), undefined);
  assert.equal(navigation.readPosition(nav, visible), 47);
  assert.equal(navigation.readPosition({ ...nav, seen: 47 }, visible), undefined);
  assert.equal(navigation.readPosition({ ...nav, marked: 50 }, visible), undefined);
  assert.equal(navigation.readPosition({ ...nav, marked: 50, position: 52 }, visible), undefined);
  assert.equal(navigation.readPosition({ ...nav, position: 52, completed: 51 }, visible), 52);
  assert.equal(navigation.readPosition({ ...nav, marked: 50 }, visible, 50), 47);
});

for (const retryable of [false, true]) test("only the latest visible position follows a pending read, retryable: " + retryable, async () => {
  const first = Promise.withResolvers<void>();
  const sent: PressRequest[] = [];
  const actions = new Actions(async press => {
    if (sent.push(press) === 1) {
      await first.promise;
      if (retryable) throw Error("offline");
    }
    return { retryable: false };
  }, assert.fail);
  const pending = actions.run(id, 7, "seen");
  void actions.run(id, 8, "seen");
  void actions.run(id, 10, "seen", { mark: 12 });
  void actions.run(id, 9, "seen");
  assert.equal(sent.length, 1);
  first.resolve();
  await pending;
  assert.deepEqual(sent.map(p => [p.version, p.payload]), [[7, undefined], [10, { mark: 12 }]]);
  assert.notEqual(sent[0].operationId, sent[1].operationId);
});

test("a fresh visit can spend its manual mark while the same position awaits retry", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const sent: PressRequest[] = [];
  const actions = new Actions(async press => {
    if (sent.push(press) === 1) throw Error("offline");
    return { retryable: false };
  }, assert.fail);
  await actions.run(id, 7, "seen");
  await actions.run(id, 7, "seen", { mark: 11 });
  t.mock.timers.runAll();
  assert.deepEqual(sent.map(p => p.payload), [undefined, { mark: 11 }]);
});

test("a failed read offers recovery with options closed and retries its own key automatically", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const sent: PressRequest[] = [];
  const current = { ...session, navigation: { position: 7, seen: 0, unread: true, archived: false, muted: false, pinned: false } };
  const store = new Store(async () => ({ status, snapshot: { place: id, seq: 1, rows: [list, current] } }),
    f => f(), context, async press => {
      if (sent.push(press) === 1) throw Error("offline");
      return { retryable: false };
    });
  await store.open({ place: "workspace" });
  await store.actions.run(id, 7, "seen");
  const failed = await render(store, "en");
  t.mock.timers.runAll();
  assert.match(failed, /Mark read.*offline.*Try again.*Discard/s);
  assert.deepEqual(sent, [sent[0], sent[0]]);
  assert.doesNotMatch(await render(store, "en"), /offline|Try again/);
});

test("the watch confirms a lost read only when it covers the position and any matching manual mark", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const sent: PressRequest[] = [];
  const actions = new Actions(async press => { sent.push(press); throw Error("lost reply"); }, assert.fail);
  await actions.run(id, 7, "seen", { mark: 9 });
  function watch(seen: number, marked?: number) {
    const navigation = { position: 7, seen, marked, unread: !!marked, archived: false, muted: false, pinned: false };
    actions.reconcile(new Map([[id, { ...session, version: 13, navigation }]]));
  }
  watch(6);
  assert.ok(actions.busy(id, "seen"));
  watch(7, 9);
  assert.ok(actions.busy(id, "seen"));
  watch(7, 11);
  assert.equal(actions.busy(id, "seen"), false);
  t.mock.timers.runAll();
  assert.equal(sent.length, 1);
});

test("Home chosen during replay supersedes and persists over the saved workspace", async () => {
  const replay = Promise.withResolvers<void>();
  const sent: PressRequest[] = [];
  const store = new Store(async ({ place }) => {
    if (place === "workspace") await replay.promise;
    return { status, snapshot: { place: place === "workspace" ? id : place, seq: 4, rows: [list, session] } };
  }, f => f(), context, async press => { sent.push(press); return { retryable: false }; });
  const restoring = store.open({ place: "workspace" });
  await store.open({ place: "home" });
  replay.resolve();
  await restoring;
  await store.retry();
  assert.equal(store.read().place, "home");
  assert.deepEqual(sent.map(p => [p.row, p.verb]), [["home", "select"]]);
});

test("a return visit records its selection even while the first receipt is missing", async () => {
  const recorded: string[] = [];
  const receipt = Promise.withResolvers<{ retryable: boolean }>();
  const store = new Store(async ({ place }) => ({ status, snapshot: { place: place === "workspace" ? "home" : place,
    seq: 1, rows: [{ ...list, groupBy: "attention" }, session] } }), f => f(), context, async press => {
    recorded.push(press.row);
    return recorded.length === 1 ? receipt.promise : { retryable: false };
  });
  await store.open({ place: "workspace" });
  await store.open({ place: id });
  await store.open({ place: "home" });
  await store.open({ place: id });
  receipt.resolve({ retryable: false });
  assert.deepEqual(recorded, [id, "home", id]);
});

test("the palette matches the displayed effort, missing provider and translated session status", async t => {
  const current = { ...session, evidence: { ...session.evidence, resolved: { effort: "thorough" },
    missingProvider: { key: "views.unreported" } }, navigation: { position: 7, seen: 7, pinned: false, archived: false, muted: true, unread: false } };
  const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1, rows: [list, current] } }), f => f(), context);
  await store.open({ place: "workspace" });
  t.after(() => searchLanguage("en"));
  for (const language of ["en", "zh-Hans"]) {
    searchLanguage(language);
    const text = await render(store, language);
    const words = language === "en" ? ["Unreported", "thorough", "Muted", "Working"] : ["未报告", "thorough", "已静音", "工作中"];
    for (const word of words) assert.ok(text.includes(word));
    assert.equal(navigation.find(store.read(), words.join(" ")).groups.length, 1);
  }
});

test("the palette finds task ids and the controls offered here, even while an approval covers Send", () => {
  const current = { ...session, acts: ["stop", "send", "interrupt"] };
  const task = row("task/oak", "task", { text: "Plant another tree (#oak)" });
  const screen = { place: id, rows: new Map([list, current, task].map(r => [r.id, r])), status };
  assert.equal(navigation.find(screen, "TREE oak").links[0]?.target, task.id);
  assert.equal(navigation.find(screen, "Stop").links[0]?.target, "stop");
  assert.equal(navigation.find(screen, "Send").links[0]?.target, "send");
  assert.equal(navigation.find(screen, "Interrupt").links[0]?.target, "interrupt");
  assert.deepEqual(navigation.find(screen, "Resume").links, []);
  const held = { ...status, asks: [{ ...status.asks[0], session: "7" }] };
  assert.deepEqual(navigation.find({ ...screen, status: held }, "Send").links, []);
  assert.equal(navigation.find({ ...screen, status: held }, "ORCHARD 原样").groups[0].key, "needsYou");
  assert.deepEqual(navigation.find({ ...screen, status: held }, "Interrupt").links, []);
  assert.equal(navigation.find({ ...screen, status: held }, "Stop").links[0]?.target, "stop");
});

test("restart freezes the last complete place and drops late replies before accepting the new stream", async () => {
  const pending = Promise.withResolvers<void>();
  let opens = 0;
  const next = { ...status, revision: 3, stream: 2, asks: [] };
  const store = new Store(async request => {
    const n = ++opens;
    if (n === 2) await pending.promise;
    return { status: n < 3 ? status : next, snapshot: { place: request.place, seq: 1, rows: [session] } };
  }, f => f(), context);
  await store.open({ place: "home" });
  const old = store.open({ place: id });
  store.status({ ...status, revision: 2, ready: false, asks: [], restart: { revision: 2, text: "7 · lost" } });
  pending.resolve();
  await old;
  assert.equal(store.read().place, "home");
  store.status(next);
  const change = { seq: 2, remove: [], upsert: [{ ...session, version: 3, latest: "new" }] };
  store.receive({ stream: 2, change });
  await Promise.resolve();
  store.receive({ stream: 1, change: { seq: 3, upsert: [], remove: [{ id, version: 4 }] } });
  assert.equal(store.read().place, id);
  assert.equal(store.read().rows.get(id)?.latest, "new");
});

for (const failure of ["refused", "timeout"]) {
  test(failure + " replacement waits for its own snapshot and retries the requested place and tail", async () => {
    const calls: OpenRequest[] = [];
    const next = { ...status, revision: 2, stream: 2 };
    const store = new Store(async request => {
      calls.push(request);
      if (calls.length === 1) return { status, snapshot: { place: id, seq: 10, rows: [session] } };
      if (calls.length === 2) {
        if (failure === "timeout") throw Error(failure);
        return { status: next, refusal: { words: { key: "views.replaying" } } };
      }
      return { status: next, snapshot: { place: id, seq: 1, rows: [] } };
    }, f => f(), context);
    await store.open({ place: id, tail: 80 });
    store.status(next);
    await Promise.resolve();
    assert.ok(store.read().refusal);
    store.receive({ stream: 2, change: { seq: 11, remove: [{ id, version: 10 }], upsert: [] } });
    assert.equal(store.read().rows.get(id), session);
    const retry = store.retry();
    store.receive({ stream: 2, change: { seq: 2, upsert: [list], remove: [] } });
    await retry;
    assert.deepEqual([...store.read().rows.values()], [list]);
    assert.deepEqual(calls[2], calls[0]);
    assert.equal(calls.length, 3);
  });
}

test("new navigation immediately retires an Earlier refusal", async () => {
  const store = new Store(async request => {
    if (request.tail) throw Error("timeout");
    return { status, snapshot: { place: request.place, seq: 1, rows: [] } };
  }, f => f(), context);
  await store.open({ place: id });
  await store.more();
  assert.ok(store.read().refusal);
  const home = store.open({ place: "home" });
  assert.equal(store.read().refusal, undefined);
  await home;
});

test("retry preserves a failed navigation even while another place is visible", async () => {
  const calls: OpenRequest[] = [];
  const store = new Store(async request => {
    if (calls.push(request) === 2) throw Error("timeout");
    return { status, snapshot: { place: request.place, seq: calls.length, rows: [] } };
  }, f => f(), context);
  await store.open({ place: "home" });
  await store.open({ place: id, tail: 123 });
  assert.equal(store.read().place, "home");
  await store.retry();
  assert.deepEqual(calls[2], calls[1]);
});

test("early changes survive a gap reopen in sequence and old versions cannot remove or revive rows", async () => {
  const calls: OpenRequest[] = [];
  const store = new Store(async request => {
    calls.push(request);
    return { status, snapshot: { place: id, seq: calls.length === 1 ? 1 : 6, rows: [session] } };
  }, f => f(), context);
  const send = (seq: number, version: number, gone = 0) => store.receive({ stream: 1, change: {
    seq, upsert: [{ ...session, version }], remove: gone ? [{ id, version: gone }] : [],
  } });
  const opening = store.open({ place: id, tail: 2 });
  send(3, 5);
  send(2, 4);
  await opening;
  send(4, 3, 4);
  assert.equal(store.read().rows.get(id)?.version, 5);
  send(6, 6);
  assert.deepEqual(calls[1], calls[0]);
  send(8, 7);
  send(7, 6, 8);
  await Promise.resolve();
  send(8, 10);
  assert.equal(store.read().rows.has(id), false);
  send(9, 9);
  assert.equal(store.read().rows.get(id)?.version, 9);
  assert.equal(calls.length, 2);
});

async function render(store: Store, language: string) {
  setLanguage(language);
  return renderToStaticMarkup(createElement(Window, { store })).replace(/<[^>]+>/g, " ");
}

test("archive keeps pins and messages searchable without hiding a request for the person", async () => {
  const saved = { ...session, latest: "calendar", navigation: {
    archived: true, pinned: true, muted: false, unread: true, position: 9, seen: 8,
  } };
  const place = "home";
  const store = await snapshot(place, [list, { ...saved, section: "earlier" }]);
  const view = (query = "") => navigation.find(store.read(), query).groups.map(g => g.key);
  assert.deepEqual(view(), ["archived"]);
  assert.deepEqual(view("calendar"), ["archived"]);
  assert.doesNotMatch(await render(store, "en"), /calendar/);
  const waiting = await snapshot(place, [list, { ...saved, section: "needsYou" }]);
  const groups = () => navigation.find(waiting.read(), "").groups.map(g => g.key);
  assert.deepEqual(groups(), ["archived"], "A conversation at rest also waits for its next message");
  waiting.status({ ...status, revision: 2, asks: [{ ...status.asks[0]!, session: "7" }] });
  assert.deepEqual(groups(), ["needsYou"]);
  assert.match(await render(waiting, "en"), /calendar/);
});

test("pinning moves the only copy above the named groups, preserving unread and authored text", async () => {
  const second = row("session/8", "session", { ...session, id: "session/8", text: "Ice",
    navigation: { pinned: false, archived: false, muted: false, unread: false, group: "Winter", position: 7, seen: 7 } });
  const pinned = { ...session, navigation: { pinned: true, archived: false, muted: true, unread: true, group: "Summer", position: 7, seen: 0 } };
  const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1, rows: [
    { ...list, children: [second.id, id], groupBy: "named" }, second, pinned, row("place/home", "page"),
  ] } }), f => f(), context);
  await store.open({ place: "home" });
  for (const language of ["en", "zh-Hans"]) {
    const text = await render(store, language);
    assert.match(text, language === "en" ? /Pinned.*原样.*Unread.*Winter.*Ice/s : /已置顶.*原样.*未读.*Winter.*Ice/s);
    assert.equal(text.split(session.text!).length, 2);
  }
});

test("the browser frame callback receives no store as its window", async () => {
  const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1, rows: [] } }),
    function (this: unknown, frame) { assert.equal(this, undefined); frame(); }, context);
  await store.open({ place: "home" });
  assert.equal(store.read().refusal, undefined);
});

test("live cards do not declare an empty history or missing settings during replay", async () => {
  const store = new Store(async () => ({ status }), f => f(), context);
  store.status({ ...status, ready: false });
  const opening = await render(store, "en");
  assert.match(opening, /basket/);
  assert.doesNotMatch(opening, /No sessions|No folder|No role|resolved provider|Latest session|No outstanding/);
});

test("both session headings print the detail even when evidence retains the old wake", async () => {
  const moving = { ...session, detail: { key: "views.state.Starting" },
    evidence: { ...session.evidence, waiting: { session: "7", next: at, probe: true, reason: "limit", attempt: 1 } } };
  const rows = [list, moving, row(page, "page")];
  const store = await snapshot(id, rows);
  assert.equal((await render(store, "en")).match(/Starting/g)?.length, 2);
});

test("both headings explain which reading holds a session and who is ahead", async () => {
  for (const reading of ["memory", "processors"]) {
    const detail = { key: "views.room." + reading, args: { behind: "42", available: "3", need: "8" } };
    const rows = [list, { ...session, detail }, row(page, "page")];
    const store = await snapshot(id, rows);
    assert.equal((await render(store, "en")).match(/Waiting for room.*?42.*?3.*?8/g)?.length, 2);
    assert.equal((await render(store, "zh-Hans")).match(/等待资源.*?42.*?3.*?8/g)?.length, 2);
  }
});

test("authored exit and turn reasons survive a collision with unrelated catalogue keys", async () => {
  const run = row("r", "run", { evidence: { seq: 1, cause: { key: "status.death" },
    exit: { session: "7", run: 1, cause: "death", reason: "stop" } } });
  const turn = row("t", "turn", { state: { key: "status.closed" }, evidence: { seq: 2, turn: { session: "7", run: 1, turn: 1, input: 1 },
    end: { session: "7", run: 1, turn: 1, reason: "failed" } } });
  const rows = [list, session, row(page, "page", { children: ["r", "t"] }), run, turn];
  const store = await snapshot(id, rows);
  assert.match(await render(store, "zh-Hans"), /意外退出 · stop.*failed/s);
});

test("retry rejoins the same press after restart and a refused or newer draft survives", async () => {
  const writes: string[] = [];
  const reply = Promise.withResolvers<void>();
  const store = await snapshot(id, [session],
    async press => {
      writes.push(press.operationId);
      if (writes.length === 1) throw Error("lost");
      if (writes.length === 2) return { retryable: false, refusal: { words: { key: "views.denied" } } };
      await reply.promise;
      return { retryable: false, outcome: { key: "views.done.send" } };
    });
  const actions = store.actions;
  actions.edit(id, { text: "保留" });
  await actions.run(id, 7, "send");
  store.status({ ...status, stream: 2, revision: 2 });
  await actions.retry(writes[0]!);
  assert.equal(writes[0], writes[1]);
  assert.equal(actions.draft(id).text, "保留");
  const next = actions.run(id, 8, "send");
  actions.edit(id, { text: "new" });
  reply.resolve();
  await next;
  assert.notEqual(writes[1], writes[2]);
  assert.equal(actions.draft(id).text, "new");
});

test("a refused start identifies the folder holder in either language and keeps the brief", async () => {
  const store = await snapshot("home", [row("place/home", "page")],
    async () => ({ retryable: false, refusal: { words: { key: "views.folderHeld", args: { session: "723" } } } }));
  store.actions.edit("home", { text: "Keep this brief" });
  await store.actions.run("home", 1, "start");
  assert.match(await render(store, "en"), /Session 723/);
  assert.match(await render(store, "zh-Hans"), /会话 723/);
  assert.equal(store.actions.draft("home").text, "Keep this brief");
});

test("a refused resume explains that the session is still settling in either language", async () => {
  const store = await snapshot(id, [session, row(page, "page")],
    async () => ({ retryable: false, refusal: { words: { key: "views.folderSettling", args: { session: "7" } } } }));
  await store.actions.run(id, 1, "resume");
  assert.match(await render(store, "en"), /Session 7 is still settling/);
  assert.match(await render(store, "zh-Hans"), /会话 7 仍在收尾/);
});

test("a frozen session keeps its receipts and another session can ask for permission", async () => {
  const receipt = { card: status.asks[0]!, outcome: { key: "views.allowedOnce" }, revocations: [], retained: [] };
  const store = new Store(async () => ({ status: { ...status, asks: [] }, snapshot: { place: id, seq: 1,
    rows: [session, row(page, "page"), row("receipt/8", "receipt", { receipt })] } }), f => f(), context);
  await store.open({ place: id });
  store.status({ ...status, stream: 2, ready: false, revision: 2,
    asks: [{ ...status.asks[0]!, seq: 10, session: "8", input: "urgent" }] });
  const frozen = await render(store, "en");
  assert.match(frozen, /urgent/);
  assert.match(frozen, /Allowed once/);
});

test("a failed disk read reports the bridge diagnostic without a press to retry", async () => {
  const timeout = new ShenoraError({ code: IpcErrorCodes.timeout, message: "bridge timeout" });
  const actions = new Actions(async () => { throw timeout; }, assert.fail);
  const reply = await actions.query("home", 0, "disk");
  assert.deepEqual(reply.refusal, { words: { key: "views.unavailable" }, text: timeout.message });
  assert.equal(reply.retryable, false);
});

test("a timed out Answer keeps both reasons and retries only the same take", async () => {
  const card = status.asks[0]!, row = "ask/" + card.seq, payload = { answer: "refuse", text: "keep this" };
  const sent: PressRequest[] = [];
  const timeout = new ShenoraError({ code: IpcErrorCodes.timeout, message: "bridge timeout" });
  const actions = new Actions(async request => { sent.push(request); throw timeout; }, assert.fail);
  actions.edit(row, { text: payload.text });
  await actions.run(row, card.version, "answer", payload);
  actions.reconcile(undefined, [card]);
  assert.equal(actions.draft(row).text, payload.text);
  assert.deepEqual(actions.operation(row, "answer")?.reply?.refusal, { words: { key: "views.pressTimeout" }, text: timeout.message });
  await actions.retry(sent[0]!.operationId);
  assert.deepEqual(sent[1], sent[0]);
  actions.reconcile(undefined, [{ ...card, version: card.version + 1 }]);
  assert.equal(actions.operation(row, "answer"), undefined);
  await actions.retry(sent[0]!.operationId);
  assert.deepEqual(sent[2], sent[0]);
});

test("the driver must deliver refusal reasons for the card to ask for one", async () => {
  const store = new Store(async () => ({ status }), f => f(), context);
  await store.open({ place: "home" });
  assert.doesNotMatch(await render(store, "en"), /Reason if refusing/);
  store.status({ ...status, revision: 2, asks: [{ ...status.asks[0]!, deliversRefusalReason: true }] });
  assert.match(await render(store, "en"), /Reason if refusing/);
});

test("handling completion does not keep a stale row operation alive", async () => {
  const actions = new Actions(async () => ({ retryable: false }), assert.fail);
  let completed = false;
  await actions.run(id, 1, "send", undefined, () => { completed = true; });
  assert.ok(completed);
  actions.reconcile(new Map([[id, { ...session, version: 2, acts: ["send"] }]]));
  assert.equal(actions.operation(id, "send"), undefined);
});

test("a new fragment cannot submit the busy draft a second time", async () => {
  const sent = Promise.withResolvers<void>();
  const keys: string[] = [];
  const actions = new Actions(async press => {
    keys.push(press.operationId);
    await sent.promise;
    return { retryable: false };
  }, assert.fail);
  actions.edit(id, { text: "once" });
  const first = actions.run(id, 1, "send");
  actions.reconcile(new Map([[id, { ...session, version: 2, acts: ["send"] }]]));
  const second = actions.run(id, 2, "send");
  sent.resolve();
  await Promise.all([first, second]);
  assert.equal(keys.length, 1);
});

test("a missing Send reply times out and a matching entry alone can confirm it", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const reply = Promise.withResolvers<never>();
  const actions = new Actions(() => reply.promise, assert.fail);
  actions.edit(id, { text: "mine" });
  const waiting = actions.run(id, 1, "send");
  const key = actions.operation(id, "send")!.request.operationId;
  actions.reconcile(new Map());
  t.mock.timers.runAll();
  assert.equal(actions.operation(id, "send")?.reply?.retryable, true);
  await waiting;
  const snapshot = (operationId: string) => {
    const entry = row("message", "entry", { evidence: { seq: 3,
      entry: { n: 3, text: "mine", kind: "message", pinned: false, operationId } } });
    actions.reconcile(new Map([[entry.id, entry]]));
  };
  snapshot("other");
  assert.equal(actions.draft(id).text, "mine");
  snapshot(key);
  reply.reject(Error("late"));
  await Promise.resolve();
  assert.equal(actions.draft(id).text, "");
  assert.equal(actions.operation(id, "send"), undefined);
});

for (const edit of [false, true]) test("Send owns its draft through hand-back and refusal, edited: " + edit, async () => {
  const sent = Promise.withResolvers<void>();
  const actions = new Actions(async () => { await sent.promise; return { retryable: false }; }, assert.fail);
  actions.edit(id, { text: "submitted" });
  const waiting = actions.run(id, 1, "send");
  actions.reconcile(new Map([[id, { ...session, version: 2, acts: [] }]]));
  if (edit) actions.edit(id, { text: "next" });
  actions.reconcile(new Map([[id, { ...session, version: 3, acts: ["send"] }]]));
  const busy = actions.busy(id, "send");
  sent.resolve();
  await waiting;
  assert.equal(actions.draft(id).text, edit ? "next" : "");
  assert.equal(busy, true);
});

test("discarding an uncertain Send releases the key and keeps the unsent words", async () => {
  const actions = new Actions(async () => { throw Error("offline"); }, assert.fail);
  actions.edit(id, { text: "keep" });
  await actions.run(id, 1, "send");
  actions.discard(actions.operation(id, "send")!.request.operationId);
  assert.equal(actions.operation(id, "send"), undefined);
  assert.equal(actions.draft(id).text, "keep");
});

for (const early of [true, false]) test("a Preview replaced " + (early ? "before" : "after") + " timeout retires from Home", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const reply = Promise.withResolvers<never>();
  const actions = new Actions(() => reply.promise, assert.fail);
  const preview = actions.run("home", 1, "preview");
  if (early) actions.edit("home", { role: "new" });
  t.mock.timers.runAll();
  await preview;
  if (!early) actions.edit("home", { role: "new" });
  reply.reject(Error("late"));
  await Promise.resolve();
  assert.equal(actions.operation("home", "preview"), undefined);
  assert.equal(actions.unconfirmed().length, 0);
});

test("settlement and the folder dialog survive both deadlines while preview times out", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const dialog = Promise.withResolvers<object>();
  const bridge = configureBridge({ defaultTimeoutMs: 1, fallback: r => r.type === "OPEN" ? { status } : dialog.promise });
  globalThis.requestAnimationFrame = frame => frame(0);
  t.after(() => { bridge.dispose(); delete globalThis.requestAnimationFrame; });
  const { actions } = await connect();
  const choosing = actions.run("home", 1, "folder");
  const controls = ["stop", "interrupt", "resume", "move"];
  const waiting = controls.map(verb => actions.run(id + verb, 1, verb));
  const preview = actions.run("home", 1, "preview");
  t.mock.timers.tick(2);
  await preview;
  t.mock.timers.runAll();
  assert.equal(actions.operation("home", "folder")!.reply, undefined);
  for (const verb of controls) assert.equal(actions.operation(id + verb, verb)!.reply, undefined);
  actions.edit("home", { text: "keep" });
  dialog.resolve({ folder: "/work", retryable: false });
  await Promise.all([choosing, ...waiting]);
  for (const verb of controls) assert.equal(actions.operation(id + verb, verb)?.reply?.refusal, undefined);
  assert.equal(actions.operation("home", "preview")?.reply?.refusal?.words.key, "views.unavailable");
  assert.deepEqual(actions.draft("home"), { text: "keep", folder: "/work" });
});

test("Home retries a lost folder reply under its key across restart and ignores the late reply", async () => {
  let current = status;
  const keys: string[] = [];
  const first = Promise.withResolvers<string>();
  const store = new Store(async () => ({ status: current, snapshot: { place: "home", seq: 1,
    rows: [row("place/home", "page", { version: current.stream })] } }), f => f(), context, async press => {
    if (keys.push(press.operationId) === 1) return { retryable: false, folder: await first.promise };
    if (keys.length === 2) throw Error("restarting");
    return { retryable: false, folder: "/work" };
  });
  await store.open({ place: "home" });
  const waiting = store.actions.run("home", 1, "folder");
  assert.match(await render(store, "en"), /Try again/);
  await store.actions.retry(keys[0]!);
  store.status(current = { ...status, stream: 2, revision: 2 });
  await Promise.resolve();
  assert.match(await render(store, "en"), /Try again/);
  await store.actions.retry(keys[0]!);
  assert.deepEqual(keys, [keys[0], keys[0], keys[0]]);
  first.resolve("/late");
  await waiting;
  assert.match(await render(store, "en"), /\/work/);
});

test("a vanished Send keeps its key when its control returns and a late success settles a retry", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const first = Promise.withResolvers<void>(), sent: PressRequest[] = [];
  const actions = new Actions(async request => {
    if (sent.push(request) === 1) await first.promise;
    else throw Error("lost");
    return { retryable: false };
  }, assert.fail);
  actions.edit(id, { text: "one" });
  const waiting = actions.run(id, 1, "send");
  t.mock.timers.runAll();
  actions.reconcile(new Map([[id, { ...session, version: 2, acts: [] }]]));
  actions.reconcile(new Map([[id, { ...session, version: 3, acts: ["send"] }]]));
  await actions.run(id, 3, "send");
  await actions.retry(sent[0]!.operationId);
  assert.deepEqual(sent, [sent[0], sent[0]]);
  first.resolve();
  await waiting;
  await Promise.resolve();
  assert.equal(actions.draft(id).text, "");
  assert.equal(actions.operation(id, "send")?.reply?.retryable, false);
});

for (const verb of ["folder", "start"]) test("a busy " + verb + " keeps its key across Home versions", async () => {
  const first = Promise.withResolvers<string>();
  const visits: string[] = [];
  const actions = new Actions(async press => ({
    [verb === "folder" ? "folder" : "session"]: press.version === 1 ? await first.promise : "new", retryable: false,
  }), id => visits.push(id));
  const old = actions.run("home", 1, verb);
  actions.reconcile(new Map([["place/home", row("place/home", "page", { version: 2 })]]));
  await actions.run("home", 2, verb);
  first.resolve("old");
  await old;
  if (verb === "folder") assert.equal(actions.draft("home").folder, "old");
  else assert.deepEqual(visits, ["session/old"]);
});

for (const retry of [false, true]) test("leaving Home during Start cancels navigation, including on Retry: " + retry, async () => {
  const keys: string[] = [];
  const store = new Store(async ({ place }) => ({ status, snapshot: { place, seq: 1, rows: [session] } }), f => f(), context,
    async press => {
      if (keys.push(press.operationId) === 1 && retry) throw Error("lost");
      return { retryable: false, session: "7" };
    });
  await store.open({ place: "home" });
  const starting = store.actions.run("home", 1, "start");
  void store.open({ place: id });
  await store.open({ place: "home" });
  await starting;
  if (retry) await store.actions.retry(keys[0]!);
  assert.equal(store.actions.operation("home", "start")?.reply?.session, "7");
  assert.equal(keys.at(-1), keys[0]);
  assert.equal(store.read().place, "home");
});

test("a second Start supersedes a successful Start still waiting for its row", async () => {
  const second = Promise.withResolvers<string>();
  const places: string[] = [];
  let count = 0;
  const store = new Store(async ({ place }) => {
    places.push(place);
    return { status, snapshot: { place, seq: 1, rows: [] } };
  }, f => f(), context, async () => ({ session: ++count === 1 ? "first" : await second.promise, retryable: false }));
  await store.open({ place: "home" });
  await store.actions.run("home", 1, "start");
  const starting = store.actions.run("home", 1, "start");
  const arrive = (seq: number, name: string) => store.receive({ stream: 1, change: {
    seq, remove: [], upsert: [row("session/" + name, "session"), row("place/home", "page", { version: seq })],
  } });
  arrive(2, "first");
  second.resolve("second");
  await starting;
  arrive(3, "second");
  assert.deepEqual(places, ["home", "session/second"]);
});

for (const replacement of [false, true]) test("Home keeps one uncertain operation after " + (replacement ? "OPEN" : "CHANGE"), async () => {
  let rows = [{ ...session, acts: ["send"] }];
  const presses: PressRequest[] = [];
  const first = Promise.withResolvers<never>();
  const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1, rows } }), f => f(), context,
    async press => presses.push(press) === 1 ? first.promise : { retryable: false });
  await store.open({ place: "home" });
  const { actions } = store;
  actions.edit(id, { text: "original" });
  const sent = actions.run(id, 1, "send");
  actions.edit(id, { text: "next" });
  if (replacement) { first.reject(Error("lost")); await sent; }
  rows = [];
  if (replacement) await store.retry();
  else store.receive({ stream: 1, change: { seq: 2, remove: [{ id, version: 2 }], upsert: [] } });
  if (!replacement) { first.reject(Error("lost")); await sent; }
  await store.retry();
  for (const [lang, message, retry, discard] of [["en", "Not confirmed", "Try again", "Discard"], ["zh-Hans", "未确认", "重试", "放弃"]] as const) {
    const home = await render(store, lang);
    for (const words of [message, "original", retry, discard]) assert.equal(home.split(words).length, 2, words);
    assert.doesNotMatch(home, /session\/7/);
  }
  const key = presses[0]!.operationId;
  if (replacement) actions.discard(key);
  await actions.retry(key);
  assert.deepEqual(presses, replacement ? [presses[0]] : [presses[0], presses[0]]);
  assert.equal(actions.draft(id).text, "next");
  assert.doesNotMatch(await render(store, "en"), /Not confirmed/);
});

test("an older Stop reply cannot describe a session that has already resumed", async () => {
  const stopped = Promise.withResolvers<void>();
  const store = new Store(async () => ({ status }), f => f(), context, async ({ verb }) => {
    if (verb === "stop") await stopped.promise;
    return { retryable: false, outcome: { key: "views.done." + verb } };
  });
  const stop = store.actions.run(id, 7, "stop");
  await store.actions.run(id, 8, "resume");
  stopped.resolve();
  await stop;
  assert.equal(store.actions.operation(id, "stop"), undefined);
  assert.equal(store.actions.operation(id, "resume")?.reply?.outcome?.key, "views.done.resume");
});

for (const lang of ["en", "zh-Hans"]) {
  const zh = lang !== "en";
  test(lang + " a pending answer stays visible across replacement until the next whole snapshot", async () => {
    const receipt = { card: status.asks[0]!, outcome: { key: "views.pending" }, revocations: [], retained: [] };
    const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1,
      rows: [row("receipt/8", "receipt", { receipt })] } }), f => f(), context);
    await store.open({ place: "home" });
    store.status({ ...status, ready: false, stream: 2, revision: 2, asks: [] });
    assert.match(await render(store, lang), zh ? /等待确认/ : /Pending/);
  });
  test(lang + " a preview identifies the missing setting and a changed role retires the preview", async () => {
    const store = fixture("missing", f => f());
    await store.open({ place: "home" });
    await store.actions.run("home", 1, "folder");
    store.actions.edit("home", { role: "reviewer", text: "draft" });
    await store.actions.run("home", 1, "preview");
    const preview = await render(store, lang);
    for (const text of ["/garden", "cast.provider", "garden.json", zh ? "开始" : "Start"]) assert.ok(preview.includes(text));
    store.actions.edit("home", { role: "gardener" });
    assert.doesNotMatch(await render(store, lang), /cast\.provider/);
    await store.actions.run("home", 1, "start");
    assert.equal(store.read().place, id);
  });
  test(lang + " preview shows installed tools, their schema and the effective rule", async () => {
    const store = await gallery("preview");
    const shown = await render(store, lang);
    for (const word of [zh ? "已安装的插件" : "Installed plugins", zh ? "生效的规则" : "Rules in force",
      "plugin.garden.pick", "Pick fruit", "fruit", "daoris.json", "orchard.json", "act.plugin.*"])
      assert.ok(shown.includes(word), word);
  });

  test(lang + " preview pairs the account and door settings with their source", async () => {
    const meadow = await gallery("meadow-preview");
    meadow.actions.operation("home", "preview")!.reply!.preview!.compaction = { threshold: 0 };
    const configured = (await render(meadow, lang)).replace(/\s+/g, " ");
    assert.match(configured, /0%/);
    assert.doesNotMatch(configured, /\{&quot;/);
    assert.match(configured, zh ? /300 秒.*切换账号/ : /300 seconds.*Switch account/);
    for (const text of [zh ? "使用前询问" : "Ask before use", "hand_back", "MEADOW_HOME", "/cast · machine.json", "ask · machine.json"])
      assert.ok(configured.includes(text), text);
  });
  test(lang + " a live ask replaces the draft and the receipt restores it beside the limit", async () => {
    const current = { ...session, acts: ["send", "stop"], limit: { session: "7", reason: "limit", next: "2026-12-01T04:12:05Z", until: at, attempt: 1, probe: false },
      attemptAt: { key: "views.attemptAt" } };
    const card = { ...status.asks[0]!, session: "7", input: "publish note", prompt: { key: "views.handBack" },
      earlier: { basket: { kind: "act.*", is: "own" as const } } };
    const store = new Store(async () => ({ status: { ...status, asks: [card] },
      snapshot: { place: id, seq: 1, rows: [current, row(page, "page")] } }), f => f(), context);
    await store.open({ place: id });
    store.actions.edit(id, { text: "my draft" });
    const asking = await render(store, lang);
    assert.match(asking, zh ? /结束会话.*publish note/s : /finish the session.*publish note/s);
    assert.match(asking, /pick #8.*basket/s);
    assert.match(asking, zh ? /先前的授权不再匹配.*basket · act\.\* · own/s : /Earlier grant no longer matches.*basket · act\.\* · own/s);
    assert.doesNotMatch(asking, /my draft/);
    store.status({ ...status, revision: 2, asks: [] });
    const receipt = { card, outcome: { key: "views.allowedOnce" }, text: "edited", late: 18, revocations: [], retained: [] };
    store.receive({ stream: 1, change: { seq: 2, upsert: [row("receipt/8", "receipt", { receipt })], remove: [] } });
    const approved = await render(store, lang);
    assert.match(approved, /:\d\d:00\b.*:\d\d:05\b/s);
    for (const words of ["my draft", "edited", ...zh ? ["允许一次", "迟到", "下次尝试", "停止", "发送"] :
      ["Allowed once", "Late", "Next attempt", "Stop", "Send"]]) assert.ok(approved.includes(words), words);
  });
  test(lang + " message receipts distinguish steering, waiting and refusal", async () => {
    const inputs = ["status.offered", "status.steered", "status.queued", "status.nextTurn", "status.notDelivered", "status.unconfirmed"].map((key, i) =>
      row("input" + i, "entry", { words: { key: "views.entry.message" }, state: { key } }));
    const rows = [list, { ...session, acts: ["send"] }, row(page, "page", { children: inputs.map(r => r.id) }), ...inputs];
    const store = await snapshot(id, rows,
      async () => ({ retryable: false, refusal: { words: { key: "views.messageRefused" }, text: "already finished" } }), { ...status, asks: [] });
    store.actions.edit(id, { text: "keep my draft" });
    await store.actions.run(id, session.version, "send");
    const words = await render(store, lang);
    assert.match(words, /already finished/);
    assert.equal(store.actions.draft(id).text, "keep my draft");
    for (const phrase of zh ? ["等待本轮接收", "本轮已接收", "已排队，等待下一轮", "已在后续轮次送达", "未送达", "送达未确认", "消息被拒绝"] :
      ["Waiting for the current turn to accept", "Accepted by the current turn", "Queued for the next turn",
        "Delivered in a later turn", "Not delivered", "Delivery unconfirmed", "Message refused"])
      assert.ok(words.includes(phrase), phrase);
  });

  test(lang + " a limit wait never asks the reader for a reply, and receipts and summary tiers are readable", async () => {
    const limited = { ...session, detail: { key: "views.reset" },
      evidence: { ...session.evidence, waiting: { session: "7", next: at, probe: false, reason: "limit", attempt: 1 } } };
    const input = { n: 9, text: "Later", kind: "answer", pinned: false };
    const receipt = row("a", "entry", { words: { key: "views.entry.answer" }, evidence: { seq: 9,
      entry: input, delivery: { key: "status.kernel.timed_out" }, answer: { session: "7", question: 3, end: "kernel.timed_out", input } } });
    const trim = row("c", "compaction", { evidence: { seq: 10, trim: { session: "7", turn: 3, step: "summary",
      why: { fill: 90, threshold: 80, next: 10 }, dropped: [] }, requested: { model: "asked" }, ran: { provider: "orchard", model: "summary-model" } } });
    const rows = [list, limited, row(page, "page", { children: ["a", "c"] }), receipt, trim];
    const store = await snapshot(id, rows);
    const words = await render(store, lang);
    assert.doesNotMatch(words, /kernel\.timed_out|Waiting for you|等待你回复/);
    assert.match(words, zh ? /等待重试.*已超时.*asked.*summary-model.*未报告/s : /Waiting to retry.*Timed out.*asked.*summary-model.*Unreported/s);
  });

  test(lang + " the gallery shows session evidence, unknown effects and both hand-back receipts", async () => {
    const show = async (state: string) => render(await gallery(state), lang);
    const transcript = await show("evidence");
    assert.match(transcript, zh ? /需要你处理.*进行中.*更早的会话/s : /Needs you.*Active.*Earlier/s);
    assert.match(transcript, zh ? /第 1 次尝试.*效果未知.*等待重试/s : /Attempt 1.*Effect unknown.*Waiting to retry/s);
    assert.doesNotMatch(transcript, /views\.|status\.|undefined/);
    const reopened = await show("hand-back-allowed");
    const heading = zh ? "提交结果" : "Hand back";
    assert.ok((await show("hand-back")).includes(heading + " #28"));
    for (const n of [18, 28]) assert.ok(reopened.includes(heading + " #" + n));
    assert.match(reopened, /act\.hand_back@1/);
    assert.match(reopened, zh ? /会话依据.*已拒绝.*输出.*模型上下文.*已允许一次/s : /Session evidence.*Refused.*Output.*Model context.*Allowed once/s);
    assert.doesNotMatch(reopened, /127 \/|undefined|Write a message|输入消息/);
  });

  test(lang + " Home shows live permissions, then the latest recorded choices and a grouped session", async () => {
    const homePage = row("place/home", "page", { detail: { key: "empty" } });
    const store = await snapshot("home", [row("sessions", "list"), homePage]);
    const empty = await render(store, lang);
    assert.match(empty, zh ? /主页.*basket.*拒绝.*暂无会话/s : /Home.*basket.*Refuse.*No sessions/s);
    assert.doesNotMatch(empty, /Allow once|允许一次|No folder|尚未记录/);
    store.receive({ stream: 1, change: { seq: 2, upsert: [session, { ...list, version: 2 },
      row("place/home", "page", { version: 2, children: [id] })], remove: [] } });
    store.status({ ...status, revision: 2, asks: [] });
    const home = await render(store, lang);
    assert.doesNotMatch(home, /basket/);
    for (const word of [session.text!, session.latest!, "orchard", "apple", "tender", "/garden",
      zh ? "进行中" : "Active", zh ? "工作中" : "Working"]) assert.ok(home.includes(word), word);
  });

  test(lang + " a failed refresh keeps the last scan without calling it a success", async () => {
    const store = await gallery("task-output");
    const impact = store.read().rows.get("task/4")!.task!.impact!;
    impact.coverage.failure = "bad (input)";
    impact.status = { key: "map.failed" };
    const home = await render(store, lang);
    assert.ok(home.includes(ui("tasks.liveMap") + " · " + ui("map.failed")));
    assert.ok(home.includes(impact.coverage.failure));
  });

  test(lang + " Dependencies names the other side, shows evidence and keeps unanalysed distinct", async () => {
    const store = await gallery("dependencies");
    const rows = store.read().rows;
    Object.assign(rows.get("map/garden")!.dependencies!, { page: 0, pages: 2 });
    Object.assign(rows.get("map/edge")!.dependency!, { locationPage: 1, locationPages: 2 });
    const home = await render(store, lang);
    for (const word of zh ? ["上一页", "下一页"] : ["Previous", "Next"]) assert.ok(home.includes(word), word);
    for (const word of ["garden", "seeds", "npm/seed-kit", "package.json", "a12b345", "keep {raw}",
      ...(zh ? ["依赖关系", "使用的仓库", "使用此仓库的仓库", "尚未分析", "已固定", "更正历史", "刷新"]
        : ["Dependencies", "Uses", "Used by", "Not analysed", "Pinned", "Correction history", "Refresh"])])
      assert.ok(home.includes(word), word);
  });

  test(lang + " Home follows board order, translates claims and credits notes without translating the work", async () => {
    const by = (name: string) => ({ key: "views.entry.session", args: { name } });
    const task = { repository: "garden-tools", role: "grower", brief: "Keep {dates} 原样", lessons: [{
      id: "87", author: by("39"), source: "task/1", state: { key: "views.lesson.inForce" },
      audience: { key: "views.lesson.project" }, text: "Keep the roots damp", why: "Last frost",
      at: "2026-01-01T00:00:00Z", sessions: ["session/51"],
    }], notes: [
      { author: by("42"), text: "latest" }, { author: by("39"), text: "first frost" },
    ] };
    const rows = [row("sessions", "list"), row("place/home", "page"),
      row("board", "board", { children: ["task/2", "task/1", "task/3", "task/4"] }),
      row("task/1", "task", { text: "Water", state: { key: "views.task.ready" }, task: { ...task, notes: [] } }),
      row("task/3", "task", { text: "Mulch", state: { key: "views.task.returning" },
        task: { ...task, answers: "task/2", notes: [], result: { text: "Page changed", writer: "42", changes: 0 } } }),
      row("task/4", "task", { text: "Weed", state: { key: "views.task.abandoned" }, task: { ...task, notes: [] } }),
      row("task/2", "task", { text: "Prune", state: { key: "views.task.working" }, detail: by("51"), task })];
    const store = await snapshot("home", rows);
    const home = await render(store, lang);
    assert.match(home, zh ? /进行中.*Prune.*会话 51.*会话 42.*latest.*会话 39.*first frost.*待领取.*Water/s
      : /In progress.*Prune.*Session 51.*Session 42.*latest.*Session 39.*first frost.*Ready.*Water/s);
    assert.match(home, zh ? /正在归还.*Mulch.*已放弃.*Weed/s : /Returning.*Mulch.*Abandoned.*Weed/s);
    assert.ok(home.includes(zh ? "提交说明" : "Submission summary"));
    assert.ok(!home.includes(zh ? "把这份答复" : "checks this reply"));
    for (const word of [task.repository, task.role, task.brief, "#87", "Keep the roots damp", "Last frost", zh ? "交回给" : "Goes back to"])
      assert.ok(home.includes(word), word);
    assert.match(home, zh ? /已交给.*会话 51/s : /Already given to.*Session 51/s);
  });

  test(lang + " Home names the candidate and translates requirement states around verbatim evidence", async () => {
    const task = { repository: "garden", role: "grower", brief: "Grow", notes: [], lessons: [], pin: { commit: "a1bc23d4", tree: "test-tree" },
      landings: ["unknown", "notLanded", "landed"].map((state, i) => ({
        state: { key: "views.land." + state }, line: "release", commit: "change" + i, head: "tip" + i,
        tree: "tree" + i, paths: i === 0 ? ["conflict <1>"] : [],
      })),
      requirements: [...["passed", "failed", "notRun", "running", "pending"].map((state, i) => ({
        name: "verify {" + i + "}", state: { key: "views.check." + state },
        output: ["", "line <4> 错误"][i], reason: i === 2 ? "no program" : undefined,
      })), { name: "reader", scope: "wide", role: "critic", state: { key: "views.check.pending" } },
        { name: "reader", scope: "close", role: "critic", state: { key: "views.check.failed" },
          carried: { key: "views.carry.sameReading", args: { tree: "source-tree" } },
          review: { session: "73", verdict: { key: "views.review.fix" }, family: "oak", model: "oak-4",
            effort: "high", findings: "Keep {枝} <4>", fallback: true } }] };
    const rows = [row("sessions", "list"), row("place/home", "page"), row("board", "board", { children: ["a", "b"] }),
      row("a", "task", { text: "Grow", task, state: { key: "views.task.checking" } }),
      row("b", "task", { text: "Water", task: { ...task, requirements: [] }, state: { key: "views.task.readyToLand" } })];
    const store = await snapshot("home", rows);
    const home = await render(store, lang);
    assert.match(home, zh ? /无法确认.*release.*change0.*tip0.*conflict &lt;1&gt;.*未合入.*已合入.*tip2/s
      : /Unknown.*release.*change0.*tip0.*conflict &lt;1&gt;.*Not landed.*Landed.*tip2/s);
    assert.match(home, zh ? /正在检查.*a1bc23d4.*verify \{0\}.*已通过.*未通过.*&lt;4&gt; 错误.*未运行.*no program.*运行中.*待运行.*可以合入/s
      : /Checking.*a1bc23d4.*verify \{0\}.*Passed.*Failed.*&lt;4&gt; 错误.*Not run.*no program.*Running.*Pending.*Ready to land/s);
    assert.match(home, zh ? /critic.*wide.*待运行.*close.*未通过.*需要修改.*会话 73.*oak-4.*high.*其他模型系列.*Keep \{枝\} &lt;4&gt;/s
      : /critic.*wide.*Pending.*close.*Failed.*Fix required.*Session 73.*oak-4.*high.*other model family.*Keep \{枝\} &lt;4&gt;/s);
    assert.match(home, zh ? /沿用自 source-tree.*补丁/ : /Carried from source-tree.*patch/);
    assert.doesNotMatch(home, /Checked tree|已检查的目录树/);
  });

  test(lang + " a retrospective keeps earlier review evidence beside the current task", async () => {
    const at = "2026-12-01T10:00:00Z";
    const task = { repository: "garden", role: "editor", brief: "Preserve the dates", notes: [], lessons: [],
      retrospective: { key: "views.record.retrospective" }, pin: { seq: 12, commit: "current" } };
    const entries = [
        { seq: 9, at, state: { key: "views.task.waiting" }, waitingFor: [{ target: "task/b", words: { key: "tasks.wait.task" } }] },
        { seq: 11, at, state: { key: "views.task.checking" }, pin: { seq: 10, commit: "previous-tip" },
          checks: [{ name: "reader", state: { key: "views.check.failed" }, review: {
            session: "85", provider: "orchard", model: "oak-4", family: "oak", fallback: false,
            verdict: { key: "views.review.fix" }, findings: "Keep <dates> 原样" } }] },
      ];
    const rows = [row("sessions", "list"), row("place/home", "page"), row("board", "board", { children: ["a"] }),
      row("a", "task", { text: "Lessons", task, state: { key: "views.task.working" } })];
    const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1, rows } }), f => f(), context,
      async () => ({ retryable: false, history: { start: "opening", entries } }));
    await store.open({ place: "home" });
    await store.tasks.readRecord(rows.at(-1)!);
    const home = await render(store, lang);
    assert.ok(home.includes(ui("tasks.replaced")));
    assert.ok(home.includes(ui("tasks.wait.task") + " task/b"));
    assert.match(home, zh ? /复盘.*任务记录.*正在检查.*previous-tip.*会话 85.*oak-4.*Keep &lt;dates&gt; 原样/s
      : /Retrospective.*Task history.*Checking.*previous-tip.*Session 85.*oak-4.*Keep &lt;dates&gt; 原样/s);
    assert.ok(renderToStaticMarkup(createElement(Window, { store })).includes(`dateTime="${at}"`));
  });

  test(lang + " Home nests waiting children in served order and credits steering in their own words", async () => {
    const task = { repository: "garden", role: "grower", brief: "Grow", notes: [], lessons: [] };
    const notes = ["redirect", "stop"].map((action, index) => ({ author: { key: "views.entry.message" },
      action: { key: "views.task." + action }, text: index ? "" : "Keep {dates} 原样" }));
    const rows = [row("sessions", "list"), row("place/home", "page"), row("board", "board", { children: ["a"] }),
      row("a", "task", { text: "Garden", task, acts: ["pause", "stop"], children: ["task/c", "b"] }),
      row("b", "task", { text: "Water", task: { ...task, notes, predecessor: "task/c",
        after: { key: "views.task.after", args: { task: "Sow" } }, blockers: [{ words: { key: "tasks.wait.task" }, target: "task/c" }] },
        state: { key: "views.task.waiting" } }),
      row("task/c", "task", { text: "Sow", task })];
    const store = await snapshot("home", rows);
    const home = await render(store, lang);
    assert.match(home, /Garden.*Sow.*Water/s);
    const children = home.slice(home.indexOf("Sow"));
    for (const words of [notes[0].text, ui("views.task.waiting"), ui("views.task.redirect"), ui("views.entry.message"),
      ui("views.task.stop"), ui("views.task.after", { task: "Sow" }), ui("tasks.wait.task") + " Sow"])
      assert.ok(children.includes(words), words);
    const markup = renderToStaticMarkup(createElement(Window, { store }));
    assert.notEqual(ui("tasks.stop"), ui("press.stop"));
    assert.ok(markup.includes(">" + ui("tasks.stop") + "<"));
    assert.ok(!markup.includes(">" + ui("press.stop") + "<"));
  });

  test(lang + " transcript paints a burst once, replaces it in place and reopens a longer tail across a gap", async () => {
    const calls: OpenRequest[] = [], paints: (() => void)[] = [];
    const stream = row("s", "stream", { text: "D" });
    const earlier = row("e", "earlier", { words: { key: "views.earlier", args: { number: "1" } } });
    const first = row("b", "entry", { text: "Original words", words: { key: "views.entry.brief" } });
    const end = row("p", "entry", { text: "Draft", words: { key: "views.entry.partial" } });
    const turn = row("t", "turn", { words: { key: "views.turn", args: { number: "3" } },
      evidence: { seq: 5, requested: { model: "asked" }, ran: { provider: "orchard", model: "actual" } } });
    const store = new Store(async request => {
      calls.push(request);
      const tail = calls.length === 1 ? [earlier, turn, stream] : [first, turn, end];
      const rows = [list, { ...session, detail: { key: "state.waiting-for-exit" } }, ...tail.toReversed(),
        row(page, "page", { children: tail.map(r => r.id) })];
      return { status, snapshot: { place: id, seq: calls.length === 1 ? 1 : 8, rows } };
    }, f => paints.push(f), context);
    await store.open({ place: id, tail: 2 });
    const flush = () => paints.splice(0).forEach(f => f());
    flush();
    for (const [i, text] of ["Dr", "Draf", "Drafting"].entries())
      store.receive({ stream: 1, change: { seq: i + 2, upsert: [{ ...stream, text, version: i + 2 }], remove: [] } });
    assert.equal(paints.length, 1);
    flush();
    const writing = await render(store, lang);
    assert.match(writing, zh ? /更早的记录.*正在输入.*Drafting/s : /Earlier.*Writing.*Drafting/s);
    assert.match(writing, zh ? /等待程序退出/ : /Waiting for program exit/);
    assert.match(writing, zh ? /asked.*实际运行.*actual.*推理强度.*未报告/s : /asked.*Actually ran.*actual.*Effort.*Unreported/s);
    store.receive({ stream: 1, change: { seq: 5, upsert: [end, row(page, "page", { version: 5, children: ["e", "t", "p"] })],
      remove: [{ id: "s", version: 5 }] } });
    flush();
    const partial = await render(store, lang);
    assert.doesNotMatch(partial, /Drafting/);
    assert.match(partial, zh ? /部分内容.*Draft/s : /Partial.*Draft/s);
    await store.more();
    assert.ok(calls[1]!.tail! > calls[0]!.tail!);
    store.receive({ stream: 1, change: { seq: 10, upsert: [], remove: [] } });
    assert.deepEqual(calls[2], calls[1]);
    flush();
    assert.match(await render(store, lang), /Original words.*actual.*Draft/s);
  });
}

test("a repository typed into the task form takes the registration's workspace or none, and keeps the draft's only for a name no registration has", () => {
  const repos = [{ name: "garden", folder: "/g", line: "trunk", workspace: "w" }, { name: "plain", folder: "/p", line: "main" }];
  assert.deepEqual(typedRepository(repos as never, "garden", "old"), { repository: "garden", workspace: "w", folder: "/g", branch: "trunk" });
  assert.deepEqual(typedRepository(repos as never, "plain", "w"), { repository: "plain", workspace: undefined, folder: "/p", branch: "main" });
  assert.deepEqual(typedRepository(repos as never, "elsewhere", "kept"), { repository: "elsewhere", workspace: "kept", folder: undefined, branch: undefined });
});
