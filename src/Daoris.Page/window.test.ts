import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { configureBridge, IpcErrorCodes, ShenoraError } from "@shenora/react";
import { connect } from "./src/core/host.ts";
import { Store } from "./src/core/store.ts";
import * as navigation from "./src/core/navigation.ts";
import * as branches from "./src/core/branches.ts";
import { change, recast } from "./src/core/settings.ts";
import { quotaWindow } from "./src/core/quota.ts";
import { setLanguage as searchLanguage } from "./src/core/translate.ts";
import { Actions } from "./src/core/press.ts";
import { steering, typedRepository } from "./src/core/tasks.ts";
import { attach } from "./src/core/materials.ts";
import { entriesOf } from "./src/assistant/entries.ts";
import { answer } from "./src/core/pressing.ts";
import { formOf } from "./src/core/queue.ts";
import { readPosition } from "./src/core/seen.ts";
import { blocks as sample } from "./src/gallery/displays.ts";
import { row } from "./src/gallery/row.ts";
import { fixture, openFixture } from "./src/gallery/rows.ts";
import { components } from "./vite.config.ts";
import type { DisplayBlock, OpenRequest, PressReply, PressRequest, RoleCast, Row, WindowStatus } from "./src/gen/views.ts";

// Rendering here needs neither the page's config nor its pre-bundled dependencies. Without them this server keeps no cache,
// so there is none to delete afterwards and none that a gallery beside it could be served from.
async function loadWindow() {
  const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components,
    optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  try {
    const { Window } = await vite.ssrLoadModule("/src/places/window.tsx");
    const { ReviewCard, HandoffCard } = await vite.ssrLoadModule("@daoris/ui/conversation");
    const { Directory } = await vite.ssrLoadModule("/src/organisms/directory.tsx");
    const { OpeningFields } = await vite.ssrLoadModule("/src/organisms/opening.tsx");
    const { Casting } = await vite.ssrLoadModule("/src/organisms/setting/casting.tsx");
    const { DiffView } = await vite.ssrLoadModule("/src/atoms/diff.tsx");
    const { setLanguage, ui } = await vite.ssrLoadModule("/src/core/translate.ts");
    const { AccountDraft } = await vite.ssrLoadModule("/src/organisms/accounts.tsx");
    const { Blocks } = await vite.ssrLoadModule("/src/molecules/display/blocks.tsx");
    const { displays } = await vite.ssrLoadModule("/src/core/display.ts");
    return { Window, Directory, OpeningFields, ReviewCard, HandoffCard, Casting, DiffView, AccountDraft, Blocks, displays, setLanguage, ui };
  } finally { await vite.close(); }
}
const { Window, Directory, OpeningFields, ReviewCard, HandoffCard, Casting, DiffView, AccountDraft, Blocks, displays, setLanguage, ui } = await loadWindow();

test("an accepted transfer stays still while live work keeps its clock", () => {
  const card = (state: string) => renderToStaticMarkup(createElement(HandoffCard, { handoff: {
    id: "transfer", title: "Outing", state, at: Date.now() - 120000,
    from: { id: "w", kind: "agent", name: "Writer" }, to: { id: "r", kind: "agent", name: "Reader" },
  } }));
  assert.match(card("working"), /role="timer"/);
  assert.doesNotMatch(card("accepted"), /role="timer"|data-moving=/);
});

test("a settled review leaves the answer in sight, while changes are visible immediately", () => {
  const card = (state: string) => renderToStaticMarkup(createElement(ReviewCard, { review: {
    id: "r", from: { id: "agent/1", kind: "agent", name: "Reader", model: "Spring" }, subject: "Outing", state, summary: "Checked the time", findings: [],
  } }));
  const passed = card("passed");
  assert.match(passed, /aria-expanded="false"/);
  assert.match(passed, /Spring/);
  assert.doesNotMatch(passed, /Checked the time/);
  assert.match(card("changes"), /Checked the time/);
});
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
const context = async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0 });

async function snapshot(place: string, rows: Row[], invoke?: ConstructorParameters<typeof Store>[3], initial = status) {
  const store = new Store(async request => ({ status: initial, snapshot: { place: request.place, seq: 1, rows } }),
    paint => paint(), context, invoke);
  await store.open({ place });
  return store;
}

test("a place found far back is read to by name, and later pages keep what it brought", async () => {
  const calls: OpenRequest[] = [];
  const lines = Array.from({ length: 90 }, (_, n) => row("line/" + n, "entry"));
  const store = new Store(async request => {
    calls.push(request);
    const from = Math.min(90 - (request.tail ?? 50), request.anchor ? lines.findIndex(line => line.id === request.anchor) : 90);
    const shown = lines.slice(from);
    const children = [row("earlier", "earlier"), row("new", "new"), ...shown];
    return { status, snapshot: { place: request.place, seq: 1, rows: [session, ...children, row(page, "page", { children: children.map(r => r.id) })] } };
  }, f => f(), context);
  await store.open({ place: id });
  store.reading(id).row = "line/80";
  assert.ok(await store.reach("line/10"));
  assert.equal(calls[1]!.anchor, "line/10");
  assert.ok(store.read().rows.has("line/10"));
  // The button above and the mark between are no lines, so the tail holds still however often the place is opened.
  assert.equal(store.reading(id).tail, 80);
  await store.open({ place: id });
  assert.deepEqual([calls[2]!.tail, store.reading(id).tail], [80, 80]);
});

test("a native panel follows changes and withdrawal without leaving Home", async () => {
  const panel = row("panel/gallery", "panel", { version: 2, panel: { title: "Field report", summary: "Cherry", blocks: [] } });
  const store = await snapshot("home", [list, session, row("place/home", "page"), row("panels","panels", { children: [panel.id] }), panel]);
  const html = () => renderToStaticMarkup(createElement(Window, { store }));
  assert.match(html(), /Cherry/, "where the page keeps its room a panel comes out by itself");
  store.choosePane(null);
  assert.doesNotMatch(html(), /Cherry/, "and stays away once the person put it away");
  store.choosePane({ tab: "displays" });
  assert.match(html(), /Field report.*Cherry/s);
  store.receive({ stream: 1, change: { seq: 2, upsert: [{ ...panel, version: 3,
    panel: { title: "Field report", summary: { "*": "Apricot", "zh-Hans": "杏" }, blocks: [] } }], remove: [] } });
  assert.match(html(), /Apricot/);
  assert.doesNotMatch(html(), /Cherry/);
  store.receive({ stream: 1, change: { seq: 3, upsert: [], remove: [panel.id] } });
  assert.doesNotMatch(html(), /Field report/);
});

test("everything added stands in one catalogue with a switch of its own, and what each does now is one link away", async () => {
  const store = await gallery("settings-extensions");
  const html = () => renderToStaticMarkup(createElement(Window, { store }));
  setLanguage("en");
  for (const words of ["Tidy", ui("plugins.changed"), "Search notes", "node serve.js", "Journal", ui("extensions.displays"),
    "It could not reach the greenhouse.", ui("extensions.restart")])
    assert.ok(html().includes(words), words);
  const on = (name: string) => {
    const [input] = new RegExp(`<input[^>]*aria-label="${name}"[^>]*>`).exec(html()) ?? [];
    return input && / role="switch"/.test(input) && / checked=""/.test(input);
  };
  assert.equal(on(ui("plugins.use", { name: "Tidy" })), true);
  assert.equal(on(ui("plugins.use", { name: "Almanac" })), false);
  await store.editor.visit("extensions", { key: "display/journal" });
  // The person sees a service at work, what it holds up and what it says it can do and does not, with nothing of its own on screen.
  for (const words of ["24 entries kept.", "act.plant@1", "act.prune@1", "session.closed@1", ui("extensions.elsewhere"), ui("extensions.openDisplay")])
    assert.ok(html().includes(words), words);
  await store.extensions.turn("Journal", false);
  await store.editor.visit("extensions");
  assert.equal(on(ui("extensions.use", { name: "Journal" })), false);
  assert.ok(html().includes(ui("extensions.done.disable", { name: "Journal" })), "the press is answered beside the extension it changed");
});

test("a plugin's blocks draw in the reader's language, and one without a renderer is told until somebody adds it", () => {
  const html = (blocks: DisplayBlock[]) => renderToStaticMarkup(createElement(Blocks, { blocks, visit: () => {} }));
  setLanguage("zh-Hans");
  const chinese = html(sample);
  setLanguage("en");
  assert.match(chinese, /已播种.*植物.*今晚有霜冻.*雨正从西边过来/s);
  const drawn = html(sample);
  assert.match(drawn, /<h3[^>]*>March<\/h3>.*<strong>greenhouse<\/strong>.*href="#session\/4"/s);
  assert.doesNotMatch(drawn, /could not be/);
  assert.ok(drawn.includes(ui("display.asText", { kind: "garden.weather-map" })));
  const unread = html([{ kind: "table", data: { columns: [{ title: "One" }], rows: [{ cells: ["seen", "hidden"] }] } }]);
  assert.ok(unread.includes(ui("display.unreadable", { kind: "table" })) && unread.includes("hidden"));
  const remove = displays.add("garden.weather-map", { read: (data: { zoom: number }) => data.zoom, Draw: ({ value }: { value: number }) => `zoom ${value}` });
  assert.match(html(sample.slice(-1)), /^zoom 3$/);
  remove();
  assert.match(html(sample.slice(-1)), /Rain is moving in/);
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
  const count = (text: string) => renderToStaticMarkup(createElement(DiffView, { patch: text, send: { label: "Send", run() {} } })).match(/data-kind=/g)?.length;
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
  const markup = () => renderToStaticMarkup(createElement(Window, { store }));
  const toggle = () => markup().match(/<button\b[^>]*data-command="inspect"[^>]*>/)?.[0] ?? "";
  assert.match(toggle(), /aria-expanded="true"/, "the overview opened with the session");
  store.choosePane();
  assert.match(toggle(), /aria-expanded="false"/);
  store.actions.edit(id, { text: "unfinished" });
  store.choosePane({ tab: "file", path: "a.md" });
  store.choosePane({ tab: "changes", path: "a.md" });
  assert.match(toggle(), /aria-expanded="true"/);
  assert.equal(markup().match(/id="beside"/g)?.length, 1);
  assert.equal(markup().match(/id="inspector"/g)?.length, 1, "the reader sits inside the column");
  await store.open({ place: "home" });
  assert.equal(store.pane(), null, "the overview stayed closed on leaving the reader");
  await store.open({ place: id });
  assert.equal(store.pane()?.tab, "changes");
  await store.actions.sendLines(session, "a.md", "+changed");
  assert.deepEqual(sent.at(-1)?.payload, { text: "a.md\n+changed" });
  assert.equal(store.actions.draft(id).text, "unfinished");
});

test("a list entry says its title and what it is at, and its first words stay on Home", async () => {
  const latest = "Composed material the agent was given\nwith every line of it";
  const titled = { ...session, text: "Plant the beds", who: "orchard · apple", latest, signal: "live" } as Row;
  const html = markup(await snapshot("home", [titled, list], async () => ({ retryable: false }))), side = listed(html);
  inOrder(side, `data-row="${id}"`, `title="Plant the beds\nWorking"`, ">Plant the beds<");
  assert.ok(!side.includes(">Working<"), "the activity mark and tooltip leave the title on one line");
  assert.ok(!side.includes("Composed material"), "its first words are not part of its name or tooltip");
  assert.ok(html.includes(latest.split("\n")[0]!), "Home still shows them");
  const result = { text: "Never show this obsolete timetable", number: 1, overtaken: { key: "views.result.changed" } };
  const pending = { ...titled, kind: "task", task: { result } } as unknown as Row;
  const home = markup(await snapshot("home", [pending, list], async () => ({ retryable: false })));
  assert.ok(!home.includes(result.text));
  assert.ok(home.includes(ui("views.result.changed")));
});

test("the opening carries the request to start or just records the work for later", async () => {
  const calls: PressRequest[] = [];
  const { actions, tasks } = new Store(assert.fail, f => f(), context, async request => {
    calls.push(request);
    return { retryable: false, taskId: "42" };
  });
  const draft = { branch: "next", folder: "/work", repository: "garden", title: "Label", text: "  {原文}\n" };
  actions.edit("home", draft);
  await tasks.open(4, true);
  actions.edit("home", { ...draft, role: "editor" });
  await tasks.open(5, false);
  const words = { title: draft.title, brief: draft.text, repository: "garden" };
  assert.deepEqual(calls.map(c => [c.row, c.verb, JSON.parse(JSON.stringify(c.payload))]), [
    ["home", "open", { ...words, start: true }], ["home", "open", { ...words, role: "editor" }],
  ]);
});

