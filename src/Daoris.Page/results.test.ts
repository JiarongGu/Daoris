// What a conversation has to show, on one page: a file is one line however it came up, with the way to what changed in it on that line.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { overview } from "./src/core/outputs.ts";
import { draftName } from "./src/core/files.ts";
import { setLanguage as localLanguage } from "./src/core/translate.ts";
import { Store } from "./src/core/store.ts";
import { row, stepRow, taskRow } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";
import type { Pane } from "./src/core/store.ts";
import type { CopyItem, PaneArtifact, PaneMaterial, WindowStatus } from "./src/gen/views.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const [{ Overview, Outputs, TaskOutputs }, { Inspector }, { Speaking }, { setLanguage, ui }, { inOrder, peekOf }, { whence, opens }, { Delivered }, { load, resultsOf, worksOf }, { entriesOf }, { outputsFromConversation, withReplyOutputs }, { storyOf }, { glance }, { TaskDesk }, { rowWords }] = await Promise.all(["organisms/outputs.tsx", "organisms/inspector.tsx", "assistant/speaking.tsx", "core/translate.ts", "organisms/peek.ts", "organisms/desk.ts", "organisms/delivered.tsx", "assistant/works.ts", "assistant/entries.ts", "@daoris/ui/outputs", "assistant/story.ts", "organisms/listed.ts", "organisms/task-desk.tsx", "core/calling.ts"]
  .map(path => vite.ssrLoadModule(path.startsWith("@") ? path : "/src/" + path))).finally(() => vite.close()) as Record<string, any>[] as any;

const at = "2026-12-01T04:12:00Z";
const item = (seq: number, kind: string, path?: string, text?: string): PaneArtifact => ({ seq, kind, path, text, turn: 1, at, source: "session/7/turn/1" });
const changed = (path: string, untracked = false): CopyItem => ({ path, untracked, folder: false });
const artifacts = [item(6, "handBack", undefined, "Dates corrected."), item(5, "output", "beds/calendar.md"), item(4, "read", "soil.csv"), item(3, "output", "beds/calendar.md"), item(2, "output", "notes.md"), item(1, "result"), item(0, "read", "notes.md")];
const changes = [changed("beds/calendar.md"), changed("paths.md"), changed("notes.md", true)];
const materials: PaneMaterial[] = [{ name: "frost.csv", revision: 1, at, source: "session/7/entry/1", text: "Month,Frost\n" }];

test("a file it wrote and what changed in it are one line, and a change it did not report is not called its own", () => {
  const { answer, files, others, read, steps } = overview(artifacts, changes);
  assert.equal(answer?.times[0]!.text, "Dates corrected.");
  assert.deepEqual(files.map(({ path, times, changed }) => [path, times.length, changed?.untracked]), [["beds/calendar.md", 2, false], ["notes.md", 1, true]]);
  assert.deepEqual([others.map(({ path }) => path), read.map(({ path }) => path), steps.length], [["paths.md"], ["soil.csv"], 1]);
});

test("the results page leads with the answer, opens a file by its name and its change by the mark, in both languages", async () => {
  const session = row("session/7", "session", { text: "Garden calendar", folder: "/work/garden", since: at, at });
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows: [session] } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: "session/7" });
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    const html = renderToStaticMarkup(createElement(Speaking, { store }, createElement(Overview, { store, pane: { tab: "artifacts" }, subject: session, visit() {}, artifacts, changes, materials })));
    const found = (words: string) => html.indexOf(words), count = (words: string) => html.split(words).length - 1;
    assert.ok(found("Dates corrected.") >= 0 && found("Dates corrected.") < found("calendar.md") && found("calendar.md") < found("frost.csv"), "the answer, the files, then what was handed over");
    assert.equal(count(">calendar.md<"), 1, "one line for one file");
    assert.equal(count(`aria-label="${ui("desk.seeChangeOf", { name: "calendar.md" })}"`), 1);
    assert.ok(html.includes(">" + ui("desk.newFile") + "<") && html.includes(ui("desk.alsoChanged")));
    assert.ok(!html.includes("soil.csv"), "what it only read waits in its fold");
  }
});

