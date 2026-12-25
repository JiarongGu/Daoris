// What a reply handed over, as the components tell it: one row for one thing, the work that led to it kept apart, and the way back to its question.
import assert from "node:assert/strict";
import { after, before, test } from "node:test";
import { createElement, type ComponentType } from "react";
import { renderToString } from "react-dom/server";
import { createServer, type ViteDevServer } from "vite";
import type { OutputItem, OutputsProviderProps, OutputsState } from "@daoris/ui/outputs";
import { components } from "./vite.config.ts";

type Library = typeof import("@daoris/ui/outputs");
let server: ViteDevServer, library: Library;
before(async () => {
  const page = import.meta.dirname.replaceAll("\\", "/");
  server = await createServer({ configFile: false, root: page + "/src", logLevel: "error", esbuild: { jsx: "automatic" }, optimizeDeps: { noDiscovery: true, include: [] },
    resolve: components, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  library = await server.ssrLoadModule("/@fs/" + page + "/../../packages/ui/src/outputs/index.ts") as Library;
});
after(() => server.close());

test("the host can supply the clipboard for output controls when the browser cannot copy", async () => {
  const { ClipboardWriter, useCopy } = await server.ssrLoadModule("@daoris/ui/foundation") as typeof import("@daoris/ui/foundation");
  const writes: string[] = [];
  let copy!: ReturnType<typeof useCopy>["copy"];
  function Reader() {
    copy = useCopy().copy;
    return null;
  }
  const write = async (text: string) => { writes.push(text); return writes.length === 1; };
  renderToString(createElement(ClipboardWriter.Provider, { value: write }, createElement(Reader)));
  assert.equal(await copy(() => "one\ntwo"), true);
  assert.equal(await copy("again"), false);
  assert.deepEqual(writes, ["one\ntwo", "again"]);
});

const session = "garden", path = "garden/calendar.md";
const item = (id: string, turn: string, more: Partial<OutputItem>): OutputItem => ({ id, session, turn, kind: "tool", state: "done", title: id, ...more });
const changed = (turn: string, ...changes: [path: string, added: number, removed: number][]) =>
  item(turn + ":changes", turn, { kind: "change", title: "changes of " + turn, changes: changes.map(([path, added, removed]) => ({ path, added, removed })) });
const file = item("file", "late", { kind: "document", title: "calendar.md", place: path, series: "file" });
const turns = [{ id: "early", session, ask: "Check the frost dates" }, { id: "late", session, ask: "Move the beans" }];

function drawn(part: ComponentType<any>, props: object, items: OutputItem[], start: OutputsProviderProps["startView"] = { seen: {} }, given: Partial<OutputsProviderProps> = {}) {
  let state: OutputsState | undefined;
  const Read = () => { state = library.useOutputs(); return createElement(part, props); };
  const html = renderToString(createElement(library.OutputsProvider, { ...given, session, items, turns, startView: start, children: createElement(Read) })).replaceAll("<!-- -->", "");
  return { html, state: state! };
}
const count = (html: string, words: string | RegExp) => html.split(words).length - 1;

test("a file and the lines changed in it are one thing, and what an earlier reply changed stays under it", () => {
  const own = library.bundleOutputs([changed("early", [path, 5, 1]), changed("late", ["garden\\calendar.md", 2, 2], ["garden/squash.md", 1, 0]), file]);
  assert.deepEqual(own.map(({ item, change, review, earlier }) => [item.id, change?.added, review?.id, earlier.map(({ item, change }) => [item.id, change?.added])]), [
    ["late:changes", 1, "late:changes", []],
    ["file", 2, "late:changes", [["early:changes", 5]]],
  ]);
  // Two files that only share a place are not versions of each other: that is for the host to say.
  assert.equal(library.bundleOutputs([{ ...file, series: undefined }, { ...file, id: "other", series: undefined }]).length, 2);
});

test("a version the host says no longer stands gives its reason until a newer one is there, in a row and where it is read", async () => {
  const draft = (version: number, more: Partial<OutputItem> = {}) => item("v" + version, "late", { kind: "report", title: "Notice", series: "notice", version, content: { type: "markdown", text: "Meet at " + version }, ...more });
  const reason = "The hour has moved", first = draft(1), second = draft(2, { outdated: reason });
  assert.deepEqual([first, second].map(one => library.isOutputOutdated(one, [first, second])), [true, true]);
  const row = (items: OutputItem[]) => drawn(library.OutputList, {}, items).html, read = (items: OutputItem[]) => drawn(library.OutputReader, { item: second }, items).html;
  for (const html of [row([first, second]), read([first, second])]) assert.equal(count(html, reason), 1);
  const third = draft(3);
  assert.equal(count(row([first, second, third]), reason), 0, "what came after it says enough");
  const shelf = renderToString(createElement(library.ShelfRows, { items: [{ id: "a", name: "notice.md", place: "beds", outdated: reason, onOpen() {} }] }));
  assert.match(shelf, new RegExp(reason + " · beds"), "it comes first, so a narrow column keeps it");
});

test("a review that was let go or stopped is told apart from one that failed", async () => {
  const { ReviewCard } = await server.ssrLoadModule("@daoris/ui/conversation") as typeof import("@daoris/ui/conversation");
  const tone = (state: "failed" | "stopped" | "superseded") => {
    const html = renderToString(createElement(ReviewCard, { review: { id: "r", from: { id: "b", name: "Blue", kind: "agent" }, subject: "Notice", state, findings: [] } }));
    return [html.match(/du-foundation-badge[^"]*du-foundation-status-(\w+)/)?.[1], html.match(/aria-label="([^"]+)"/)?.[1]];
  };
  const [failed, stopped, superseded] = (["failed", "stopped", "superseded"] as const).map(tone);
  assert.equal(failed![0], "danger");
  for (const one of [stopped, superseded]) assert.notEqual(one![0], "danger");
  assert.equal(new Set([failed![1], stopped![1], superseded![1]]).size, 3);
});

test("a reply shows what it handed over once, and says nothing of work the lines above already tell", () => {
  const items = [item("read", "early", {}), item("run", "late", { kind: "command", state: "failed", problem: "No frost date" }), changed("late", [path, 2, 2]), file];
  const late = drawn(library.ReplyOutputs, { turn: "late" }, items);
  assert.equal(count(late.html, "<li"), 1);
  assert.match(late.html, /calendar\.md/);
  assert.doesNotMatch(late.html, /No frost date/, "a step is read where it stands or in the panel");
  assert.doesNotMatch(late.html, /1 failed|1 项没成|1 step|过程 1 项/, "delivery rows never present an attempt as the outcome");
  assert.equal(drawn(library.ReplyOutputs, { turn: "early" }, items).html, "");
  // The file and its change are one thing to read, so they are one thing that is new.
  assert.deepEqual([...late.state.unseen], ["run", "file"]);
  assert.equal(late.state.made.length, 1);
});

test("the panel puts what was handed over before the work, folds what is long and never folds away what failed", () => {
  const steps = Array.from({ length: 12 }, (_, n) => item("step-" + n, "late", { title: `step ${n}.`, ...n ? {} : { state: "failed", problem: "No frost date" } }));
  const items = [item("read", "early", { title: "an early step" }), ...steps, changed("late", [path, 2, 2]), file], { html, state } = drawn(library.OutputList, {}, items);
  assert.ok(html.indexOf("calendar.md") < html.indexOf("step 11."));
  assert.match(html, /No frost date/);
  assert.doesNotMatch(html, /step 3\.|an early step/);
  assert.match(html, /Check the frost dates/);
  assert.deepEqual(library.outputOrder(items, turns, state.view), [[{ id: "file" }], [{ id: "late:changes", file: path }], [...steps.map(({ id }) => ({ id })), { id: "read" }]],
    "what was handed over, what changed in it and the work are each gone through by themselves");
  // Looking for a file finds that file, and not every other one the same reply changed.
  const both = [changed("late", [path, 2, 2], ["garden/squash.md", 1, 0])];
  const found = drawn(library.OutputList, {}, both, { seen: {}, query: "squash" }).html;
  assert.ok(found.includes("garden/squash.md") && !found.includes("calendar"));
});

test("the panel shows how a file begins, keeps the end of a long name and says once what it is", () => {
  const long = "autumn planting plan for the south beds and the greenhouse.md";
  const words = item("words", "late", { kind: "document", title: "calendar.md", place: "calendar.md", content: { type: "markdown", text: "# Plant in March" } });
  const map = item("map", "late", { kind: "image", title: "map.png", place: "beds/map.png", content: { type: "image", src: "data:image/png;base64,AA==", alt: "beds" } });
  const code = item("code", "late", { kind: "file", title: "count.mjs", place: "count.mjs" }), plan = item("plan", "late", { kind: "document", title: long, place: long });
  const items = [item("read", "late", { title: "a step" }), plan, map, words, code], { html } = drawn(library.OutputList, {}, items);
  const shown = [...html.matchAll(/<li class="du-outputs-row"([^>]*)>.*?data-outputs-item="([^"]+)"/g)].map(([, has, id]) => [id, has!.includes("data-card")]);
  assert.deepEqual(shown, [["words", true], ["map", true], ["code", false], ["plan", false], ["read", false]], "what can be looked at leads");
  assert.match(html, /Plant in March/);
  assert.match(html, /aria-hidden="true">greenhouse\.md<|aria-hidden="true">[^<]*\.md</, "the kind of file stays in sight however narrow the list");
  assert.doesNotMatch(html, />(?:文档|图片|文件)</, "the icon has said so");
  assert.match(html, />beds</);
  assert.match(drawn(library.OutputDesk, {}, items, { seen: {}, placement: "side", reading: "code" }).html, />3 \/ 4</, "previous and next follow the order on the page");
  const asked: string[] = [], given = { onPeek: (one: OutputItem) => { asked.push(one.id); return one.id === "plan" ? { type: "text" as const, text: "Dig in October" } : undefined; } };
  assert.match(drawn(library.OutputList, {}, items, { seen: {} }, given).html, /Plant in March.*Dig in October/s);
  assert.ok(!asked.includes("read"), "a step is not something to look at");
  const loose = item("photos", "late", { kind: "file", title: "活动照片（压缩后）.zip" });
  assert.match(drawn(library.OutputList, {}, [loose]).html, /class="du-outputs-ellipsis">[^<]+<\/span><span aria-hidden="true">[^<]*\.zip</, "a name of middling length keeps its kind too, wherever it stands");
});

test("what is still being fetched is neither called nothing nor new", () => {
  const waiting = { waiting: true };
  const { html } = drawn(library.OutputList, {}, [], { seen: {} }, waiting);
  assert.match(html, /role="status"[^>]*>正在取内容</);
  assert.doesNotMatch(html, /还没有产出/);
  assert.match(drawn(library.OutputList, {}, []).html, /还没有产出/);
  assert.equal(drawn(library.OutputList, {}, [file], { seen: {} }, waiting).state.unseen.size, 0, "what was there before is told apart only once all of it is here");
});

test("a reader counts what was handed over, and says where the whole of it is only when it is not all here", () => {
  const code = item("code", "late", { kind: "file", title: "a.mjs", place: "a.mjs", content: { type: "code", text: "export {}\n" } }), step = item("step", "late", { kind: "command", place: "log.txt", content: { type: "terminal", text: "ok" } });
  const items = [step, code, item("notes", "late", { kind: "document", title: "notes.md", place: "notes.md" })];
  const read = (id: string, all: OutputItem[]) => drawn(library.OutputDesk, {}, all, { seen: {}, placement: "side", reading: id }).html.match(/<article.*<\/article>/s)![0];
  const whole = read("code", items);
  assert.match(whole, />2 \/ 2</);
  assert.doesNotMatch(whole, /全部 1 行|完整结果/);
  assert.doesNotMatch(whole, /<span><\/span>/, "a short name leaves no room for an ellipsis before it");
  assert.match(read("step", items), /完整结果/);
  const cut = read("code", [step, { ...code, extent: { unit: "line", shown: 1, total: 90 } }]);
  assert.match(cut, /前 1 行.*完整结果/s);
  assert.doesNotMatch(cut, /1 \/ 1/);
});

test("a single changed file is read without a list of files, and several keep it", async () => {
  const { parsePatch } = await server.ssrLoadModule("/@fs/" + import.meta.dirname.replaceAll("\\", "/") + "/../../packages/ui/src/developer/index.ts") as typeof import("@daoris/ui/developer");
  const review = (...names: string[]) => drawn(library.OutputContentView, { look: "reader", item: item("change", "late", { kind: "change" }),
    content: { type: "changes", files: parsePatch(names.map(name => `--- a/${name}\n+++ b/${name}\n@@ -1 +1 @@\n-April\n+March\n`).join("")) } }, []).html;
  const one = review("calendar.md"), two = review("calendar.md", "notes.md");
  assert.ok(one.includes("March") && two.includes("March"));
  assert.deepEqual([one, two].map(html => ["变更的文件", "下一份"].map(words => html.includes(words))), [[false, false], [true, true]]);
});

test("the files stand between an answer and the line that ends its turn", () => {
  const from = { id: "me", name: "Me", kind: "person" as const }, agent = { id: "a", name: "Orchard", kind: "agent" as const };
  const entries = library.withReplyOutputs([
    { id: "late", kind: "message", message: { id: "late", from, text: "Move the beans" } },
    { id: "answer", kind: "message", message: { id: "answer", from: agent, text: "Moved." } },
    { id: "end", kind: "turn", turn: { id: "end", state: "done" } },
  ], { items: [item("read", "late", { title: "a step" }), file] });
  assert.deepEqual(entries.map(({ id }) => id), ["late", "answer", library.replyOutputsId("late"), "end"]);
  const own = entries[2]!;
  assert.ok(own.kind === "custom" && own.text?.includes("calendar.md") && !own.text.includes("a step"), "a word is found only where it is drawn");
});

// Two projects handed back a file of one name, and this conversation has one of its own at the same place.
const notice = (id: string, more: Partial<OutputItem> = {}) => item(id, "late", { kind: "document", title: "notice.md", place: "garden/notice.md", ...more });
const lake = notice("lake", { from: "# Lake / Prep", size: 2048 }), star = notice("star", { from: "# Star / Prep" });
const row = (html: string, id: string) => html.match(new RegExp(`<li (?:(?!</li>).)*data-outputs-item="${id}".*?</li>`, "s"))![0];

test("a file from another project keeps its own line, says where it came from and is found by it", () => {
  const own = library.bundleOutputs([changed("late", ["garden/notice.md", 3, 1]), lake, star]);
  assert.deepEqual(own.map(({ item, change }) => [item.id, change?.added]), [["late:changes", 3], ["lake", undefined], ["star", undefined]], "lines changed here are no part of a file made elsewhere");
  for (const [part, props] of [[library.ReplyOutputs, { turn: "late" }], [library.OutputList, {}]] as const) {
    const { html } = drawn(part, props, [notice("mine"), lake, star]);
    assert.match(row(html, "lake"), /data-apart="true"[^>]*># Lake \/ Prep</);
    assert.match(row(html, "star"), /data-apart="true"[^>]*># Star \/ Prep</);
    assert.match(row(html, "mine"), /data-apart="true"[^>]*>garden</);
    assert.match(row(html, "lake"), /title="# Lake \/ Prep · garden\/notice\.md"/, "the whole of it is there to point at");
    assert.equal(count(row(html, "lake"), "# Lake / Prep<"), 1, "and is told once");
  }
  assert.deepEqual(library.searchOutputs([notice("mine"), lake, star], "lake").map(({ id }) => id), ["lake"]);
  const twins = drawn(library.ReplyOutputs, { turn: "late" }, [lake, notice("other", { from: "# Lake / Prep", place: "beds/notice.md" })]).html;
  assert.match(row(twins, "other"), /data-apart="true"[^>]*># Lake \/ Prep · beds</, "one project can hand back two of one name");
});

test("a reply leaves out what the conversation has told in full, and the panel still has it", () => {
  const told = item("told", "late", { kind: "report", title: "Meeting point", from: "# Lake / Prep", told: true, content: { type: "markdown", text: "Reed Bridge at 06:40" } });
  assert.equal(drawn(library.ReplyOutputs, { turn: "late" }, [told]).html, "");
  const { html, state } = drawn(library.OutputList, {}, [told]);
  assert.match(html, /Meeting point/);
  assert.equal(state.made.length, 1);
  const from = { id: "me", name: "Me", kind: "person" as const };
  const own = library.withReplyOutputs([{ id: "late", kind: "message", message: { id: "late", from, text: "Where do we meet?" } },
    { id: "back", kind: "message", message: { id: "back", from: { ...from, kind: "agent" }, text: "Reed Bridge at 06:40" } }], { items: [told] }).at(-1)!;
  assert.ok(own.kind === "custom" && !own.text, "a search does not stop at a line that is not drawn");
});

test("a reply with many files stays short, keeps the kind of each and leads to all of them", () => {
  const long = "autumn planting plan for the south beds and the greenhouse.md";
  const many = Array.from({ length: 9 }, (_, n) => item("f" + n, "late", { kind: "document", title: n < 8 ? `bed ${n}.mjs` : long, place: n < 8 ? `beds/bed ${n}.mjs` : long })), { html } = drawn(library.ReplyOutputs, { turn: "late" }, many);
  assert.equal(count(html, 'class="du-outputs-row"'), 4);
  assert.match(row(html, "f8"), /aria-hidden="true">[^<]*\.md</, "a long name keeps its end under a reply too");
  assert.match(html, /展开另外 5 项/);
  // What can be looked at leads, as beside the conversation, so what is folded away is not what was asked for.
  const seen = { onPeek: (one: OutputItem) => one.id === "f2" ? { type: "text" as const, text: "Dig" } : undefined }, order = (part: ComponentType<any>, props: object) =>
    [...drawn(part, props, many, { seen: {} }, seen).html.matchAll(/data-outputs-item="([^"]+)"/g)].map(([, id]) => id);
  assert.deepEqual(order(library.ReplyOutputs, { turn: "late" }), ["f2", "f8", "f7", "f6"]);
  assert.deepEqual(order(library.OutputList, {}).slice(0, 4), ["f2", "f8", "f7", "f6"]);
  assert.match(html, /在旁边看全部 9 项/);
  assert.doesNotMatch(drawn(library.ReplyOutputs, { turn: "late" }, many.slice(0, 5)).html, /展开另外|在旁边看全部/, "one more is shown rather than traded for a button");
});

// Rows as a list that knows no conversation has them. `query` is what the person looks for.
type Shelved = import("@daoris/ui/outputs").ShelfItem;
const shelved = (items: Partial<Shelved>[], { query = "", last }: { query?: string; last?: string } = {}) => {
  const memory = Object.assign(library.createShelfMemory(), { query, last });
  const list = createElement(library.Shelf, { label: "Results", groups: [{ id: "parts", title: "Parts", peeks: 0, items: items.map(item => ({ name: item.id!, onOpen() {}, ...item }) as Shelved) }] });
  return renderToString(createElement(library.ShelfSplit, { list, label: "Results", memory })).replaceAll("<!-- -->", "");
};
const answer = (n: number, files: number): Partial<Shelved>[] => [{ id: "a" + n, name: "Part " + n, from: "# Lake / Prep · Part " + n, says: "# Checked, see the file.\n\nThe boat leaves at 07:1" + n, icon: "chat" },
  ...Array.from({ length: files }, (_, at) => ({ id: `a${n}/f${at}`, name: "check.md", place: at ? "beds/" + at : "", from: "# Lake / Prep · Part " + n, under: true }))];

test("a row gives where it is from and what it says a line of their own, and says neither twice", () => {
  const html = shelved([...answer(1, 1), ...answer(2, 1), { id: "own", name: "count.mjs", place: "scripts" }]);
  const lead = row(html, "a1");
  assert.match(lead, /data-below="true"/, "a narrow list puts it under the name");
  assert.match(lead, /># Lake \/ Prep</, "its name is not said again after the place");
  assert.match(lead, /data-says="true"[^>]*>The boat leaves at 07:11</, "two that begin alike are shown from where they differ");
  assert.match(row(shelved(answer(1, 0)), "a1"), /data-says="true"[^>]*>Checked, see the file\. The boat leaves at 07:11</, "one alone from its beginning, without the marks it was written with");
  assert.doesNotMatch(row(html, "a1/f0"), /# Lake/, "the row above has said it");
  assert.doesNotMatch(row(html, "own"), /data-below/, "a file whose name is enough stays one line");
  assert.match(html, />Parts<span[^>]*>3</, "files are not counted as parts");
});

test("every answer is in sight however many files came with one, and a file read last is not folded away", () => {
  const items = [...answer(1, 8), ...answer(2, 1), ...answer(3, 0)], ids = (html: string) => [...html.matchAll(/data-outputs-item="([^"]+)"/g)].map(([, id]) => id);
  assert.deepEqual(ids(shelved(items)), ["a1", "a1/f0", "a1/f1", "a1/f2", "a2", "a2/f0", "a3"]);
  const back = shelved(items, { last: "a1/f6" });
  assert.deepEqual(ids(back), ["a1", "a1/f0", "a1/f1", "a1/f2", "a1/f6", "a2", "a2/f0", "a3"]);
  assert.match(row(back, "a1/f6"), /data-last="true"/, "and is marked, so it is found again among others of its name");
  assert.match(row(back, "a1/f2"), />2</, "two files of one name under one answer are told apart by their folders");
});

test("looking for words finds them inside an answer and shows the line that has them", () => {
  const html = shelved([...answer(1, 1), ...answer(2, 1)], { query: "07:12" });
  assert.match(html, /data-outputs-item="a2"/);
  assert.doesNotMatch(html, /data-outputs-item="a1"/);
  assert.match(row(html, "a2"), /data-says="true"[^>]*>The boat leaves at <mark[^>]*>07:12<\/mark>/);
  const told = item("told", "late", { kind: "report", title: "Boat", from: "# Lake / Prep · Boat", told: true, content: { type: "markdown", text: "Checked.\n\nThe last boat is at 17:30." } });
  assert.match(drawn(library.OutputList, {}, [told, file], { seen: {}, query: "17:30" }).html, /The last boat is at <mark[^>]*>17:30</, "the panel beside a conversation does the same");
});

test("one file is one line wherever it stands, and a column of the host's own can hold it", () => {
  const report = item("report", "late", { kind: "document", title: "calendar.md", place: path, size: 48_213 }), kept = { id: "report", name: "calendar.md", place: "garden", bytes: 48_213, onOpen() {} };
  const drawnAs = (html: string) => [...row(html, "report").matchAll(/class="(du-outputs-[^"]*)"/g)].map(([, name]) => name);
  const beside = renderToString(createElement(library.ShelfRows, { items: [kept] })).replaceAll("<!-- -->", ""), all = [drawn(library.OutputList, {}, [report]).html, shelved([kept]), beside];
  // The list of a conversation knows the time and what is new, which the others are not told here.
  const known = ["du-outputs-dot", "du-outputs-row-time"], plain = (html: string) => drawnAs(html).filter(name => !name!.includes("acts") && !known.includes(name!));
  for (const html of all) {
    assert.deepEqual(plain(html), plain(beside));
    assert.match(row(html, "report"), /47\.1 KB/, "its size is written one way");
  }
  assert.doesNotMatch(beside, /du-outputs-heading|du-outputs-shelf-find/, "the column around it has a heading and keys of its own");
  const many = renderToString(createElement(library.ShelfRows, { most: 2, items: ["a.md", "b.md", "c.md", "d.md"].map(id => ({ id, name: id, onOpen() {} })) }));
  assert.equal(count(many, 'class="du-outputs-row"'), 2);
});