test("a task's form shows no folder row, and a stale destination in the draft is replaced by the registration's", async () => {
  const home = row("place/home", "home", { children: ["map/garden"] });
  const garden = row("map/garden", "repository", { repository: { name: "garden", folder: "/work/garden", line: "trunk", workspace: "w" } });
  const store = await snapshot("home", [home, garden], async () => ({ retryable: false }));
  store.actions.edit("home", { repository: "garden", folder: "/stale", branch: "old" });
  const markup = renderToStaticMarkup(createElement(Window, { store }));
  const options = renderToStaticMarkup(createElement(OpeningFields, { store }));
  // The title waits in the task's options, so the page has the words alone.
  assert.match(markup, new RegExp(`data-command="opening"[^>]*>.*?${ui("tasks.options")}`, "s"));
  assert.doesNotMatch(markup, new RegExp(ui("tasks.title")));
  assert.match(options, new RegExp(ui("tasks.title") + "<"));
  for (const html of [markup, options]) {
    assert.doesNotMatch(html, new RegExp(ui("folder") + "</"));
    assert.doesNotMatch(html, /\/stale/);
  }
});

test("the person's words alone open plain work: nothing left empty is sent and no claim follows", async () => {
  const sent: { verb: string; payload: unknown }[] = [];
  const home = row("place/home", "home");
  const store = await snapshot("home", [home], async request => {
    sent.push({ verb: request.verb, payload: request.payload });
    return { retryable: false, taskId: "42" };
  });
  store.actions.edit("home", { title: " ", role: "", repository: "", text: "帮我写读书会通知" });
  const markup = renderToStaticMarkup(createElement(Window, { store }));
  assert.ok(markup.includes(ui("brief")) && markup.includes("du-prompt-send"));
  assert.ok(!markup.includes(ui("tasks.inherits")), "ordinary requests have no branch requirements");
  assert.ok(!markup.includes(">" + ui("tasks.later") + "<"), "without a repository the work starts by itself, so there is nothing to save for later");
  const [words, options] = [ui("brief"), `data-command="opening"`].map(part => markup.indexOf(part));
  assert.ok(words >= 0 && options > words, "the title is an option, after the words");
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

test("picked files join the opening by name, one that could not be kept is named instead of dropped, and only the unchanged draft is cleared", async () => {
  const sent: unknown[] = [], replies: PromiseWithResolvers<PressReply>[] = [];
  const store = await snapshot("home", [row("place/home", "home")],
    async request => {
      if (request.verb === "keep") return { retryable: false, refusal: { words: { key: "views.badFile" } } };
      const reply = Promise.withResolvers<PressReply>();
      sent.push(JSON.parse(JSON.stringify(request.payload)));
      replies.push(reply);
      return reply.promise;
    });
  const { actions } = store;
  actions.edit("home", { text: "Write the bulletin" });
  await attach(actions, "home", [file("tide.csv", "day,high\n1,2.1\n"), file("note.txt", ""), file("bad.bin", new Uint8Array([0xff, 0xfe, 0x00]))]);
  const markup = await render(store, "en");
  for (const words of ["tide.csv", "note.txt", ui("materials.empty"), "bad.bin", ui("materials.unreadable")])
    assert.ok(markup.includes(words), words);
  const old = file("tide.csv", "old");
  const pending = Promise.withResolvers<ArrayBuffer>();
  old.arrayBuffer = () => pending.promise;
  const earlier = attach(actions, "home", [old]);
  await attach(actions, "home", [file("tide.csv", "day,high\n1,2.3\n")]);
  pending.resolve(new TextEncoder().encode("old").buffer);
  await earlier;
  const given = [{ name: "tide.csv", text: "day,high\n1,2.1\n" }, { name: "note.txt", text: "" }, { name: "tide (2).csv", text: "old" }, { name: "tide (3).csv", text: "day,high\n1,2.3\n" }];
  assert.deepEqual(actions.draft("home").materials?.toSorted((a, b) => given.findIndex(({ name }) => name === a.name) - given.findIndex(({ name }) => name === b.name)), given,
    "files that share a name are all there, whichever was read first");
  assert.ok((await render(store, "en")).includes("bad.bin"), "a later pick leaves what failed before it in sight");
  actions.edit("home", { unreadable: undefined, materials: given });
  const first = store.tasks.open(1, true);
  replies[0].resolve({ retryable: false, taskId: "7" });
  await first;
  assert.deepEqual(sent[0], { brief: "Write the bulletin", materials: given });
  assert.equal(actions.draft("home").materials, undefined);
  await attach(actions, "home", [file("tide.csv", "x")]);
  actions.edit("home", { text: "Second" });
  const second = store.tasks.open(2, true);
  await attach(actions, "home", [file("late.txt", "y")]);
  replies[1].resolve({ retryable: false, taskId: "8" });
  await second;
  assert.deepEqual(actions.draft("home").materials?.map(m => m.name), ["late.txt"], "what was sent is gone and what came since stays");
});

test("quick search finds prior work by its evidence and project", async () => {
  const card = (id: string, workspace: string, text: string) => row(id, "task", {
    text: "Exhibit card", task: { workspace, repository: "", role: "editor", revision: 2,
      brief: "Prepare admission", notes: [{ author: { key: "views.entry.console" }, text: "Use the corrected copy" }],
      lessons: [], materials: [{ name: "programme.txt", text: "White Camellia", revision: 1 }],
      result: { text, writer: "5", changes: 1, number: 1, reading: false } },
  });
  const store = await snapshot("home", [entries("task/1", "task/2"), row("place/home", "page"), card("task/1", "north", "JR-471"), card("task/2", "south", "JR-740")]);
  for (const text of ["jr-471", "north corrected", "admission north", "camellia north", "north programme.txt"])
    assert.deepEqual(navigation.find(store.read(), text).groups.flatMap(g => g.entries.map(entry => entry.id)), ["task/1"], text);
});

test("a task shows each file in its version, names the one a new pick replaces and gives its result as a file", async () => {
  const materials = [{ name: "tide.csv", text: "day,high\n1,2.1\n", revision: 2 }, { name: "note.txt", text: "Moon", revision: 1 },
    { name: "harbour.docx", text: "", revision: 3, file: { name: "harbour.docx", path: "attachments/1/harbour.docx", bytes: 512 } }];
  const open = request({ text: "Tide bulletin", acts: ["redirect"] }, { materials, revision: 3, talk: { row: "task/a", verb: "redirect" },
    result: { text: "High tide 2.1 m", writer: "5", changes: 0, number: 1, reading: false } });
  const store = await snapshot("task/a", [entries("task/a"), open, row("place/task/a", "page")]);
  store.actions.edit("task/a", { text: "Use the new table" });
  await attach(store.actions, "task/a", [file("tide.csv", "day,high\n1,2.4\n")]);
  setLanguage("en");
  store.choosePane({ tab: "work" });
  const html = markup(store);
  for (const words of ["Moon", ui("materials.revision", { number: "1" }), ui("materials.replaces", { number: "2" }), "harbour.docx", ui("materials.revision", { number: "3" })])
    assert.ok(html.includes(words), words);
  assert.ok(html.includes(`download="Tide bulletin.txt"`) && html.includes("data:text/plain;charset=utf-8," + encodeURIComponent("High tide 2.1 m")));
  assert.deepEqual(JSON.parse(JSON.stringify(steering("redirect", store.actions.draft("task/a")))),
    { text: "Use the new table", materials: [{ name: "tide.csv", text: "day,high\n1,2.4\n" }] });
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
    store.actions.edit("home", destination);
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

test("settings search and the palette name a setting by the same words, and find it by the value it replaced", async t => {
  const store = await gallery("settings");
  store.actions.edit("settingsSearch", { scope: "workspaces/garden" });
  await store.editor.visit("all", { key: "defaults" });
  assert.ok(!navigation.find(store.read(), "Save settings").links.some(l => l.target === "write"));
  t.after(() => searchLanguage("en"));
  for (const [language, group, name, here] of [["en", "Every role", "Instructions", "Set here"], ["zh-Hans", "所有角色", "工作说明", "在此设置"]] as const) {
    searchLanguage(language);
    const page = await render(store, language);
    for (const words of [group, name, here, "春天"]) assert.ok(page.includes(words), words);
    const found = navigation.find(store.read(), "@modified " + name).links;
    assert.deepEqual(found, [{ title: group + " · " + name, target: "setting/defaults.instructions", place: "settings" }]);
    assert.ok(navigation.find(store.read(), "machine.json autumn").links.some(l => l.target === found[0]!.target));
  }
});

test("a refused switch leaves both the visible scope and its workspace as the next save's refresh target", async () => {
  const gallery = fixture("settings", f => f());
  await gallery.editor.inspect("repositories/orchard", "garden");
  const visible = gallery.read().settings!;
  const target = { scope: "repositories/orchard", workspace: "garden" };
  const reads: unknown[] = [];
  const store = new Store(async () => ({ status, snapshot: { place: "settings", seq: 1, rows: [] } }),
    f => f(), context, async ({ verb, payload }) => {
      if (verb === "read") {
        reads.push(payload);
        if ((payload as typeof target).scope === target.scope) return { retryable: false, settings: visible };
      }
      return { retryable: false, refusal: { words: { key: "views.denied" }, text: "invalid a/b" } };
    });
  await store.open({ place: "settings" });
  store.actions.edit("settingsSearch", target);
  await store.editor.visit("all");
  assert.match(renderToStaticMarkup(createElement(Window, { store })), RegExp(ui("workspace") + "</label>.*<button[^>]*>(?:(?!</button>).)*garden", "s"));
  await store.editor.inspect({ scopeKind: "workspace", name: "a/b" });
  store.actions.reconcile(new Map());
  assert.equal(store.read().settings, visible);
  assert.match(await render(store, "en"), /invalid a\/b/);
  store.editor.begin(change(visible, visible.settings.find(r => r.key === "defaults.instructions")));
  await store.editor.save();
  assert.deepEqual(reads.at(-1), target);
});

test("Permissions keeps the gate's verdict beside the choice and shows each recorded grant ending in both languages", async () => {
  const store = await gallery("settings-permissions");
  for (const [language, verdict, revoked] of [["en", "In effect: Deny", "Revoked"], ["zh-Hans", "实际生效：拒绝", "已撤销"]] as const) {
    await store.editor.visit("permissions", { role: "builder" });
    assert.match(await render(store, language), RegExp("publish.*" + verdict + ".*act\\.pub\\*.*/work/limits\\.json", "s"));
    await store.editor.inspect(undefined, undefined, { permissionRole: "builder", requestKind: "act.publish@1" });
    assert.match(renderToStaticMarkup(createElement(Window, { store })), RegExp("value=\"act\\.publish@1\".*" + verdict, "s"));
    await store.editor.visit("permissions", { key: "history" });
    const history = await render(store, language);
    assert.ok(history.includes(revoked) && history.includes("#52") && history.includes("builder"));
  }
});

test("permission history keeps ending order across out-of-order arrivals and a late update", async () => {
  const store = await gallery("settings-history");
  const receipt = (card: number, ending: number, version = ending) => row("receipt/" + card, "receipt", {
    version, evidence: { seq: ending }, receipt: { card: { ...status.asks[0], seq: card },
      state: "allowed" as const, outcome: { key: "views.allowedOnce" }, revocations: [], retained: [] },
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

test("a quota window reads as its length, with the allowance or model only where one of them tells two apart", t => {
  t.after(() => searchLanguage("en"));
  for (const [language, five, week, half] of [["en", "5 hours", "7 days", "1 hour 30 minutes"], ["zh-Hans", "5 小时", "7 天", "1 小时 30 分钟"]] as const) {
    searchLanguage(language);
    assert.equal(quotaWindow({ period: { minutes: 300, allowance: "garden" } }), five);
    assert.equal(quotaWindow({ period: { minutes: 10080, allowance: "garden" } }, true), "garden · " + week);
    assert.equal(quotaWindow({ period: { minutes: 90 } }), half);
    assert.equal(quotaWindow({ period: { minutes: 10080, model: "summer" } }), week + " · summer");
    assert.equal(quotaWindow({ window: "monthly" }), "monthly");
  }
});

test("Account edits show a driver's own variables in the system's spelling", () => {
  const text = JSON.stringify([{ name: "day", env: { Profile: "other", PROFILE: "right", PATH: "unrelated", Route: "alias", ROUTE: "shadowed" } }]);
  const form = (ignoreCase: boolean) => renderToStaticMarkup(createElement(AccountDraft, {
    provider: { variables: [ignoreCase ? "ROUTE" : "PROFILE"], ignoreCase, sites: [] }, index: 0, text, edit: assert.fail,
  }));
  assert.match(form(false), /value="right"/);
  assert.doesNotMatch(form(false), /value="other"|value="unrelated"/);
  assert.match(form(true), /value="alias"/);
});

test("an account moved to another system leaves the folders of the first behind and keeps the rest", () => {
  const sites = [{ id: "", name: "Meadowland" }, { id: "hill:1", name: "Hill: Garden" }];
  const text = JSON.stringify([{ name: "day", env: { HOME_HERE: "/accounts/day", PATH: "/tools", ROUTE: "kept" } }]);
  let saved: { site?: string; env: object }[] = [];
  const draw = (text: string, provider: object) => AccountDraft({ provider: { provider: "Meadow", homeVariable: "HOME_HERE", variables: ["PATH", "ROUTE"],
    siteHome: "~/.meadow", sites, ...provider }, index: 0, text, edit: (text: string) => { saved = JSON.parse(text); }, pick: assert.fail });
  const find = (node: any): any => Array.isArray(node) ? node.map(find).find(Boolean) : node?.props && (node.props.options ? node : find(node.props.children));
  const choice = find(draw(text, {}));
  assert.deepEqual(choice.props.options.map((option: { value: string }) => option.value), ["", "hill:1"]);
  choice.props.onValueChange("hill:1");
  assert.deepEqual(saved, [{ name: "day", env: { ROUTE: "kept" }, site: "hill:1" }]);
  const there = find(draw(JSON.stringify(saved), {}));
  there.props.onValueChange("");
  assert.equal(saved[0]!.site, undefined);

  setLanguage("en");
  const html = (text: string, provider = {}) => renderToStaticMarkup(draw(text, provider));
  assert.ok(html(JSON.stringify([{ name: "day", env: {}, site: "hill:1" }])).includes(ui("accounts.siteHomeHelp", { home: "~/.meadow" })));
  assert.ok(!html(text, { sites: [] }).includes(ui("accounts.site")), "one system leaves nothing to choose");
  assert.match(html(JSON.stringify([{ name: "day", env: {}, site: "gone:1" }]), { sites: [] }), /gone:1/);
});

test("Accounts draws every driver the row carries, each by what its driver can do", async () => {
  const store = await gallery("settings-accounts");
  const providers = store.read().rows.get("accounts")!.providers!;
  assert.ok(providers.length > 2, "the example assumes no number of drivers");
  setLanguage("en");
  const html = renderToStaticMarkup(createElement(Window, { store }));
  for (const { provider, accounts } of providers) {
    assert.ok(html.includes(provider + " · " + accounts.length), provider);
    for (const account of accounts) assert.ok(html.includes('data-command="account/' + provider + '/' + account.name + '"'));
  }
  assert.equal(html.split(ui("accounts.noDriver")).length - 1, providers.filter(p => p.problem).length);
  assert.equal(html.split(ui("accounts.noSignIn")).length - 1, providers.flatMap(p => p.accounts).filter(a => a.phase === "noSignIn").length);
  assert.ok(html.includes(ui("accounts.returned")), "a page that cannot come back leaves no way to finish");
  assert.ok(html.includes("Hill: Garden"), "an account does not say where it runs");
  store.actions.edit("settingsSearch", { text: "Orchard" });
  const filtered = renderToStaticMarkup(createElement(Window, { store }));
  assert.ok(filtered.includes('data-command="account/Meadow/night"'));
  assert.ok(!filtered.includes('data-command="account/Meadow/day"'), "a search picks one identity even among accounts with the same provider");
  store.actions.edit("settingsSearch", { text: "", provider: "Grove" });
  const justOne = renderToStaticMarkup(createElement(Window, { store }));
  assert.ok(justOne.includes('data-command="account/Grove/extra"') && !justOne.includes('data-command="account/Meadow/day"'));
  await store.editor.reach("account/Meadow/day");
  assert.ok(renderToStaticMarkup(createElement(Window, { store })).includes('data-command="account/Meadow/day"'));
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

const settingOf = (store: Store, key: string) => store.read().settings!.settings.find(r => r.key === key)!;
/// A change that reaches the file without this window, from what the file held when the window last read it.
const elsewhere = (store: Store, key: string, value: string) =>
  store.actions.query("settings", 1, "write", change(store.read().settings!, settingOf(store, key), value));

test("words being typed outlive changes to the rest of the file, and a change to their own setting asks first", async () => {
  const store = await gallery("settings-roles"), { actions, editor } = store, key = "roles.builder.instructions";
  const type = (words: string) => {
    editor.begin(change(store.read().settings!, settingOf(store, key)));
    editor.edit({ text: JSON.stringify(words) });
  };
  const changed = /changed while you were editing/;
  type("Mine");
  await elsewhere(store, "defaults.askSeconds", "60");
  await editor.inspect();
  assert.doesNotMatch(await render(store, "en"), changed);
  await editor.save();
  assert.equal(settingOf(store, key).effective.value, "Mine");
  assert.equal(settingOf(store, "defaults.askSeconds").effective.value, "60");
  assert.equal(actions.draft("settings").scope, undefined);

  type("Mine again");
  await elsewhere(store, key, '"Theirs"');
  // The press comes before the window hears of the other change, so the writer has to refuse it.
  await editor.save();
  assert.equal(settingOf(store, key).effective.value, "Theirs");
  assert.equal(actions.draft("settings").text, '"Mine again"');
  const page = await render(store, "en");
  assert.match(page, changed);
  assert.match(page, /Theirs/);
  assert.match(renderToStaticMarkup(createElement(Window, { store })), /<button[^>]*aria-disabled="true"[^>]*>(?:(?!<\/button>).)*Save/);
  editor.keep();
  await editor.save();
  assert.equal(settingOf(store, key).effective.value, "Mine again");
});

test("choices pressed before the first answer are all saved, and the last of several for one setting stays", async () => {
  const store = await gallery("settings"), { editor } = store, theme = settingOf(store, "general.theme");
  await Promise.all([editor.choose(theme, '"dark"'), editor.choose(settingOf(store, "general.layout"), '"wide"'),
    editor.choose(theme, '"system"'), editor.choose(theme, '"dark"')]);
  assert.deepEqual(["theme", "layout"].map(name => settingOf(store, "general." + name).effective.value), ["dark", "wide"]);
  assert.match(await render(store, "en"), /Page width\s+Saved/);
});

test("a choice for an action is refused once the action is no longer the one shown", async () => {
  const store = await gallery("settings-permissions"), key = "roles.builder.doors.publish";
  await elsewhere(store, "doors.publish", '{"kind":"act.own.write@1","is":"own"}');
  await store.editor.choose(settingOf(store, key), '"allow"');
  assert.equal(settingOf(store, key).effective.value, "ask");
  assert.match(await render(store, "en"), /changed before this was saved/);
});

test("a draft left behind says so wherever the person goes, and leads back to its place", async () => {
  const store = await gallery("settings-roles"), { actions, editor } = store;
  editor.begin(change(store.read().settings!, settingOf(store, "roles.builder.instructions")));
  await editor.visit("general");
  assert.doesNotMatch(await render(store, "en"), /Unsaved change/, "an editor nobody typed in is no loss");
  await editor.visit("roles", { key: "builder" });
  editor.edit({ text: '"Mine"' });
  assert.doesNotMatch(await render(store, "en"), /Unsaved change/);
  for (const [kind, at] of [["general", {}], ["accounts", {}], ["roles", { key: "lead" }], ["all", { key: "roles.builder" }]] as const) {
    await editor.visit(kind, at);
    assert.match(await render(store, "en"), /Unsaved change · builder · Instructions/, kind);
  }
  await editor.resume();
  assert.equal(actions.draft("settingsSearch").key, "builder");
  assert.match(await render(store, "en"), /Mine/);
});

test("the whole file shows its read-only rules and, once it changes, the newer text exactly", async () => {
  const store = await gallery("settings-all"), view = store.read().settings!;
  view.excluded = [{ file: view.selected.file, path: "plugins.garden.rules", value: '{"act.pick@1":false}' }];
  store.editor.begin(change(view));
  store.editor.edit({ text: "my draft" });
  const editing = await render(store, "en");
  for (const words of ["plugins.garden.rules", "act.pick@1", view.selected.file]) assert.ok(editing.includes(words), words);
  view.text = '{"doors":{"post": 9007199254740993}}';
  view.hash = view.activeHash = "newer";
  const html = await render(store, "en");
  assert.match(html, /my draft.*post&quot;: 9007199254740993/s);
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
  await store.open({ place: "settings" });
  await store.editor.visit("all");
  store.editor.begin(change(store.read().settings!));
  store.editor.edit({ text: "my draft" });
  hash = "newer";
  store.receive({ stream: 1, change: { seq: 2, upsert: [{ ...view, version: 3 }], remove: [] } });
  await store.editor.save();
  assert.equal(store.actions.draft("settings").replaces, "old");
  const html = await render(store, "en");
  for (const text of ["my draft", "newer", "stale hash"]) assert.ok(html.includes(text), text);
});

test("only a focused, uncovered foot reports a visible position and a new manual mark survives that visit", () => {
  const nav = { position: 47, seen: 35, completed: 46, unread: true, archived: false, muted: false, pinned: false };
  const visible = { focused: true, visible: true, foot: true, ready: true };
  for (const flag of Object.keys(visible))
    assert.equal(readPosition(nav, { ...visible, [flag]: false }), undefined);
  assert.equal(readPosition(nav, visible), 47);
  assert.equal(readPosition({ ...nav, seen: 47 }, visible), undefined);
  assert.equal(readPosition({ ...nav, marked: 50 }, visible), undefined);
  assert.equal(readPosition({ ...nav, marked: 50, position: 52 }, visible), undefined);
  assert.equal(readPosition({ ...nav, position: 52, completed: 51 }, visible), 52);
  assert.equal(readPosition({ ...nav, marked: 50 }, visible, 50), 47);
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
  const store = await snapshot(id, [list, current, row(page, "page")]);
  t.after(() => searchLanguage("en"));
  for (const language of ["en", "zh-Hans"]) {
    searchLanguage(language);
    setLanguage(language);
    const html = markup(store), text = plain(html);
    const words = language === "en" ? ["Unreported", "thorough", "Muted", "Working"] : ["未报告", "thorough", "已静音", "工作中"];
    assert.ok(html.includes(`aria-label="${words[2]}"`), "the sidebar marks a muted conversation with a labelled bell");
    for (const word of [words[0], words[1], words[3]]) assert.ok(text.includes(word), word);
    assert.equal(navigation.find(store.read(), words.join(" ")).groups.length, 1);
  }
});

test("the palette finds task ids and the controls offered here, even while an approval covers Send", () => {
  const current = { ...session, acts: ["stop", "send", "interrupt"] };
  const task = row("task/oak", "task", { text: "Plant another tree (#oak)" });
  const screen = { place: id, rows: new Map([list, current, task].map(r => [r.id, r])), status };
  assert.equal(navigation.find(screen, "TREE oak").links[0]?.place, task.id);
  assert.equal(navigation.find(screen, "Stop").links[0]?.target, "stop");
  assert.equal(navigation.find(screen, "Send").links[0]?.target, "send");
  assert.equal(navigation.find(screen, "Interrupt").links[0]?.target, "interrupt");
  assert.deepEqual(navigation.find(screen, "Resume").links, []);
  const held = { ...status, asks: [{ ...status.asks[0], session: "7" }] };
  assert.deepEqual(navigation.find({ ...screen, status: held }, "Send").links, []);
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
  store.receive({ stream: 1, change: { seq: 3, upsert: [], remove: [id] } });
  assert.equal(store.read().place, id);
  assert.equal(store.read().rows.get(id)?.latest, "new");
});

test("an open that still belongs to the previous stream waits for a new status or a retry", async () => {
  let opens = 0;
  const next = { ...status, stream: 2, revision: 2 };
  const store = new Store(async ({ place }) => {
    if (++opens > 2) throw Error("unexpected extra request");
    return { status, snapshot: { place, seq: opens, rows: opens === 1 ? [session] : [] } };
  }, paint => paint(), context);
  await store.open({ place: id });
  store.status(next);
  await Promise.resolve();
  assert.equal(opens, 2);
  assert.equal(store.read().rows.get(id), session);
  assert.ok(store.read().refusal);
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
    store.receive({ stream: 2, change: { seq: 11, remove: [id], upsert: [] } });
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

test("changes around an open apply once and in sequence, and a gap asks only for what came after the step held", async () => {
  const calls: OpenRequest[] = [];
  const store = new Store(async request => {
    if (calls.push(request) === 1) return { status, snapshot: { place: id, seq: 1, rows: [list, session] } };
    return { status, snapshot: { place: id, seq: 6, since: 3, rows: [{ ...session, latest: "six" }], gone: ["old"] } };
  }, f => f(), context);
  const send = (seq: number, latest: string) => store.receive({ stream: 1, change: { seq, upsert: [{ ...session, latest }], remove: [] } });
  const opening = store.open({ place: id, tail: 2 });
  send(3, "three");
  send(2, "two");
  await opening;
  const shown = store.read().rows;
  assert.equal(shown.get(id)?.latest, "three");
  send(3, "again");
  assert.equal(store.read().rows, shown);
  send(5, "five");
  send(7, "seven");
  await Promise.resolve();
  assert.deepEqual(calls[1], { ...calls[0], held: { stream: 1, seq: 3 } });
  assert.equal(store.read().rows.get(id)?.latest, "seven");
  assert.equal(store.read().rows.get(list.id), list);
  assert.equal(calls.length, 2);
});

test("the place on screen stays live while another opens, whose reply brings only the rows it lacks", async () => {
  const calls: OpenRequest[] = [], answer = Promise.withResolvers<void>();
  const other = row("session/8", "session", { text: "Ice" }), task = row("task/1", "task", { text: "Prune" });
  const store = new Store(async request => {
    if (calls.push(request) === 1) return { status, snapshot: { place: "home", seq: 4, rows: [list, session, other, task] } };
    await answer.promise;
    return { status, snapshot: { place: id, seq: 6, since: 4, rows: [row(page, "page"), { ...other, latest: "five" }], gone: [task.id] } };
  }, f => f(), context);
  await store.open({ place: "home" });
  const opening = store.open({ place: id });
  store.receive({ stream: 1, change: { seq: 5, upsert: [{ ...other, latest: "five" }], remove: [] } });
  assert.equal(store.read().rows.get(other.id)?.latest, "five");
  store.receive({ stream: 1, change: { seq: 7, upsert: [{ ...other, latest: "seven" }], remove: [] } });
  answer.resolve();
  await opening;
  const { rows } = store.read();
  assert.deepEqual(calls[1]!.held, { stream: 1, seq: 4 });
  assert.equal(store.read().place, id);
  assert.equal(rows.get(id), session);
  assert.equal(rows.has(task.id), false);
  assert.equal(rows.get(other.id)?.latest, "seven");
});

test("a reply with nothing new cannot take back a change that overtook it", async () => {
  const answer = Promise.withResolvers<void>();
  let opens = 0;
  const store = new Store(async ({ place }) => {
    if (++opens === 1) return { status, snapshot: { place, seq: 1, rows: [list, session] } };
    await answer.promise;
    return { status, snapshot: { place, seq: 1, since: 1, rows: [], gone: [] } };
  }, f => f(), context);
  await store.open({ place: "home" });
  const opening = store.open({ place: id });
  store.receive({ stream: 1, change: { seq: 2, upsert: [{ ...session, latest: "two" }], remove: [] } });
  answer.resolve();
  await opening;
  store.receive({ stream: 1, change: { seq: 3, upsert: [], remove: [] } });
  assert.equal(store.read().rows.get(id)?.latest, "two");
  assert.equal(opens, 2);
});

for (const refused of [false, true])
  test("a host that becomes ready during the first open is asked " + (refused ? "again after it refused" : "once"), async () => {
    const answer = Promise.withResolvers<void>();
    const ready = { ...status, revision: 2 };
    let opens = 0;
    const store = new Store(async () => {
      if (++opens === 1) await answer.promise;
      return refused && opens === 1 ? { status: { ...status, ready: false }, refusal: { words: { key: "views.replaying" } } }
        : { status: ready, snapshot: { place: id, seq: 1, rows: [list, session] } };
    }, f => f(), context);
    const opening = store.open({ place: "workspace" });
    store.status(ready);
    answer.resolve();
    await opening;
    assert.equal(store.read().place, id);
    assert.equal(opens, refused ? 2 : 1);
  });

test("Home asks for the machine only while its panel is open", async () => {
  const asked: (boolean | undefined)[] = [];
  const store = new Store(async ({ place, machine }) => {
    asked.push(machine);
    return { status, snapshot: { place, seq: 1, rows: [] } };
  }, f => f(), context);
  await store.open({ place: "home" });
  store.actions.edit("monitor", { kind: "machine" });
  await store.retry();
  await store.open({ place: id });
  await store.open({ place: "home" });
  store.actions.edit("monitor", { kind: "" });
  await store.retry();
  assert.deepEqual(asked, [undefined, true, undefined, true, undefined]);
});

async function render(store: Store, language: string) {
  setLanguage(language);
  return plain(markup(store));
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
  assert.doesNotMatch(await render(store, "en"), /原样/);
  const waiting = await snapshot(place, [list, { ...saved, section: "needsYou" }]);
  const groups = () => navigation.find(waiting.read(), "").groups.map(g => g.key);
  assert.deepEqual(groups(), ["archived"], "A conversation at rest also waits for its next message");
  waiting.status({ ...status, revision: 2, asks: [{ ...status.asks[0]!, session: "7" }] });
  assert.deepEqual(groups(), ["needsYou"]);
  assert.match(await render(waiting, "en"), /原样/);
});

// One request as Views sends it. Who has it, what it waits for and what may be done are already said; the window translates and sends.
const quiet = { ...status, asks: [] };
const agent = (name: string) => ({ key: "views.who", args: { name } });
const you = { key: "views.entry.message" };
const seen = { pinned: false, archived: false, muted: false, unread: false, position: 4, seen: 4 };
const asker = { ...session, text: "Planting calendar", who: "Orchard · Summer", within: "task/a", signal: "you", section: "needsYou",
  question: "Should the greenhouse be in it?\nIt has its own dates.", detail: { key: "views.state.WaitingOnPerson" }, acts: ["send", "interrupt", "stop"] } as Row;
const helper = { ...session, id: "session/9", text: "Planting calendar", who: "Meadow · Spring", within: "task/a", signal: "ok", section: "earlier" } as Row;
const request = (fields: Partial<Row> = {}, task: object = {}) => row("task/a", "task", {
  text: "Planting calendar", detail: { key: "views.now.working", args: { who: "Orchard · Summer" } }, signal: "live", section: "active",
  sessions: [asker.id, helper.id], navigation: seen, ...fields,
  task: { repository: "", role: "writer", brief: "Plan the beds", notes: [], lessons: [], materials: [], blockers: [], steering: [], affected: [],
    targets: [], retrospectives: [], revision: 4, noteCount: 0, passed: 0, coverage: { key: "map.pending" }, branch: "", folder: "", ...task } as never,
});
const step = (n: number, key: string, who: Row["words"], fields: Partial<Row> = {}) =>
  row("task/a/step/" + n, "step", { words: { key: "views.story." + key }, signal: "person", step: { who }, ...fields });
const attention = (...children: string[]) => row("attention", "attention", { children });
const entries = (...children: string[]) => row("sessions", "list", { children, groupBy: "attention" });
const markup = (store: Store) => renderToStaticMarkup(createElement(Window, { store }));
const plain = (html: string) => html.replace(/<[^>]+>/g, " ");
// The three parts of the window: the list, the place on screen and what stands beside it.
const listed = (html: string) => html.slice(html.indexOf("<nav class=\"du-conversation"), html.indexOf("</nav>", html.indexOf("<nav class=\"du-conversation")));
const middle = (html: string) => html.slice(html.indexOf("<main"), html.indexOf("</main>"));
const beside = (html: string) => html.slice(html.indexOf("</main>"));
// A box draws the words it holds once it is in the browser. Before that it tells only whether it holds any.
const boxes = (html: string) => (html.match(/<div[^>]*role="textbox"[^>]*>/g) ?? []).map(box => !box.includes("data-empty"));
const inOrder = (text: string, ...words: string[]) => {
  let from = 0;
  for (const word of words) {
    const found = text.indexOf(word, from);
    assert.ok(found >= 0, `“${word}” is missing or comes too early`);
    from = found + word.length;
  }
};

for (const lang of ["en", "zh-Hans"]) {
  test(lang + " the first open asks for words, and for a role only when the person wants one agent to themselves", async () => {
    const store = await snapshot("home", [entries(), row("place/home", "page", { detail: { key: "home.hint" } })], undefined, quiet);
    const first = await render(store, lang);
    for (const key of ["home.ask", "directory.title"]) assert.ok(first.includes(ui(key)), key);
    for (const key of ["start.options", "scopes", "home.directHint"]) assert.ok(!first.includes(ui(key)), key);
    inOrder(first, ui("directory.title"), ui("tasks.options"));
    assert.ok(!first.includes(ui("press.preview")) && !first.includes(ui("views.needRole")), "the team can start without a role");
    assert.deepEqual(boxes(markup(store)), [false]);
    assert.match(markup(store), /type="file"/);
    store.actions.edit("home", { direct: true, text: "Water the beds" });
    const direct = markup(store);
    inOrder(plain(direct), ui("home.direct"), ui("start.options"));
    assert.doesNotMatch(direct, /data-region="role-picker"/);
    assert.ok(direct.includes("du-prompt-places"), "where one agent works can be chosen");
    assert.deepEqual(boxes(direct), [true], "the words stay where they were typed");
  });

  test(lang + " a finished task tells how it came about, and gives its text before anything else that is known of it", async () => {
    const result = { text: "1 March: sow\n2 March: water", writer: "7", changes: 0, number: 1, reading: false, verdict: { key: "views.review.pass" },
      reader: { session: "9", provider: "Meadow", model: "Spring", fallback: false } };
    const story = [step(1, "asked", you, { text: "Plan the beds" }), step(2, "started", agent("Orchard · Summer"), { step: { who: agent("Orchard · Summer"), target: asker.id } }),
      step(3, "pass", agent("Meadow · Spring"), { step: { who: agent("Meadow · Spring"), target: helper.id } })];
    const store = await snapshot("task/a", [entries("task/a"), asker, helper, ...story,
      request({ detail: { key: "views.now.done" }, signal: "ok", section: "earlier" }, { result }),
      row("place/task/a", "page", { children: story.map(s => s.id) })], undefined, quiet);
    setLanguage(lang);
    store.choosePane({ tab: "work" });
    const html = markup(store), desk = beside(html);
    inOrder(plain(middle(html)), "Plan the beds", "Orchard " + ui("views.story.started"), "Meadow");
    inOrder(plain(desk.replace(/<br\s*\/?>/g, "\n")), ui("views.now.done"), "1 March: sow\n2 March: water", ui("views.review.pass"));
    assert.ok(desk.includes(`download="Planting calendar.txt"`));
    assert.ok(!desk.slice(0, desk.indexOf("1 March")).includes(ui("tasks.writer")), "who wrote it and what ran stay behind the text");
  });

  test(lang + " a permission names who asks and for which task, and gives this computer its own words", async () => {
    const card = { ...status.asks[0]!, session: "7", kind: "act.run@1", action: { key: "door.run" }, input: "npm test", doors: ["shell"],
      choices: [{ key: "once" }, { key: "refuse" }, { key: "always", args: { scope: "machine" } }] };
    const covered = { ...asker, question: undefined, acts: ["stop"] };
    const store = await snapshot("home", [entries("task/a"), covered, request(), attention(), row("place/home", "page")], undefined, { ...status, asks: [card] });
    const text = await render(store, lang);
    inOrder(text, ui("needsYou"), "Orchard", ui("ask.task", { task: "Planting calendar" }), ui("door.run"), "npm test", ui("once"), ui("refuse"), ui("always.machine"));
    assert.ok(!text.includes(ui("always", { scope: "machine" })), "machine is a file's name, not a place the person knows");
  });

  test(lang + " Home keeps what waits, what is under way and what came back apart, with the first words of each result", async () => {
    const waiting = request({ detail: { key: "views.now.asks", args: { who: "Orchard · Summer" } }, signal: "you", section: "needsYou" });
    const done = { ...request({ detail: { key: "views.now.done" }, signal: "ok", section: "earlier" },
      { result: { text: "Sunny until Friday", writer: "4", changes: 0, number: 1, reading: false } }), id: "task/b", text: "Weather" };
    const moving = { ...request(), id: "task/c", text: "Soil log" };
    const alone = { ...helper, id: "session/3", text: "Irrigation", within: undefined, latest: "Pump fixed", detail: { key: "views.state.Done" } };
    const store = await snapshot("home", [entries("task/a", "task/c", "task/b", "session/3"), asker, alone, waiting, done, moving, attention(asker.id),
      row("place/home", "page")], undefined, quiet);
    const text = await render(store, lang), main = text.slice(text.lastIndexOf(ui("home.ask")));
    inOrder(main, ui("needsYou"), "Planting calendar", ui("attention.asks", { who: "Orchard · Summer" }), "Should the greenhouse be in it?",
      ui("active"), "Soil log", ui("views.now.working", { who: "Orchard · Summer" }), ui("home.results"), "Weather", "Sunny until Friday", "Irrigation");
  });

  test(lang + " with no account able to run, Home and a waiting task both say so and lead to signing in", async () => {
    const notice = row("notice/signIn", "notice", { words: { key: "views.signIn" } });
    for (const [place, rows] of [["home", [row("place/home", "page")]], ["task/a", [request(), row("place/task/a", "page")]]] as const) {
      const store = await snapshot(place, [entries(), notice, ...rows], undefined, quiet);
      const text = await render(store, lang);
      inOrder(text, ui("views.signIn"), ui("accounts.manage"));
    }
  });
}

test("an answer is written where the question stands, and it is the same draft in the conversation", async () => {
  const asked = request({ detail: { key: "views.now.asks", args: { who: "Orchard · Summer" } }, signal: "you", section: "needsYou" },
    { talk: { row: asker.id, verb: "send" }, steering: [{ action: "redirect", single: true, count: 1 }] });
  for (const place of ["home", "task/a", asker.id]) {
    const store = await snapshot(place, [entries("task/a"), asker, helper, asked, attention(asker.id), row("place/" + place, "page")], undefined, quiet);
    setLanguage("en");
    store.actions.edit(asker.id, { text: "Yes, but leave it out of March" });
    const html = markup(store);
    if (place === "home") {
      assert.deepEqual(boxes(html), [false, true], "what was written stands with the question, not where new work starts");
      inOrder(plain(html), "Should the greenhouse be in it?", "It has its own dates.");
      assert.ok(html.includes(`aria-label="${ui("attention.answer")}"`));
      continue;
    }
    assert.deepEqual(boxes(html), [true], "a waiting question takes the only box of " + place);
    assert.ok(html.includes(`aria-label="${ui("team.waits", { who: "Orchard · Summer" })}"`), place);
    if (place === asker.id) inOrder(plain(middle(html)), "Should the greenhouse be in it?", "It has its own dates.");
  }
});

test("a passage and a file go with the words from every place they are written, and leave the draft with them", async () => {
  const talking = { ...asker, question: undefined, within: undefined, signal: "live" } as Row;
  const open = request({ acts: ["redirect"] }, { talk: { row: "task/a", verb: "redirect" }, steering: [{ action: "redirect", single: true, count: 1 }] });
  const quotes = [{ text: "Sow in March\n\nWater in April", from: you }];
  const blank = (place: string) => row("place/" + place, "page");
  for (const [place, at, press] of [
    ["home", "home", (store: Store) => store.tasks.open(1, true)],
    [talking.id, talking.id, (store: Store) => store.actions.run(talking.id, 1, "send")],
    ["task/a", "task/a", (store: Store) => store.tasks.change(open)],
  ] as const) {
    const sent: PressRequest[] = [];
    const store = await snapshot(place, [entries(), talking, open, blank(place)],
      async press => { sent.push(press); return { retryable: false, taskId: press.verb === "open" ? "9" : undefined }; }, quiet);
    store.actions.edit(at, { text: "Why April?", quotes });
    await attach(store.actions, at, [file("rain.csv", "4\n")]);
    const text = await render(store, "en");
    for (const words of ["Sow in March", "rain.csv"]) assert.ok(text.includes(words), place + ": " + words);
    assert.match(markup(store), /type="file"/, place);
    await press(store);
    const { text: said, brief } = sent.at(-1)!.payload as { text?: string; brief?: string };
    assert.equal(said ?? brief, "> Sow in March\n>\n> Water in April\n\nWhy April?", place);
    const { text: left, quotes: passages, materials } = store.actions.draft(at);
    assert.deepEqual([left, passages, materials], ["", undefined, undefined], place);
  }
});

test("words sent before the person typed on can come back when they are refused", async () => {
  const reply = Promise.withResolvers<PressReply>();
  const actions = new Actions(() => reply.promise, assert.fail);
  actions.edit(id, { text: "first", materials: [{ name: "a.txt", text: "1" }] });
  const sending = actions.run(id, 1, "send");
  actions.edit(id, { text: "second", materials: undefined });
  reply.resolve({ retryable: false, refusal: { words: { key: "views.messageRefused" } } });
  await sending;
  const refused = actions.operation(id, "send")!;
  assert.equal(refused.displaced, true);
  actions.takeBack(refused.request.operationId);
  assert.deepEqual([actions.draft(id).text, actions.draft(id).materials], ["first\n\nsecond", [{ name: "a.txt", text: "1" }]]);
  assert.equal(actions.operation(id, "send"), undefined);
});

test("a message half changed is still open after a look elsewhere, and unsent words stay in sight when the conversation stops taking any", async () => {
  const queue = [{ number: 8, text: "Water today", acts: ["revise", "unsay"], state: { key: "status.queued" }, author: you }];
  const store = await snapshot(id, [{ ...session, acts: ["send"], queue }, row(page, "page")], undefined, quiet);
  setLanguage("en");
  store.actions.edit(id, { text: "Half written" });
  store.actions.edit(formOf(id, 8), { text: "Water tomorrow", initial: "Water today" });
  const open = markup(store);
  assert.deepEqual(boxes(open), [true, true], "the change over the message being written");
  assert.ok(open.includes(ui("queue.save")) && !open.includes(ui("editor.waits")));
  store.receive({ stream: 1, change: { seq: 2, remove: [], upsert: [{ ...session, acts: ["resume"], section: "earlier" }] } });
  const stopped = markup(store);
  assert.deepEqual(boxes(stopped), [true]);
  assert.ok(stopped.includes(ui("editor.waits")));
  assert.equal(store.actions.draft(id).text, "Half written");
  store.actions.edit(id, { text: "" });
  assert.deepEqual(boxes(markup(store)), [], "with nothing written there is no box to keep");
});

test("words typed on a task change it as it stands, with the files beside them, and stay when they are refused", async () => {
  const sent: PressRequest[] = [];
  const open = request({ acts: ["note", "redirect"] }, { talk: { row: "task/a", verb: "redirect" }, steering: [{ action: "redirect", single: true, count: 1 }],
    materials: [{ name: "dates.csv", text: "1", revision: 2 }] });
  const store = await snapshot("task/a", [entries("task/a"), open, row("place/task/a", "page")], async press => {
    if (press.verb === "redirect") sent.push(press);
    return press.verb === "redirect" && sent.length === 1 ? { retryable: false, refusal: { words: { key: "tasks.changed" } } } : { retryable: false };
  }, quiet);
  setLanguage("en");
  store.actions.edit("task/a", { text: "Use the new dates" });
  await attach(store.actions, "task/a", [file("dates.csv", "2")]);
  const html = markup(store);
  assert.deepEqual(boxes(html), [true]);
  assert.ok(html.includes(`aria-label="${ui("team.hearsLater")}"`), "who hears the words is said over them");
  assert.ok(html.includes(ui("materials.replaces", { number: "2" })));
  await store.tasks.change(open);
  assert.equal(store.actions.draft("task/a").text, "Use the new dates");
  await store.tasks.change(open);
  assert.deepEqual(sent.map(p => [p.row, p.version, JSON.parse(JSON.stringify(p.payload))]), Array(2).fill(
    ["task/a", 4, { text: "Use the new dates", materials: [{ name: "dates.csv", text: "2" }] }]));
  assert.deepEqual([store.actions.draft("task/a").text, store.actions.draft("task/a").materials], ["", undefined]);
  const settled = await snapshot("task/a", [entries("task/a"), request({ acts: ["note"] }), row("place/task/a", "page")], undefined, quiet);
  assert.deepEqual(boxes(markup(settled)), [], "a task that takes no more words offers no box");
});

test("the task stays beside each of its conversations, a file only beside its own, and closing puts either away", async () => {
  const store = await snapshot("task/a", [entries("task/a"), asker, helper, request(), row("place/task/a", "page")], undefined, quiet);
  const column = () => markup(store).match(/<aside.*<\/aside>/s)?.[0] ?? "";
  store.choosePane({ tab: "work" });
  assert.ok(column().includes("Plan the beds") && column().includes("Meadow · Spring"), "what was asked and who is on it");
  await store.open({ place: asker.id });
  assert.equal(store.pane()?.tab, "work");
  assert.ok(column().includes("Plan the beds"));
  store.choosePane({ tab: "file" });
  await store.open({ place: helper.id });
  assert.equal(store.pane()?.tab, "work");
  store.choosePane();
  await store.open({ place: "task/a" });
  assert.equal(store.pane(), null, "put away, which is not the same as never opened");
  await store.open({ place: asker.id });
  assert.equal(store.pane()?.tab, "file");
  assert.deepEqual(store.visited, [asker.id, "task/a", helper.id]);
});

test("one task is one entry however many agents work on it, and stays the current one in each of their conversations", async () => {
  for (const place of ["home", "task/a", asker.id]) {
    const store = await snapshot(place, [entries("task/a"), asker, helper, request(), row("place/" + place, "page")], undefined, quiet);
    setLanguage("en");
    const side = listed(markup(store));
    assert.deepEqual([...side.matchAll(/data-row="([^"]+)"/g)].map(match => match[1]), ["task/a"], place);
    assert.equal(side.match(/aria-current="page"/g)?.length ?? 0, place === "home" ? 0 : 1, place);
  }
});

test("the desktop keeps a translated application menu beside navigation and no second title", async () => {
  for (const [language, names] of [["en", ["File", "Edit", "View", "Help"]], ["zh-Hans", ["文件", "编辑", "视图", "帮助"]]] as const) {
    setLanguage(language);
    const page = markup(await snapshot("settings", [entries(), attention()], undefined, quiet));
    const bar = page.match(/role="menubar"[^]*?<\/div>/)?.[0];
    assert.ok(bar);
    for (const name of names) assert.ok(bar.includes(name), name);
    assert.ok(!page.includes('data-command="switch"'));
  }
});

test("the strip counts everything that waits for the person, wherever they are", async () => {
  const rows = [entries("task/a", "task/b"), asker, request(), { ...request(), id: "task/b" }, attention(asker.id, "task/b"), row("place/settings", "page")];
  for (const lang of ["en", "zh-Hans"]) {
    assert.ok((await render(await snapshot("settings", rows), lang)).includes(ui("strip.needs", { number: "3" })), "a live card counts beside them");
    assert.ok(!(await render(await snapshot("settings", [entries(), attention()], undefined, quiet), lang)).includes(ui("strip.needs", { number: "0" })));
  }
});

test("starting work opens the task as soon as it exists, unless the person has gone elsewhere", async () => {
  for (const gone of [false, true]) {
    const opened = Promise.withResolvers<PressReply>(), places: string[] = [];
    const store = new Store(async ({ place }) => {
      places.push(place);
      return { status, snapshot: { place, seq: 1, rows: [] } };
    }, f => f(), context, async press => press.verb === "open" ? opened.promise : { retryable: false, session: "7" });
    await store.open({ place: "home" });
    store.actions.edit("home", { text: "Plan the beds" });
    const opening = store.tasks.open(1, true);
    if (gone) {
      await store.open({ place: "settings" });
      await store.open({ place: "home" });
    }
    opened.resolve({ retryable: false, taskId: "a" });
    await opening;
    assert.equal(places.at(-1), "home", "its row has not arrived");
    store.receive({ stream: 1, change: { seq: 2, remove: [], upsert: [request()] } });
    assert.equal(places.at(-1), gone ? "home" : "task/a");
    if (gone) continue;
    await store.tasks.run("task/a", 4, "claim", {});
    store.receive({ stream: 1, change: { seq: 2, remove: [], upsert: [session] } });
    assert.equal(places.at(-1), "task/a", "starting an agent leaves the person with the task");
  }
});

test("a decision puts its acts beside what it is about, and the rarer ones wait in a fold", async () => {
  const decide = request({ detail: { key: "views.now.changes", args: { who: "Meadow · Spring" } }, signal: "you", section: "needsYou",
    acts: ["note", "abandon", "accept", "claim", "learn", "stop", "redirect"] }, { talk: { row: "task/a", verb: "redirect" },
    steering: ["stop", "redirect"].map(action => ({ action, single: true, count: 1 })),
    result: { text: "Draft of the calendar", writer: "7", changes: 0, number: 1, reading: false, verdict: { key: "views.review.fix" }, findings: "April is missing" } });
  const story = step(1, "asked", you);
  const store = await snapshot("task/a", [entries("task/a"), asker, helper, decide, attention("task/a"), story, row("place/task/a", "page", { children: [story.id] })], undefined, quiet);
  setLanguage("en");
  store.choosePane({ tab: "work" });
  const html = markup(store), desk = beside(html);
  inOrder(middle(html), ui("views.now.changes", { who: "Meadow · Spring" }), `data-command="accept"`, `data-command="claim"`);
  inOrder(desk, ui("views.now.changes", { who: "Meadow · Spring" }), `data-command="accept"`, `data-command="claim"`, ui("tasks.stop"),
    ui("request.more"), `data-command="note"`, `data-command="abandon"`, `data-command="learn"`, "Draft of the calendar", "April is missing");
  assert.equal(html.match(/data-command="redirect"/g)?.length ?? 0, 0, "the task's own box already changes it");
});

test("a part shows the task it belongs to, and a task its parts with where each one stands", async () => {
  const part = { ...request({ detail: { key: "views.now.reading", args: { who: "Meadow · Spring" } } }, { answers: "task/a" }), id: "task/b", text: "Soil dates", navigation: undefined };
  const whole = request({ children: ["task/b"] });
  const rows = [entries("task/a"), asker, helper, whole, part];
  setLanguage("en");
  const above = await snapshot("task/a", [...rows, row("place/task/a", "page")], undefined, quiet);
  above.choosePane({ tab: "work" });
  const parent = plain(beside(markup(above)));
  inOrder(parent.slice(parent.lastIndexOf(ui("request.parts"))), "Soil dates", ui("views.now.reading", { who: "Meadow · Spring" }));
  const html = markup(await snapshot("task/b", [...rows, row("place/task/b", "page")], undefined, quiet)), child = middle(html);
  assert.ok(plain(child).includes("Soil dates"));
  assert.match(child, /data-command="whole".*?Planting calendar/s);
  assert.match(listed(html), /data-row="task\/a"[^>]*aria-current="page"/, "the list still marks the task the part belongs to");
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
    setLanguage(language);
    const text = plain(listed(markup(store)));
    assert.match(text, language === "en" ? /Pinned.*原样.*1 unread.*Winter.*Ice/s : /置顶.*原样.*1 条没看.*Winter.*Ice/s);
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

test("the list and the conversation print the detail even when evidence retains the old wake", async () => {
  const moving = { ...session, signal: "live" as const, detail: { key: "views.state.Starting" },
    evidence: { ...session.evidence, waiting: { session: "7", next: at, probe: true, reason: "limit", attempt: 1 } } };
  const rows = [list, moving, row(page, "page")];
  const store = await snapshot(id, rows);
  setLanguage("en");
  const html = markup(store);
  for (const part of [listed(html), middle(html)]) assert.match(plain(part), /Starting/);
  assert.ok(!html.includes(ui("views.limit.hit")));
});

test("the list and the conversation explain which reading holds a session and who is ahead", async () => {
  for (const reading of ["memory", "processors"]) {
    const detail = { key: "views.room." + reading, args: { behind: "42", available: "3", need: "8" } };
    const rows = [list, { ...session, signal: "rest" as const, detail }, row(page, "page")];
    const store = await snapshot(id, rows);
    for (const [language, words] of [["en", /Waiting for room.*?42.*?3.*?8/], ["zh-Hans", /等待资源.*?42.*?3.*?8/]] as const) {
      setLanguage(language);
      const html = markup(store);
      for (const part of [listed(html), middle(html)]) assert.match(plain(part), words);
    }
  }
});

test("authored exit and turn reasons survive a collision with unrelated catalogue keys", async () => {
  const run = row("r", "run", { evidence: { seq: 1, cause: { key: "status.death" },
    exit: { session: "7", run: 1, cause: "death", reason: "stop" } } });
  const turn = row("t", "turn", { ended: at, state: { key: "status.closed" }, evidence: { seq: 2, turn: { session: "7", run: 1, turn: 1, input: 1 },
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
  store.actions.edit("home", { direct: true, folder: "D:/Club", text: "Keep this brief" });
  await store.actions.run("home", 1, "start");
  for (const [language, location, open, apart] of [
    ["en", /Session 723/, /Open the conversation/, /No folder/],
    ["zh-Hans", /会话 723/, /打开对话/, /不用文件夹/],
  ] as const) {
    const html = await render(store, language);
    assert.match(html, location);
    assert.match(html, open);
    assert.match(html, apart);
  }
  store.actions.edit("home", { folder: "D:/Garden" });
  assert.doesNotMatch(await render(store, "en"), /Session 723|Open the conversation/);
  assert.equal(store.actions.draft("home").text, "Keep this brief");
});

test("a refused resume explains that the session is still settling in either language", async () => {
  const store = await snapshot(id, [session, row(page, "page")],
    async () => ({ retryable: false, refusal: { words: { key: "views.folderSettling", args: { session: "7" } } } }));
  await store.actions.run(id, 1, "resume");
  assert.match(await render(store, "en"), /Session 7 is still settling/);
  assert.match(await render(store, "zh-Hans"), /会话 7 仍在收尾/);
});

test("a frozen session keeps its receipts, and the strip says that another one asks for permission", async () => {
  const receipt = { card: { ...status.asks[0]!, session: "7" }, state: "allowed" as const, outcome: { key: "views.allowedOnce" }, revocations: [], retained: [] };
  const store = new Store(async () => ({ status: { ...status, asks: [] }, snapshot: { place: id, seq: 1,
    rows: [session, row(page, "page"), row("receipt/8", "receipt", { receipt })] } }), f => f(), context);
  await store.open({ place: id });
  store.status({ ...status, stream: 2, ready: false, revision: 2,
    asks: [{ ...status.asks[0]!, seq: 10, session: "8", input: "urgent" }] });
  assert.match(await render(store, "en"), /Allowed once/);
  assert.ok(markup(store).includes(ui("strip.needs", { number: "1" })));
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

test("a reason goes with a refusal where the agent hears it, and waits in its conversation where it does not", async () => {
  for (const heard of [true, false]) {
    const sent: PressRequest[] = [], card = { ...status.asks[0]!, session: "7", deliversRefusalReason: heard };
    const store = await snapshot("home", [session], async press => { sent.push(press); return { retryable: false }; }, { ...status, asks: [card] });
    await answer(store, card, 0, "Keep the basket");
    assert.deepEqual([(sent[0]!.payload as { text?: string }).text, store.actions.draft(id).text], heard ? ["Keep the basket", ""] : [undefined, "Keep the basket"]);
  }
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

for (const arrived of [true, false]) test("an uncertain Send is asked about and not let go of, and only the answer frees the box, arrived: " + arrived, async () => {
  const asked: PressRequest[] = [];
  let answer = async (): Promise<PressReply> => { throw Error("offline"); };
  const actions = new Actions(press => { asked.push(press); return answer(); }, assert.fail);
  actions.edit(id, { text: "keep" });
  await actions.run(id, 1, "send");
  const key = asked[0]!.operationId;
  actions.discard(key);
  await actions.check(key);
  await actions.run(id, 1, "send");
  assert.deepEqual(asked.map(({ operationId, rejoin, payload }) => [operationId, !!rejoin, !!payload]), [[key, false, true], [key, true, false]], "nothing is sent while nobody knows");
  assert.deepEqual([actions.draft(id).text, actions.busy(id, "send")], ["keep", true]);
  answer = async () => arrived ? { retryable: false } : { retryable: false, unsent: true };
  await actions.check(key);
  assert.deepEqual([actions.draft(id).text, actions.busy(id, "send")], [arrived ? "" : "keep", false]);
  if (arrived) return;
  await actions.run(id, 1, "send");
  assert.notEqual(asked.at(-1)!.operationId, key);
});

test("words whose end nobody knows do not come back into the box to be sent a second time", async () => {
  let reply: PressReply = { retryable: true, refusal: { words: { key: "views.pressTimeout" } } };
  const actions = new Actions(async () => reply, assert.fail);
  actions.edit(id, { text: "first" });
  const sending = actions.run(id, 1, "send"), key = actions.operation(id, "send")!.request.operationId;
  actions.edit(id, { text: "second" });
  await sending;
  actions.takeBack(key);
  assert.equal(actions.draft(id).text, "second");
  reply = { retryable: false, unsent: true };
  await actions.check(key);
  actions.takeBack(key);
  assert.equal(actions.draft(id).text, "first\n\nsecond");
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
  store.actions.edit("home", { direct: true });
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
  else store.receive({ stream: 1, change: { seq: 2, remove: [id], upsert: [] } });
  if (!replacement) { first.reject(Error("lost")); await sent; }
  await store.retry();
  for (const [lang, message, retry, check, discard] of [["en", "Not confirmed", "Try again", "Check if it arrived", "Discard"], ["zh-Hans", "未确认", "重试", "查询是否送达", "放弃"]] as const) {
    const home = await render(store, lang);
    for (const words of [message, "original", retry, check]) assert.equal(home.split(words).length, 2, words);
    assert.ok(!home.includes(discard), discard);
    assert.doesNotMatch(home, /session\/7/);
  }
  const key = presses[0]!.operationId;
  await (replacement ? actions.check(key) : actions.retry(key));
  assert.deepEqual(presses.map(({ operationId, rejoin }) => [operationId, !!rejoin]), [[key, false], [key, replacement]]);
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
    const receipt = { card: status.asks[0]!, state: "pending" as const, outcome: { key: "views.pending" }, revocations: [], retained: [] };
    const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1,
      rows: [row("receipt/8", "receipt", { receipt })] } }), f => f(), context);
    await store.open({ place: "home" });
    store.status({ ...status, ready: false, stream: 2, revision: 2, asks: [] });
    assert.match(await render(store, lang), zh ? /等待确认/ : /Pending/);
  });
  const directory = (store: Store) => {
    setLanguage(lang);
    return plain(renderToStaticMarkup(createElement(Directory, { store, visit() {} })));
  };
  test(lang + " a preview identifies the missing setting and a changed role retires the preview", async () => {
    const store = fixture("missing", f => f());
    await store.open({ place: "home" });
    await store.actions.run("home", 1, "folder");
    store.actions.edit("home", { direct: true, role: "reviewer", text: "draft" });
    await store.actions.run("home", 1, "preview");
    const preview = directory(store);
    for (const text of ["/garden", "cast.provider", "garden.json"]) assert.ok(preview.includes(text), text);
    store.actions.edit("home", { role: "gardener" });
    assert.doesNotMatch(directory(store), /cast\.provider/);
    await store.actions.run("home", 1, "start");
    assert.equal(store.read().place, id);
  });
  test(lang + " preview shows installed tools, their schema and the effective rule", async () => {
    const store = await gallery("preview");
    const shown = directory(store);
    for (const word of [zh ? "已安装的插件" : "Installed plugins", zh ? "生效的规则" : "Rules in force",
      "plugin.garden.pick", "Pick fruit", "fruit", "daoris.json", "orchard.json", "act.plugin.*"])
      assert.ok(shown.includes(word), word);
  });

  test(lang + " preview pairs the account and door settings with their source", async () => {
    const meadow = await gallery("meadow-preview");
    meadow.actions.operation("home", "preview")!.reply!.preview!.compaction = { threshold: 0 };
    const configured = directory(meadow).replace(/\s+/g, " ");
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
    assert.match(asking, zh ? /pick.*结束会话.*publish note/s : /pick.*finish the session.*publish note/s);
    assert.match(asking, zh ? /先前的授权不再匹配.*basket · act\.\* · own/s : /Earlier grant no longer matches.*basket · act\.\* · own/s);
    assert.match(markup(store), /<div hidden=""[^>]*><section/, "the box keeps its place under the question");
    store.status({ ...status, revision: 2, asks: [] });
    const receipt = { card, state: "allowed" as const, outcome: { key: "views.allowedOnce" }, text: "edited", late: 18, revocations: [], retained: [] };
    store.receive({ stream: 1, change: { seq: 2, upsert: [row("receipt/8", "receipt", { receipt })], remove: [] } });
    const approved = await render(store, lang);
    assert.match(approved, /:\d\d:00\b.*:\d\d:05\b/s);
    for (const words of ["edited", ...zh ? ["允许一次", "迟到", "下次尝试"] : ["Allowed once", "Late", "Next attempt"]]) assert.ok(approved.includes(words), words);
    assert.doesNotMatch(markup(store), /<div hidden=""[^>]*><section/);
    assert.deepEqual(boxes(markup(store)), [true]);
    assert.equal(store.actions.draft(id).text, "my draft");
  });
  test(lang + " a message says what became of it only where the person would act on that", async () => {
    const inputs = ["status.steered", "status.nextTurn", "status.notDelivered", "status.unconfirmed"].map((key, i) => row("input" + i, "entry", {
      words: you, voice: "person", text: "Message " + i, state: { key }, evidence: { seq: i + 1, entry: { n: i, kind: "message", text: "", pinned: false } } }));
    const queue = ["status.offered", "status.queued"].map((key, i) => ({ number: 8 + i, text: "Waiting " + i, acts: [], state: { key }, author: you }));
    // What is only for the agent has no words here, so the line says whose it is.
    const wordless = { number: 10, text: "", acts: [], state: { key: "status.queued" }, author: { key: "views.entry.service", args: { name: "work" } } };
    const rows = [list, { ...session, acts: ["send"], queue: [...queue, wordless] }, row(page, "page", { children: inputs.map(r => r.id) }), ...inputs];
    const store = await snapshot(id, rows,
      async () => ({ retryable: false, refusal: { words: { key: "views.messageRefused" }, text: "already finished" } }), { ...status, asks: [] });
    store.actions.edit(id, { text: "keep my draft" });
    await store.actions.run(id, session.version, "send");
    const words = await render(store, lang);
    assert.equal(store.actions.draft(id).text, "keep my draft");
    inOrder(words, "Message 0", "Message 1", "Message 2", ui("status.notDelivered"), "Message 3", ui("status.unconfirmed"),
      ui("views.messageRefused") + " already finished", "Waiting 0", zh ? "已递过去，还没读到" : "Handed over, not read yet", "Waiting 1", ui("views.entry.service", { name: "work" }));
    for (const key of ["status.steered", "status.nextTurn"]) assert.ok(!words.includes(ui(key)), "a message that arrived needs no word of it");
  });

  test(lang + " a limit wait never asks the reader for a reply, and receipts and summary tiers are readable", async t => {
    searchLanguage(lang);
    t.after(() => searchLanguage("en"));
    const limited = { ...session, signal: "rest" as const, detail: { key: "views.reset" },
      evidence: { ...session.evidence, waiting: { session: "7", next: at, probe: false, reason: "limit", attempt: 1 } } };
    const input = { n: 9, text: "Later", kind: "answer", pinned: false };
    const receipt = row("a", "entry", { voice: "other", words: { key: "views.entry.answer" }, text: "Later", evidence: { seq: 9,
      entry: input, delivery: { key: "status.kernel.timed_out" }, answer: { session: "7", question: 3, end: "kernel.timed_out", input } } });
    const trim = row("c", "compaction", { evidence: { seq: 10, trim: { session: "7", turn: 3, step: "summary",
      why: { fill: 90, threshold: 80, next: 10 }, dropped: [] }, requested: { model: "asked" }, ran: { provider: "orchard", model: "summary-model" } } });
    const rows = [list, limited, row(page, "page", { children: ["a", "c"] }), receipt, trim];
    const store = await snapshot(id, rows);
    const words = await render(store, lang);
    assert.doesNotMatch(words, /kernel\.timed_out|Waiting for you|等待你回复/);
    inOrder(plain(middle(markup(store))), ui("views.reset"), ui("status.kernel.timed_out"), "Later");
    // The record behind a line opens under it.
    const facts = JSON.stringify(entriesOf(limited, { rows: store.read().rows }).entries.at(-1));
    inOrder(facts, "asked", "summary-model", zh ? "未报告" : "Unreported");
  });

  test(lang + " a conversation tells an act whose effect nobody knows, the wait for a limit and what each hand-back came to", async t => {
    searchLanguage(lang);
    t.after(() => searchLanguage("en"));
    setLanguage(lang);
    const store = await gallery("evidence"), html = markup(store);
    // Both conversations are filed under their project. Their own rows say who needs to act.
    inOrder(plain(listed(html)), "garden", "Check the planting calendar", ui("views.reset"), "整理花园笔记", "Should I include the greenhouse?");
    assert.match(plain(middle(html)), zh ? /效果未知.*正在等待重试/s : /Effect unknown.*Waiting to retry/s);
    assert.doesNotMatch(plain(html), /views\.|status\.|undefined/);
    const rows = store.read().rows, turn = entriesOf(rows.get(id)!, { rows }).entries.find(entry => entry.kind === "turn")!;
    assert.match(JSON.stringify(turn), zh ? /第 1 次尝试.*第 1 次运行/s : /Attempt 1.*Run 1/s, "what launched a turn is under the line that closes it");
    const heading = zh ? "提交结果" : "Hand back";
    assert.ok(plain(middle(markup(await gallery("hand-back")))).includes(heading));
    const allowed = await gallery("hand-back-allowed");
    allowed.choosePane({ tab: "context" });
    const reopened = markup(allowed), kept = plain(beside(reopened));
    assert.match(plain(middle(reopened)), zh ? /已允许一次/ : /Allowed once/);
    assert.ok(kept.split(heading).length > 2, "both receipts stay with the evidence");
    assert.match(kept, /act\.hand_back@1/);
    assert.match(kept, zh ? /会话依据.*已允许一次.*已拒绝.*输出/s : /Session evidence.*Allowed once.*Refused.*Output/s);
    assert.doesNotMatch(plain(reopened), /127 \/|undefined/);
  });

  test(lang + " a conversation names who speaks, folds the work into one counted line and leaves what failed in sight", async () => {
    setLanguage(lang);
    const store = await gallery("reading"), html = middle(markup(store)), words = plain(html);
    for (const done of zh ? ["改了 1 个文件", "读了 2 个文件", "运行了 1 条命令"] : ["edited 1 file", "read 2 files", "ran 1 command"]) assert.ok(words.includes(done), done);
    inOrder(words, "Orchard", zh ? "1 处没成" : "1 failed", "frost.csv:14 has no date", "What to plant", "Orchard", "Meadow", "明年的日期也核对一下。", "Meadow", "两天");
    assert.ok(!words.includes("garden/calendar.md"), "what went well waits in the fold");
    assert.match(html, /What to plant.*du-conversation-flow-unread.*du-conversation-handoff/s);
    assert.match(html, /<th[^>]*>.*?Days.*?<code[^>]*>tulip \| late<\/code>/s);
    assert.doesNotMatch(words, /views\.|status\.|did\.|act\.\w+[^@\w]|undefined/);
  });

  test(lang + " the context keeps what an agent was given beside what has been learned since", async () => {
    const store = await gallery("context");
    const words = await render(store, lang);
    assert.match(words, zh ? /1 个文件 · 1 条经验 · 开始后新增 1 条/ : /1 file · 1 lesson · 1 new since it started/);
    // The corrected lesson is still this agent's. Its successor is told apart, and only that one can be corrected again.
    assert.match(words, zh ? /任务要求.*calendar\.md.*Include the greenhouse.*以往工作的经验.*Count from the last frost.*已被取代.*Count from the first frost.*在这里做过的模型/s
      : /The request.*calendar\.md.*Include the greenhouse.*Learned from earlier work.*Count from the last frost.*Replaced.*Count from the first frost.*Models that worked here/s);
    assert.doesNotMatch(words, /context\.|views\.|undefined/);
  });

  test(lang + " the form beside a conversation shows the files that go along and names those that do not", async () => {
    const store = await gallery("context"), file = { name: "beds.csv", text: "North,Tulips" }, column = async () => (await render(store, lang)).split(ui("context.add.text")).at(-1)!;
    store.actions.edit(id, { text: "Go by this plan", materials: [file] });
    store.actions.edit("context/" + id, { kind: "project", text: "Go by this plan", brought: { text: "Go by this plan" } });
    assert.ok((await column()).includes(ui("context.files.words", { files: "beds.csv" })));
    store.actions.edit("context/" + id, { kind: "task" });
    const task = await column();
    assert.ok(task.includes("beds.csv") && !task.includes(ui("context.files.words", { files: "beds.csv" })) && !task.includes(ui("context.files.left", { files: "beds.csv" })));
    // A task's own box already changes the task with its files. What it keeps for later is words.
    const page = await gallery("task-steer"), at = page.read().place;
    page.actions.edit(at, { text: "Go by this plan", materials: [file] });
    page.tasks.begin(page.read().rows.get(at)!, "learn");
    page.choosePane({ tab: "work" });
    assert.ok((await render(page, lang)).includes(ui("context.files.words", { files: "beds.csv" })));
  });

  test(lang + " Home shows a live permission before any work, and then the work in the group it stands in", async () => {
    const store = await snapshot("home", [row("sessions", "list"), row("place/home", "page", { detail: { key: "home.hint" } })]);
    const empty = await render(store, lang);
    inOrder(empty.slice(empty.lastIndexOf(ui("home.ask"))), ui("needsYou"), "basket", ui("refuse"));
    assert.ok(!empty.includes(ui("home.hint")), "a page where something waits is not introduced any more");
    assert.ok(!empty.includes(ui("once")), "only the answers this card takes");
    store.receive({ stream: 1, change: { seq: 2, upsert: [{ ...session, who: "orchard · apple" }, { ...list, version: 2 },
      row("place/home", "page", { version: 2 })], remove: [] } });
    store.status({ ...status, revision: 2, asks: [] });
    const home = await render(store, lang), main = home.slice(home.lastIndexOf(ui("home.ask")));
    assert.doesNotMatch(home, /basket/);
    inOrder(main, ui("active"), session.text!, "orchard · apple", zh ? "工作中" : "Working", session.latest!);
  });

  test(lang + " a failed refresh keeps the last scan without calling it a success", async () => {
    const store = await gallery("task-checks");
    store.choosePane({ tab: "work" });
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

  test(lang + " a task credits what it learned and names a repository part's result for what it is", async () => {
    const by = (name: string) => ({ key: "views.entry.session", args: { name } });
    const lessons = [{ id: "87", author: by("39"), source: "task/a", state: { key: "views.lesson.inForce" },
      audience: { key: "views.lesson.project" }, text: "Keep the roots damp", why: "Last frost", at: "2026-01-01T00:00:00Z", sessions: ["session/51"] }];
    const whole = request({ children: ["task/b"] }, { repository: "garden-tools", brief: "Keep {dates} 原样", lessons });
    const part = { ...request({ detail: { key: "views.now.finishing" } }, { repository: "garden-tools", answers: "task/a",
      result: { text: "Page changed", writer: "42", changes: 0, number: 1, reading: false } }), id: "task/b", text: "Mulch", navigation: undefined };
    const rows = [entries("task/a"), whole, part];
    const open = async (place: string) => {
      const store = await snapshot(place, [...rows, row("place/" + place, "page")], undefined, quiet);
      store.choosePane({ tab: "work" });
      setLanguage(lang);
      return markup(store);
    };
    const page = plain(await open("task/a"));
    for (const words of ["Keep {dates} 原样", "#87", "Keep the roots damp", "Last frost"]) assert.ok(page.includes(words), words);
    inOrder(page, ui("tasks.lessons"), ui("tasks.lesson.past"), ui("views.entry.session", { name: "51" }));
    const html = await open("task/b"), reply = plain(html);
    assert.match(middle(html), /data-command="whole".*?Planting calendar/s);
    inOrder(plain(beside(html)), ui("views.now.finishing"), ui("tasks.submission"), "Page changed");
    assert.ok(!reply.includes(ui("tasks.readWithRequest")), "its own repository checks it");
  });

  test(lang + " a task names its candidate and translates requirement states around verbatim evidence", async () => {
    const task = { repository: "garden", role: "grower", brief: "Grow", pin: { commit: "a1bc23d4", tree: "test-tree" },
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
    const stands = { detail: { key: "views.now.readyToLand" }, signal: "you", section: "needsYou" } as const;
    const store = await snapshot("task/a", [entries("task/a"), request(stands, task), row("place/task/a", "page")], undefined, quiet);
    store.choosePane({ tab: "work" });
    const text = await render(store, lang);
    assert.match(text, zh ? /检查已通过，等你确认合入.*检查与合入.*verify \{0\}.*已通过.*未通过.*&lt;4&gt; 错误.*未运行.*no program.*运行中.*待运行/s
      : /Checks passed\. It lands when you ask.*Checks and landing.*verify \{0\}.*Passed.*Failed.*&lt;4&gt; 错误.*Not run.*no program.*Running.*Pending/s);
    assert.match(text, zh ? /critic.*wide.*待运行.*close.*未通过.*需要修改.*会话 73.*oak-4.*high.*其他模型系列.*Keep \{枝\} &lt;4&gt;/s
      : /critic.*wide.*Pending.*close.*Failed.*Fix required.*Session 73.*oak-4.*high.*other model family.*Keep \{枝\} &lt;4&gt;/s);
    assert.match(text, zh ? /无法确认.*release.*change0.*tip0.*conflict &lt;1&gt;.*未合入.*已合入.*tip2.*a1bc23d4/s
      : /Unknown.*release.*change0.*tip0.*conflict &lt;1&gt;.*Not landed.*Landed.*tip2.*a1bc23d4/s);
    assert.match(text, zh ? /沿用自 source-tree.*补丁/ : /Carried from source-tree.*patch/);
    assert.doesNotMatch(text, /Checked tree|已检查的目录树/);
  });

  test(lang + " a retrospective keeps earlier review evidence beside the current task", async () => {
    const at = "2026-12-01T10:00:00Z";
    const task = request({}, { repository: "garden", role: "editor", brief: "Preserve the dates",
      retrospective: { key: "views.record.retrospective" }, pin: { seq: 12, commit: "current" } });
    const events = [
        { seq: 9, at, state: { key: "views.task.waiting" }, waitingFor: [{ target: "task/b", words: { key: "tasks.wait.task" } }] },
        { seq: 11, at, state: { key: "views.task.checking" }, pin: { seq: 10, commit: "previous-tip" },
          checks: [{ name: "reader", state: { key: "views.check.failed" }, review: {
            session: "85", provider: "orchard", model: "oak-4", family: "oak", fallback: false,
            verdict: { key: "views.review.fix" }, findings: "Keep <dates> 原样" } }] },
      ];
    const store = await snapshot("task/a", [entries("task/a"), task, row("place/task/a", "page")],
      async () => ({ retryable: false, history: { start: "opening", entries: events } }), quiet);
    await store.tasks.readRecord(task);
    store.choosePane({ tab: "work" });
    const text = await render(store, lang);
    assert.ok(text.includes(ui("tasks.replaced")));
    assert.ok(text.includes(ui("tasks.wait.task") + " task/b"));
    assert.match(text, zh ? /任务记录.*正在检查.*previous-tip.*会话 85.*oak-4.*Keep &lt;dates&gt; 原样/s
      : /Task history.*Checking.*previous-tip.*Session 85.*oak-4.*Keep &lt;dates&gt; 原样/s);
    assert.ok(renderToStaticMarkup(createElement(Window, { store })).includes(`dateTime="${at}"`));
  });

  test(lang + " a task lists its parts in served order, and a waiting part names and leads to what it waits for", async () => {
    const waiting = { ...request({ detail: { key: "views.now.waits", args: { task: "Sow" } }, signal: "rest" }, {
      blockers: [{ words: { key: "tasks.wait.task" }, target: "task/c" }] }),
      id: "task/b", text: "Water", navigation: undefined };
    const sown = { ...request(), id: "task/c", text: "Sow", navigation: undefined };
    const rows = [entries("task/a"), request({ children: ["task/c", "task/b"], acts: ["pause", "stop"] }), waiting, sown];
    const store = await snapshot("task/a", [...rows, row("place/task/a", "page")], undefined, quiet);
    store.choosePane({ tab: "work" });
    const text = await render(store, lang), whole = markup(store);
    inOrder(text.slice(text.lastIndexOf(ui("request.parts"))), "Sow", "Water", ui("views.now.waits", { task: "Sow" }));
    assert.notEqual(ui("tasks.stop"), ui("press.stop"));
    assert.ok(whole.includes(">" + ui("tasks.stop") + "<") && !whole.includes(">" + ui("press.stop") + "<"));
    const part = await snapshot("task/b", [...rows, row("place/task/b", "page")], undefined, quiet);
    part.choosePane({ tab: "work" });
    const page = await render(part, lang);
    assert.ok(page.includes(ui("tasks.wait.task") + " · Sow"));
    assert.ok(markup(part).includes(`data-command="task/c"`));
  });

  test(lang + " transcript paints a burst once, replaces it in place and reopens a longer tail across a gap", async () => {
    searchLanguage("en");
    const calls: OpenRequest[] = [], paints: (() => void)[] = [];
    const said = (n: number, kind: string) => ({ seq: n, entry: { n, kind, text: "", pinned: false } });
    const stream = row("s", "stream", { voice: "agent", text: "D" });
    const earlier = row("e", "earlier", { words: { key: "views.earlier", args: { number: "1" } } });
    const first = row("b", "entry", { voice: "person", text: "Original words", words: { key: "views.entry.brief" }, evidence: said(1, "brief") });
    const end = row("p", "entry", { voice: "agent", text: "Draft", words: { key: "views.entry.partial" }, evidence: said(6, "partial") });
    const turn = row("t", "turn", { ended: at, state: { key: "status.yielded" }, words: { key: "views.turn", args: { number: "3" } },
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
    assert.match(writing, zh ? /等待程序退出.*actual.*Drafting/s : /Waiting for program exit.*actual.*Drafting/s);
    assert.match(markup(store), /data-state="streaming"[^>]*aria-busy="true"/);
    const facts = JSON.stringify(entriesOf(store.read().rows.get(id)!, store.read()).entries[0]);
    inOrder(facts, "asked", "orchard", "actual", "Unreported");
    store.receive({ stream: 1, change: { seq: 5, upsert: [end, row(page, "page", { version: 5, children: ["e", "t", "p"] })],
      remove: ["s"] } });
    flush();
    const partial = await render(store, lang);
    assert.doesNotMatch(partial, /Drafting/);
    assert.match(partial, /Draft/);
    assert.match(markup(store), /du-conversation-message"[^>]*data-state="stopped"/, "words that broke off are told from finished ones");
    await store.more();
    assert.ok(calls[1]!.tail! > calls[0]!.tail!);
    store.receive({ stream: 1, change: { seq: 10, upsert: [], remove: [] } });
    assert.equal(calls[2]!.tail, calls[1]!.tail);
    assert.deepEqual(calls[2]!.held, { stream: 1, seq: 8 });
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

test("a found line is a stop of its own, and going back returns to the line that was left for it", async () => {
  const asked: OpenRequest[] = [];
  const store = new Store(async request => {
    asked.push(request);
    return { status, snapshot: { place: request.place, seq: 1, rows: [list, session, row("place/" + request.place, "page")] } };
  }, f => f(), context);
  await store.open({ place: "home" });
  await store.open({ place: id });
  await store.open({ place: id }, undefined, { line: { row: "entry/2" }, from: "entry/8" });
  assert.equal(asked.at(-1)!.anchor, "entry/2", "the line is read however far back it stands");
  assert.equal(store.read().line?.row, "entry/2");
  await store.travel(-1);
  assert.equal(store.read().line?.row, "entry/8");
  await store.travel(-1);
  assert.deepEqual([store.read().place, store.read().line, store.canTravel(-1)], ["home", undefined, false]);
  await store.retry();
  assert.equal(store.read().line, undefined, "a reload leaves the reader where they are");
});

test("the search puts a title before other matches, and a project keeps it to its own work", () => {
  const work = (id: string, text: string, repository: string, latest?: string) =>
    ({ ...session, id, text, latest, groups: { repository, role: "tender" } }) as Row;
  const rows = [entries("session/1", "session/2", "session/3"), work("session/1", "Frost notes", "/work/garden", "The lantern moved"),
    work("session/2", "Lantern label", "/work/gallery"), work("session/3", "Tickets", "/work/gallery")];
  const screen = { place: "home", rows: new Map(rows.map(r => [r.id, r])), status: quiet };
  const keys = (words: string, project?: string) => navigation.seek(screen, words, project).flatMap(shelf => shelf.results.map(r => r.key));
  assert.deepEqual(keys("LANTERN"), ["session/2", "session/1"]);
  assert.ok(keys("gallery").includes("project//work/gallery"));
  assert.deepEqual(keys("", "/work/gallery"), ["session/2", "session/3"]);
  const hit = { row: "session/3/entry/2", words: { key: "views.entry.said" }, at, before: "", match: "noon", after: "", inside: false };
  const lines = navigation.recalled([{ place: "session/3", total: 1, lines: [hit] }, { place: "session/gone", total: 1, lines: [hit] }], screen.rows);
  assert.deepEqual(lines.map(l => [l.title, l.results[0]!.hit!.row]), [["Tickets", hit.row]], "what the window no longer lists leads nowhere");
});

test("a new direction takes its line, agent and words along, goes there, and leaves the message being written alone", async () => {
  const presses: PressRequest[] = [];
  const said = row(id + "/entry/3", "entry", { text: "Which colour?", evidence: { seq: 9, entry: { n: 3, kind: "text", text: "", pinned: false } } });
  const opened = { ...session, id: "session/8", text: "make it green", from: { place: id, line: said.id, instead: false } };
  const source = { ...session, branches: [{ place: opened.id, line: said.id, instead: false }] };
  const rows = [{ ...list, children: [id, opened.id] }, source, opened, said, row(page, "place", { children: [said.id] })];
  const store = await snapshot(id, rows, async request => {
    presses.push(request);
    return { retryable: false, session: request.verb === "branch" ? "8" : undefined };
  });
  store.actions.edit(id, { text: "half written" });
  branches.begin(store, id, { entry: 3 });
  const draft = branches.draftOf(id);
  store.actions.edit(draft, { text: "make it green" });
  branches.goOnWith(store, source, { provider: "second", model: "pear", effort: "deep", account: "night" });
  setLanguage("en");
  assert.deepEqual(boxes(markup(store)), [true]);
  assert.ok(markup(store).includes(ui("branch.title")), "the box says that it opens a new conversation");
  await branches.open(store, source);
  const { payload } = presses.find(press => press.verb === "branch")!;
  const { at: line, text, provider, model, effort, account, role, folder } = payload as Record<string, unknown>;
  assert.deepEqual({ line, text, provider, model, effort, account, role, folder },
    { line: 3, text: "make it green", provider: "second", model: "pear", effort: "deep", account: "night", role: "tender", folder: "/work/garden" });
  assert.equal(store.read().place, opened.id);
  assert.equal(store.actions.draft(id).text, "half written");
  assert.equal(store.actions.draft(draft).text, "");
  assert.deepEqual(branches.directions(store.read().rows, opened.id).map(item => [item.row.id, item.depth]), [[id, 0], [opened.id, 1]]);
});