test("a file opened from a list keeps that list, and a task's file is read beside its result", async () => {
  setLanguage("en");
  const frost = { name: "frost.csv", revision: 1, text: "Month,Frost\nMarch,2\n" };
  const task = row("task/a", "task", { text: "Garden calendar", at, task: { materials: [frost], result: { text: "Dates corrected.", number: 1, files: [{ name: "beds/calendar.md", bytes: 2048 }] } } as never });
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const draw = async (place: string, pane: Pane) => {
    const rows = [task, row("session/7", "session", { text: "Garden calendar", folder: "/work/garden", since: at, at })];
    const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); });
    await store.open({ place });
    return renderToStaticMarkup(createElement(Speaking, { store }, createElement(Inspector, { store, pane, visit() {}, overlay: false })));
  };
  const chosen = (html: string) => [...html.matchAll(/id="inspector-(\w+)"[^>]*aria-selected="true"/g)].map(([, tab]) => tab);
  assert.deepEqual(chosen(await draw("session/7", { tab: "file", path: "notes.md", from: "artifacts" })), ["artifacts"]);
  assert.deepEqual(chosen(await draw("session/7", { tab: "file", path: "notes.md", from: "changes" })), ["changes"]);
  assert.deepEqual(chosen(await draw("session/7", { tab: "file", path: "beds" })), ["file"]);
  const terms = await draw("session/7", { tab: "plan" });
  assert.match(terms, /aria-pressed="true"[^>]*id="inspector-plan"|id="inspector-plan"[^>]*aria-pressed="true"/);
  const read = await draw("task/a", { tab: "materials", path: "file/frost.csv" });
  for (const words of ["Dates corrected.", ">calendar.md<", ">frost.csv<", ui("desk.save")]) assert.ok(read.includes(words), words);
  assert.ok(read.includes(`aria-label="${ui("tasks.result")}"`), "the way back is named by where it leads");
});

test("what can be looked at leads with its own beginning, and what has nothing to show stays a line", async () => {
  setLanguage("en");
  assert.deepEqual(peekOf("beds.csv", { text: "Month,Frost\nMarch,2\n" }), { type: "table", rows: [["Month", "Frost"], ["March", "2"]] });
  assert.equal(peekOf("page.html", { text: "<h1>Half", next: 8 }), undefined, "half a page is not a page");
  for (const [name, page] of [["count.mjs", { text: "export {}" }], ["empty.md", { text: " \n" }], ["lost.png", undefined]] as const) assert.equal(peekOf(name, page), undefined, name);
  const session = row("session/7", "session", { text: "Garden calendar", folder: "/work/garden", since: at, at });
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows: [session] } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: "session/7" });
  const draw = (artifacts: PaneArtifact[]) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(Overview, { store, pane: { tab: "artifacts" }, subject: session, visit() {}, artifacts })));
  const made = ["count.mjs", "a.md", "b.png", "report.docx", "c.csv", "d.html", "e.md"].map((path, i) => item(20 - i, "output", path));
  const names = (html: string, card: boolean) => [...html.matchAll(/<li class="du-outputs-row"([^>]*)>.*?data-outputs-item="path\/([^"]+)"/g)].filter(([, has]) => has!.includes("data-card") === card).map(([, , name]) => name);
  const many = draw(made);
  assert.deepEqual([names(many, true), names(many, false)], [["a.md", "b.png", "c.csv", "d.html"], ["count.mjs", "report.docx", "e.md"]]);
  assert.deepEqual(inOrder(made.map(({ path }) => path!)), [...names(many, true), ...names(many, false)], "previous and next follow the order on the page");
  assert.match(draw([item(6, "handBack", undefined, "Dates corrected.")]), /data-card/, "with no file, the words handed back are what there is to look at");
});

test("a line says how much changed and which of two files of one name it is, and a change leads back to the turns that wrote it", async () => {
  setLanguage("en");
  const session = row("session/7", "session", { text: "Garden calendar", folder: "/work/garden", since: at, at });
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows: [session] } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: "session/7" });
  const later = (seq: number, path: string) => ({ ...item(seq, "output", path), turn: 2, source: "session/7/turn/2" });
  const made = [later(9, "plots/spring/calendar.md"), later(8, "plots/spring/calendar.md"), item(3, "output", "plots/spring/calendar.md"), item(2, "output", "plots/autumn/calendar.md"), item(1, "output", "count.mjs")];
  const differs = [{ ...changed("plots/spring/calendar.md"), added: 12, removed: 3 }, { ...changed("count.mjs"), added: 2, removed: 0 }, changed("plots/autumn/calendar.md", true), { ...changed("paths.md"), added: 0, removed: 4 }];
  const draw = (page: unknown, props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(page as never, { store, subject: session, visit() {}, ...props } as never)));

  const html = draw(Overview, { pane: { tab: "artifacts" }, artifacts: made, changes: differs });
  const told = (path: string) => html.match(new RegExp(`<li (?:(?!</li>).)*data-outputs-item="path/${path}".*?</li>`))![0];
  assert.match(told("plots/spring/calendar.md"), />\+12<.*>−3</);
  assert.match(told("plots/spring/calendar.md"), /data-apart="true"[^>]*>spring</, "the part of the folder that tells it from the other, before anything else about it");
  assert.match(told("plots/autumn/calendar.md"), /data-apart="true"[^>]*>autumn</);
  assert.ok(!told("count.mjs").includes("data-apart"), "a name that stands alone needs no more");
  assert.match(told("paths.md"), />−4</, "a change it did not report is counted too");
  assert.match(html, new RegExp(`>${ui("inspect.file")}<(?:(?!</button>).)*>\\+14<(?:(?!</button>).)*>−3<`), "the files it wrote are added up, and nobody else's");

  const read = draw(Outputs, { pane: { tab: "changes", path: "plots/spring/calendar.md", from: "artifacts" }, index: { artifacts: made, more: false }, earlier() {}, written: () => 9 });
  assert.ok(read.includes(`aria-label="${ui("desk.sources")}"`), "a change can be followed back, as the file can");
  const went: string[] = [], way = whence({ store, subject: session, visit: (_: string, line: string) => went.push(line) }, made.slice(0, 3));
  assert.equal(way.entries.length, 2, "one line for each turn that wrote it, however often");
  for (const { onSelect } of way.entries) onSelect();
  assert.deepEqual(went, ["row:session/7/turn/2", "row:session/7/turn/1"], "the newest first");
});

test("what stands beside a conversation is read as it is in the column: laid out for its kind, with the same things to do", async () => {
  setLanguage("en");
  const session = row("session/7", "session", { text: "Garden calendar", folder: "/work/garden", since: at, at });
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows: [session] } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: "session/7" });
  const draw = (props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(Delivered, { store, id: "session/7", visit() {}, open() {}, ...props })));
  const page = draw({ name: "board.html", text: "<h1>Open garden</h1>" });
  assert.match(page, /<iframe[^>]*class="preview-document"/, "a page is seen as a page");
  assert.ok(page.includes(`aria-label="${ui("desk.raw")}"`), "its source is one press off");
  const map = draw({ name: "beds/map.svg", text: "<svg/>" });
  assert.match(map, /<img[^>]*src="data:image\/svg/, "a drawing is seen as a picture, near or far");
  assert.ok(map.includes(`aria-label="${ui("desk.raw")}"`), "and it was written too");
  assert.match(draw({ name: "dates.csv", text: "Month,Frost\nMarch,2\n" }), /<table>.*Frost/s);
  assert.match(draw({ name: "notes.md", text: "# Notes" }), /<h3[^>]*>Notes<\/h3>/);
  for (const words of ["desk.copy", "desk.save"]) assert.ok(page.includes(`aria-label="${ui(words)}"`), words);
  const file = draw({ name: "beds/plan.md", path: "beds/plan.md", written: 4 });
  assert.match(file, /data-region="output-document"/);
  assert.ok(!file.includes("<h2"), "the head above it has said the name");

  // A patch that names no file cannot be told by files. It is still there to read.
  const hunk = "@@ -1 +1 @@\n-April\n+March", kept = { seq: 6, turn: 1, at, kind: "patch", source: "session/7/turn/1" };
  const { items, ...works } = worksOf(session, { entries: [], at: new Map(), leads: new Map() }, { items: [], turns: [] }, [kept]);
  const piece = await load({ actions: { query: async () => ({ page: { text: hunk } }) } }, session, works, items[0], { part: "whole" }, () => ({ type: "changes", files: [] }));
  assert.equal(items[0].kind, "change");
  assert.deepEqual(piece.content, { type: "code", text: hunk, path: "change.diff" });

  // An address in what is read leads on in the same reader, and leaves the column as it was.
  const went: unknown[] = [];
  opens({ store, pane: { tab: "file", path: "beds/plan.md" }, choose: (pane: Pane) => went.push(pane) }, "map.svg", "beds/plan.md")();
  assert.deepEqual([went, store.pane()], [[{ tab: "file", path: "beds/map.svg", from: undefined }], undefined]);
});

// One question sent to a room in each of two projects. Both hand back a file of one name, and the first answer is given while the other is still out.
const minute = (n: number) => `2026-12-01T04:${n}:00Z`;
const line = (n: number, voice: "person" | "agent" | "other", text: string, fields: object = {}) => row("session/7/entry/" + n, "message", { voice, text, words: { key: "views.entry.message" }, since: minute(n), at: minute(n),
  who: voice === "agent" ? "Orchard" : undefined, evidence: { seq: n, entry: { n, kind: "message" } } as never, ...fields });
const over = (n: number) => row("session/7/turn/" + n, "turn", { who: "Orchard", since: minute(n), ended: minute(n), at: minute(n) });
const place = (room: string) => ({ role: "contact", workspace: room, room: "Prep" });
const reply = (n: number, room: string, text: string, part: string, writer = "9") => line(n, "other", text, { words: { key: "views.entry.service", args: { name: "work" } }, groups: place(room), returned: { task: "task/" + part, writer } });
const sent = (id: string, room: string, text: string, back: number, files = [{ name: "notice.md", bytes: 2048 }]) => ({ ...taskRow(id, "Meeting point", minute(back), { section: "earlier", signal: "ok", detail: { key: "views.now.done" }, groups: place(room), voice: "agent" },
  { ...place(room), answers: "session/7", result: { text, writer: "9", changes: 0, number: 1, reading: false, files } } as never), since: minute(11) });
const asked = [line(10, "person", "Where does everyone meet?"), line(12, "agent", "Asked both."), over(13), reply(20, "Star", "Galaxy Gate at 19:25", "3"), line(21, "agent", "Star has answered. Lake is still out."), over(22),
  reply(30, "Lake", "Reed Bridge at 06:40", "2"), line(31, "agent", "Both have answered."), over(32)];
async function gathered(parts: ReturnType<typeof sent>[], lines = asked) {
  const session = row("session/7", "session", { text: "Weekend notice", who: "Orchard", since: at, at, children: parts.map(({ id }) => id) });
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] }, rows = [session, ...parts, ...lines, row("place/session/7", "page", { children: lines.map(({ id }) => id) })];
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: "session/7" });
  const drawn = entriesOf(session, { rows: store.read().rows, receipts: [] }), works = worksOf(session, drawn, outputsFromConversation("session/7", drawn.entries), [], store.read().rows);
  return { session, store, drawn, works };
}

test("a withdrawn addition cannot become the question behind the result", async () => {
  const { works } = await gathered([], [line(1, "person", "draft"), line(2, "person", "withdrawn", { state: { key: "status.unsaid" } }),
    line(3, "agent", "first"), over(4), line(5, "person", "revise"), line(6, "agent", "second"), over(7)]);
  assert.deepEqual(works.turns.map(turn => turn.ask), ["draft", "revise"]);
});

test("what another project handed back stands with the reply that had it, and leads back to the line that brought it", async () => {
  setLanguage("en");
  const parts = [sent("2", "Lake", "Reed Bridge at 06:40", 30), sent("3", "Star", "Galaxy Gate at 19:25", 20)], { drawn, works } = await gathered(parts);
  const told = works.items.map(({ title, entry, from, told }: any) => [title, entry, from, told]);
  assert.deepEqual(told, [["notice.md", "session/7/entry/20", "# Star / Prep", undefined], ["Meeting point", "session/7/entry/20", "# Star / Prep", true],
    ["notice.md", "session/7/entry/30", "# Lake / Prep", undefined], ["Meeting point", "session/7/entry/30", "# Lake / Prep", true]], "a list with the newest first puts the words over their files");
  const under = (items: unknown[]) => { const ids = withReplyOutputs(drawn.entries, { items }).map(({ id }: any) => id); return ids[ids.findIndex((id: string) => id.endsWith(":outputs")) - 1]; };
  assert.equal(under(works.items), "session/7/entry/31", "not under the answer that said one was still out");
  assert.equal(under(works.items.slice(0, 2)), "session/7/entry/21");
  // Two parts in one room are told apart by what each was asked.
  const twins = await gathered([sent("2", "Lake", "Reed Bridge at 06:40", 30), { ...sent("3", "Lake", "Boat at 07:10", 30), text: "The way over" }]);
  assert.deepEqual([...new Set(twins.works.items.map(({ from }: any) => from))].sort(), ["# Lake / Prep · Meeting point", "# Lake / Prep · The way over"]);
  // What came back before the first line that is here is not laid to the last question.
  const late = await gathered([sent("3", "Star", "Galaxy Gate at 19:25", 20)], [row("session/7/earlier", "earlier", {}), line(40, "person", "Thanks."), line(41, "agent", "Any time.")]);
  assert.ok(late.works.items.every(({ turn }: any) => turn !== "session/7/entry/40"));
});

// One room was asked two things. It answered both in the same words, and a third part came back with a file and no words.
const same = "Checked, see the file.", pair = (id: string, title: string, name: string, more: object = {}) => {
  const part = sent(id, "Lake", same, 30, [{ name, bytes: 2048 }]);
  return { ...part, text: title, task: { ...part.task!, result: { ...part.task!.result!, ...more } } };
};
const checked = [line(10, "person", "Check the gate and the boat."), over(13), reply(20, "Lake", same, "3"), line(21, "agent", "The boat is settled."), over(22), reply(30, "Lake", same, "2"), line(31, "agent", "So is the gate."), over(32),
  reply(40, "Lake", "", "4"), line(41, "agent", "And here is the map."), over(42)];

test("two parts of one room that answer alike each keep their own files, and a later result waits for the line that brings it", async () => {
  setLanguage("en");
  const parts = [pair("2", "Gate", "gate.md"), pair("3", "Boat", "boat.md"), pair("4", "Map", "map.png", { text: "" })];
  const { drawn, works, session, store } = await gathered(parts, checked), at = (works: any) => Object.fromEntries(works.items.map(({ title, entry }: any) => [title, entry]));
  assert.deepEqual(at(works), { "boat.md": "session/7/entry/20", Boat: "session/7/entry/20", "gate.md": "session/7/entry/30", Gate: "session/7/entry/30", "map.png": "session/7/entry/40" });
  assert.deepEqual(Object.fromEntries(works.items.map(({ id, title }: any) => [title, works.owners.get(id) ?? id])), { "boat.md": "task/3", Boat: "task/3", "gate.md": "task/2", Gate: "task/2", "map.png": "task/4" });
  assert.deepEqual(Object.fromEntries(works.items.map(({ title, from }: any) => [title, from.split(" · ")[1]])), { "boat.md": "Boat", Boat: "Boat", "gate.md": "Gate", Gate: "Gate", "map.png": "Map" });
  // As each came back, its files stood under the answer given then.
  const under = (name: string) => { const ids = withReplyOutputs(drawn.entries, { items: works.items.filter(({ title }: any) => title === name) }).map(({ id }: any) => id); return ids[ids.findIndex((id: string) => id.endsWith(":outputs")) - 1]; };
  assert.deepEqual(["boat.md", "gate.md", "map.png"].map(under), ["session/7/entry/21", "session/7/entry/31", "session/7/entry/41"]);

  // The list beside the page leads each of them back to its own line.
  const went: string[] = [], shelf = Overview({ store, pane: { tab: "artifacts" }, subject: session, visit: (_: string, line: string) => went.push(line), artifacts: [] });
  for (const { acts } of shelf.props.groups.find(({ id }: any) => id === "parts").items) acts[0].run();
  assert.deepEqual(went, [30, 30, 20, 20, 40].map(n => "row:session/7/entry/" + n));

  // The boat was sent on again and has a new result. Until that is brought here, the old line does not claim it.
  const again = [parts[0]!, pair("3", "Boat", "boat.md", { writer: "12" }), parts[2]!], card = (await gathered(again, checked)).works;
  assert.equal(at(card)["boat.md"], "session/7/gave/task/3");
  assert.equal(at((await gathered(again, [...checked, reply(50, "Lake", same, "3", "12"), line(51, "agent", "Checked twice."), over(52)])).works)["boat.md"], "session/7/entry/50");
});

test("a request leads from what each of its parts gave back to where that part came back", async () => {
  setLanguage("en");
  const parts = [pair("2", "Gate", "gate.md"), pair("3", "Boat", "boat.md")], who = { key: "views.who", args: { name: "Orchard" } };
  const lead = taskRow("1", "Weekend notice", at, { children: ["task/2", "task/3"] }, {}), back = (n: number, id: string, text: string) => stepRow("task/1", n, "returned", who, "ok", at, { text, returned: { task: "task/" + id, writer: "9" } }, { target: "task/" + id });
  const gave = [stepRow("task/1", 1, "gave", who, "move", at, { text: "Gate" }, { target: "task/2" }), stepRow("task/1", 2, "gave", who, "move", at, { text: "Boat" }, { target: "task/3" })];
  const told = (steps: ReturnType<typeof stepRow>[]) => {
    const rows = new Map([lead, ...parts, ...steps, row("place/task/1", "page", { children: steps.map(({ id }) => id) })].map(one => [one.id, one])), lines = storyOf(lead, rows);
    return { lines, entries: Object.fromEntries(resultsOf(lead, lines, rows, { items: [], turns: [] }).items.map(({ title, entry }: any) => [title, entry])) };
  };
  const whole = told([...gave, back(3, "3", "Boat"), back(4, "2", "Gate")]);
  assert.deepEqual(whole.entries, { "gate.md": "task/1/step/1", Gate: "task/1/step/1", "boat.md": "task/1/step/2", Boat: "task/1/step/2" }, "what came back stands in the hand-over it answers");
  assert.deepEqual(["task/1/step/3", "task/1/step/4"].map(id => whole.lines.at.get(id)), ["task/1/step/2", "task/1/step/1"], "the way back to a line that is drawn in another one leads there");
  // The hand-over is still with the host. The line that brought each one is here.
  assert.deepEqual(told([back(3, "3", "Boat"), back(4, "2", "Gate")]).entries, { "gate.md": "task/1/step/4", Gate: "task/1/step/4", "boat.md": "task/1/step/3", Boat: "task/1/step/3" });
});

test("the list keeps the files of each part under its answer, tells two projects apart and finds a file by where it came from", async () => {
  setLanguage("en");
  const parts = [sent("2", "Lake", "Reed Bridge at 06:40", 30), sent("3", "Star", "Galaxy Gate at 19:25", 20)], { session, store } = await gathered(parts), went: string[] = [];
  const html = renderToStaticMarkup(createElement(Speaking, { store }, createElement(Overview, { store, pane: { tab: "artifacts" }, subject: session, visit: (...to: string[]) => went.push(to.join(" ")), artifacts: [item(2, "output", "notice.md")] })));
  const rows = [...html.matchAll(/<li class="du-outputs-row"([^>]*)>.*?data-outputs-item="([^"]+)".*?<\/li>/gs)].map(([all, has, id]) => ({ id, under: has!.includes("data-under"), apart: all.match(/data-apart="true"[^>]*>([^<]+)</)?.[1] }));
  assert.deepEqual(rows, [{ id: "task/2", under: false, apart: "# Lake / Prep" }, { id: "task/2/file/notice.md", under: true, apart: undefined },
    { id: "task/3", under: false, apart: "# Star / Prep" }, { id: "task/3/file/notice.md", under: true, apart: undefined }, { id: "path/notice.md", under: false, apart: "Top folder" }],
    "the answer above a file has said where both are from");
  assert.match(html, new RegExp(`>${ui("request.parts")}<span[^>]*>2<`), "two parts are two, however many files came with them");
  assert.ok(html.includes("Reed Bridge at 06:40") && html.includes("Galaxy Gate at 19:25"), "each answer shows how it begins");
  assert.equal(html.split(`aria-label="${ui("desk.source")}"`).length - 1, 5, "each leads back to the line that brought it");
});

test("what a part handed back is read beside the list it was opened from, and its own task is one of the things to go to", async () => {
  setLanguage("en");
  const parts = [pair("2", "Gate", "check.md"), pair("3", "Boat", "check.md", { number: 2, overtaken: { key: "views.result.changed" } })], { session, store } = await gathered(parts, checked), went: string[] = [];
  const lead = taskRow("1", "Weekend notice", at, { children: ["task/2", "task/3"] }, {}), rows = store.read().rows as Map<string, any>;
  rows.set(lead.id, lead);
  const desk = (subject: unknown, pane: Pane = { tab: "artifacts" }) => ({ store, pane, subject, visit: (...to: string[]) => went.push(to.join(" ")) });
  const group = (page: any): any => page.props.groups.find(({ id }: any) => id === "parts");
  const shelf = group(Overview({ ...desk(session), artifacts: [] }));
  shelf.items[3].onOpen();
  assert.deepEqual([store.pane(), went], [{ tab: "artifacts", path: "task/3/file/check.md" }, []], "nothing on the page moves");
  shelf.items[2].onOpen();
  assert.deepEqual(store.pane(), { tab: "artifacts", path: "task/3" });
  const draw = (page: unknown, props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(page as never, props as never)));
  for (const [page, subject] of [[Outputs, session], [TaskOutputs, lead]] as const) {
    const read = (path: string) => { const html = draw(page, { ...desk(subject, { tab: "artifacts", path }), index: { artifacts: [], more: false }, earlier() {}, written: () => undefined }); return html.slice(html.indexOf('role="region"')); };
    const words = read("task/3"), file = read("task/3/file/check.md");
    for (const opened of [words, file]) {
      assert.ok(opened.includes(ui("views.result.changed")), "the reading itself warns when it covers the list");
      assert.ok(opened.includes(ui("desk.draft", { number: "2" })));
    }
    assert.ok(!read("task/2").includes(ui("views.result.changed")));
    assert.match(words, /<h2[^>]*>.*Boat/s);
    assert.ok(words.includes(same) && words.includes("# Lake / Prep"), "the words, and where they are from");
    assert.match(file, /aria-label="# Lake \/ Prep · Boat · check\.md"/, "two files of one name are told apart by what is read too");
    assert.match(file, />4 \/ 4</, "previous and next go through what came back");
    for (const html of [words, file]) assert.ok(html.includes(`aria-label="${ui("inspect.artifacts")}"`) || html.includes(`aria-label="${ui("tasks.result")}"`), "the way back to the list");
  }
  // Going to the task itself opens the same thing there.
  shelf.items[3].acts.find((act: any) => act?.id === "task").run();
  assert.deepEqual([went, store.reading("task/3").pane], [["task/3"], { tab: "file", path: "check.md", from: "artifacts" }]);
});

test("the overview lists what the results do, in their order, and opens each of them there with its way back", async () => {
  setLanguage("en");
  const { session, store } = await gathered([sent("2", "Lake", "Reed Bridge at 06:40", 30)]), went: string[] = [], way = { store, subject: session, visit: (...to: string[]) => went.push(to.join(" ")) };
  const made = [item(6, "handBack", undefined, "Dates corrected."), item(5, "output", "beds/count.mjs"), item(4, "patch", undefined, "@@ -2,3 +2,3 @@"), item(3, "read", "soil.csv")];
  const lines = glance(way, overview(made)), groups = Overview({ ...way, pane: { tab: "artifacts" }, artifacts: made }).props.groups;
  assert.deepEqual(lines.map(({ name }: any) => name), [ui("inspect.handBack"), "Meeting point", "notice.md", "count.mjs", ui("inspect.patch")], "what was only read is no result");
  const shelf = groups.slice(0, 4).flatMap(({ items }: any) => items), patch = lines.at(-1);
  assert.deepEqual(lines.map(({ id }: any) => id), shelf.map(({ id }: any) => id));
  assert.deepEqual([patch.says, patch.detail], [undefined, ui("views.turn", { number: "1" })], "the head of a patch says nothing to a person");
  for (const [at, { id, onOpen, acts }] of lines.entries()) {
    onOpen();
    const opened = store.pane();
    shelf[at].onOpen();
    assert.deepEqual(opened, store.pane(), id + " opens as it does from the results");
    assert.ok(opened.tab === "artifacts" || opened.from === "artifacts", "Back leads to the results");
    acts.find((act: any) => act?.id === "source").run();
  }
  const turn = "session/7 row:session/7/turn/1", reply = "session/7 row:session/7/entry/30";
  assert.deepEqual(went, [turn, reply, reply, turn, turn]);
});

test("a start that is tried again says why it failed and when the next try is, beside the task and where it waits for the person", async () => {
  const next = "2026-12-01T13:00:00Z", why = "No account is signed in.";
  const task: any = { ...taskRow("1", "Garden calendar", at, {}, { blockers: [{ words: { key: "tasks.wait.retry" }, text: why, next }] } as never),
    signal: "you", section: "needsYou", retryAt: next, detail: { key: "views.now.cannotStart", args: { why } } };
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows: [task] } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: task.id });
  for (const [lang, again, attempt] of [["en", "Trying again", "Retry scheduled for"], ["zh-Hans", "正在重试", "计划重试时间"]] as const) {
    setLanguage(lang);
    const html = renderToStaticMarkup(createElement(Speaking, { store }, createElement(TaskDesk, { row: task, store, visit() {} })));
    const held = html.slice(html.indexOf(again));
    assert.ok(html.includes(again), again);
    assert.match(held, new RegExp(`${attempt} <time[^>]*dateTime="${next}"`, "i"));
    assert.ok(held.includes(why), "the reason stands with the time");
    assert.ok(rowWords({ ...task, task: undefined }, store.read().rows).preview.startsWith(attempt + " "));
  }
  setLanguage("en");
});

test("the files of a task's result are the same lines beside the task as among its results", async () => {
  setLanguage("en");
  const task = taskRow("1", "Garden calendar", at, {}, { result: { text: "Dates corrected.", writer: "9", changes: 0, number: 1, reading: false, files: [{ name: "beds/calendar.md", bytes: 48_213 }, { name: "count.mjs", bytes: 90 }] } } as never);
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows: [task] } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: task.id });
  const draw = (page: unknown, props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(page as never, { store, visit() {}, ...props } as never)));
  const line = (html: string) => html.match(/<li class="du-outputs-row"(?:(?!<\/li>).)*data-outputs-item="file\/beds\/calendar.md".*?<\/li>/s)?.[0] ?? "";
  for (const html of [draw(TaskDesk, { row: task }), draw(TaskOutputs, { subject: task, pane: { tab: "artifacts" } })])
    for (const words of [">calendar.md<", ">beds", "47.1 KB"]) assert.ok(line(html).includes(words), words);
  // The lists of the conversation begin with what is last here.
  const { rows } = store.read(), told = resultsOf(task, storyOf(task, rows), rows, { items: [], turns: [] }).items.map(({ title }: any) => title).reverse();
  assert.deepEqual(told, [ui("tasks.result"), "calendar.md", "count.mjs"], "the words, then the files as they were handed back");
});

// The third version says two o'clock. The person moved the hour while it was read, and the fourth is not back yet.
test("a version the request has moved past says so wherever it is shown, stays to be read, and nobody who read it has failed", async () => {
  const blue = { key: "views.who", args: { name: "Blue" } }, overtaken = { key: "views.result.changed" }, result = { text: "Meet at two.", writer: "9", changes: 0, number: 3, reading: false, files: [{ name: "notice.md", bytes: 90 }] };
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const steps = [stepRow("task/1", 1, "result", blue, "live", at, { text: "Meet at one." }, { draft: 2 }), stepRow("task/1", 2, "result", blue, "live", at, { text: result.text }, { draft: 3 }),
    stepRow("task/1", 3, "overtaken", blue, "rest", at), stepRow("task/1", 4, "unread", blue, "rest", at), stepRow("task/1", 5, "unread", blue, "fail", at, { text: "The provider ended." })];
  const shown = async (more: object, told = steps) => {
    const task = taskRow("1", "Notice", at, {}, { result: { ...result, ...more } } as never), rows = [task, ...told, row("place/task/1", "page", { children: told.map(({ id }) => id) })];
    const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); });
    await store.open({ place: task.id });
    const draw = (page: unknown, props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(page as never, { store, visit() {}, ...props } as never)));
    const lines = storyOf(task, store.read().rows);
    return { column: draw(TaskDesk, { row: task }), list: draw(TaskOutputs, { subject: task, pane: { tab: "artifacts" } }), lines, items: resultsOf(task, lines, store.read().rows, { items: [], turns: [] }).items };
  };
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    const why = ui("views.result.changed"), third = ui("desk.draft", { number: "3" }), old = await shown({ overtaken }), now = await shown({});
    for (const html of [old.column, old.list]) {
      assert.ok(html.includes(why) && html.includes(third) && html.includes(result.text), lang);
      assert.match(html, new RegExp(`data-outputs-item="file/notice\\.md"(?:(?!</li>).)*${why}`, "s"), "a file of it is no more the one to take than its words");
    }
    assert.match(old.column, new RegExp(`download="[^"]*${third}[^"]*"[^>]*>${ui("tasks.downloadEarlier")}<`), "it can still be taken, under a name that says which it is");
    assert.equal(old.items.find((item: any) => item.place === "notice.md")?.revision, 3);
    localLanguage(lang);
    assert.equal(draftName("notice.md", 3), "notice " + third + ".md");
    assert.equal(draftName("notice.md"), "notice.md");
    assert.deepEqual(old.items.map(({ title, version, outdated }: any) => [title, version, outdated]),
      [["notice.md", undefined, why], [ui("tasks.result"), 2, undefined], [ui("tasks.result"), 3, why]]);
    for (const html of [now.column, now.list]) assert.ok(!html.includes(why));
    assert.match(now.column, new RegExp(`download="Notice\\.txt"[^>]*>${ui("tasks.download")}<`));
    assert.deepEqual(old.lines.entries.flatMap(({ review }: any) => review ? [review.state] : []), ["superseded", "stopped", "failed"]);
    // The host counts the versions. Until the story is here nothing else is known of the ones before.
    assert.ok((await shown({ overtaken }, [])).list.includes(third));
  }
  // A part that was sent on again has its last answer still, and it does not pass for the next one.
  setLanguage("en");
  const { session, store, works } = await gathered([pair("2", "Gate", "gate.md"), pair("3", "Boat", "boat.md", { overtaken })], checked), why = ui("views.result.changed");
  assert.deepEqual(works.items.map(({ title, outdated }: any) => [title, outdated]), [["gate.md", undefined], ["Gate", undefined], ["boat.md", why], ["Boat", why]]);
  const { items } = Overview({ store, pane: { tab: "artifacts" }, subject: session, visit() {}, artifacts: [] }).props.groups.find(({ id }: any) => id === "parts");
  assert.deepEqual(items.map(({ name, outdated }: any) => [name, outdated]), [["Gate", undefined], ["gate.md", undefined], ["Boat", why], ["boat.md", why]]);
});
