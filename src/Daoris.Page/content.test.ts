// One drawing of code and changes serves the whole window: what an agent hands over in any form a patch comes in is read, and lines are taken as they stand.
import assert from "node:assert/strict";
import { after, before, test } from "node:test";
import { createElement, type ComponentType } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer, type ViteDevServer } from "vite";
import { type Paper } from "@daoris/documents";
import { alignSequences, diffText, diffWords } from "../../packages/ui/src/developer/core/diff.ts";
import { foldRanges } from "../../packages/ui/src/developer/core/folding.ts";
import { highlightLines } from "../../packages/ui/src/developer/core/highlight.ts";
import { languageName, languageOf, normalLanguage } from "../../packages/ui/src/developer/core/language.ts";
import { formatHunk, parsePatch } from "../../packages/ui/src/developer/core/patch.ts";
import { lineRanges, NO_PICKS, pickAll, pickedLines, pickRun, type DiffPicks } from "../../packages/ui/src/developer/core/picks.ts";
import { joinRange, withoutRange } from "../../packages/ui/src/developer/core/ranges.ts";
import { buildRows, overviewOf } from "../../packages/ui/src/developer/core/rows.ts";
import { components } from "./vite.config.ts";

let server: ViteDevServer, words: typeof import("@daoris/ui/developer"), code: typeof import("./src/atoms/code"), diff: typeof import("./src/atoms/diff"),
  paper: typeof import("./src/atoms/paper"), page: typeof import("./src/atoms/document"), rich: typeof import("./src/atoms/display/rich"), talk: typeof import("@daoris/ui/conversation"), speech: typeof import("./src/core/translate");
before(async () => {
  const here = import.meta.dirname.replaceAll("\\", "/");
  server = await createServer({ configFile: false, root: here + "/src", logLevel: "error", esbuild: { jsx: "automatic" }, optimizeDeps: { noDiscovery: true, include: [] },
    cacheDir: process.env.DAORIS_VITE_CACHE, resolve: components, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  words = await server.ssrLoadModule("/@fs/" + here + "/../../packages/ui/src/developer/index.ts") as typeof words;
  code = await server.ssrLoadModule("/atoms/code.tsx") as typeof code;
  diff = await server.ssrLoadModule("/atoms/diff.tsx") as typeof diff;
  paper = await server.ssrLoadModule("/atoms/paper.tsx") as typeof paper;
  page = await server.ssrLoadModule("/atoms/document.tsx") as typeof page;
  rich = await server.ssrLoadModule("/atoms/display/rich.tsx") as typeof rich;
  talk = await server.ssrLoadModule("/@fs/" + here + "/../../packages/ui/src/conversation/index.ts") as typeof talk;
  speech = await server.ssrLoadModule("/core/translate.ts") as typeof speech;
});
after(() => server.close());
const draw = (part: ComponentType<any>, props: object) => renderToStaticMarkup(createElement(words.DeveloperWordsProvider, { words: words.developerEnglish, children: createElement(part, props) }));

const told = "*** Begin Patch\n*** Update File: notes/april.md\n@@ beds\n # April\n-Sow outside\n+Sow in the greenhouse\n@@\n-Water daily\n+Water at dusk\n" +
  "*** Add File: notes/may.md\n+# May\n+Plant out\n*** Delete File: old.md\n*** End Patch\n";

test("a patch told by file names is read, and lines nobody numbered are given no number", () => {
  const files = parsePatch(told);
  assert.deepEqual(files.map(({ path, status, additions, deletions }) => [path, status, additions, deletions]),
    [["notes/april.md", "modified", 2, 2], ["notes/may.md", "added", 2, 0], ["old.md", "deleted", 0, 0]]);
  assert.equal(files[0]!.hunks.length, 2);
  assert.ok(files[0]!.hunks.every(hunk => hunk.unnumbered));
  assert.match(formatHunk(files[0]!.hunks[0]!), /^@@ beds\n # April\n-Sow outside\n/);
  // Two places in a file are kept apart, though nobody said how far.
  assert.equal(buildRows(files[0]!, { mode: "unified", expansions: {}, threads: [], drafts: [], bars: false }).rows.filter(({ kind }) => kind === "bar").length, 2);
  const html = draw(diff.DiffView, { patch: told });
  assert.doesNotMatch(html, /du-developer-number">\d/);
  assert.match(html, /greenhouse/);
  assert.match(draw(diff.DiffView, { path: "a.md", patch: "@@ -4 +4 @@\n-a\n+b\n" }), /du-developer-number">4/);
});

const said = (file: Parameters<typeof pickedLines>[0], picks: DiffPicks) => pickedLines(file, picks).text.split("\n");

test("lines picked in one column are all of them, and side by side only the side they were picked on", () => {
  const file = diffText("one\ntwo\nfour\n", "one\n2\n3\nfour\n", { path: "a.md" });
  assert.deepEqual(said(file, pickRun(file, NO_PICKS, "n1", "n4")), [" one", "-two", "+2", "+3", " four"]);
  assert.deepEqual(said(file, pickRun(file, NO_PICKS, "n1", "n4", { side: "new" })), [" one", "+2", "+3", " four"]);
  // Lines added on the other side do not part the ones picked on this side.
  assert.deepEqual(said(file, pickRun(file, NO_PICKS, "n4", "n1", { side: "old" })), [" one", "-two", " four"]);
});

test("lines picked apart in a change stay apart, and one can be taken back out", () => {
  const file = parsePatch("@@ -1,4 +1,4 @@\n a\n-b\n+B\n c\n d\n@@ -20 +20 @@\n-t\n+T\n", "a.md")[0]!;
  const two = pickRun(file, pickRun(file, NO_PICKS, "o2", "n2"), "n20", "n20");
  assert.deepEqual(said(file, two), ["@@ -2 +2 @@", "-b", "+B", "@@ -20,0 +20 @@", "+T"]);
  assert.deepEqual(lineRanges(file, two), [{ start: 2, end: 2 }, { start: 20, end: 20 }]);
  assert.equal(pickedLines(file, two).missed, undefined, "nobody asked for what lies between two picks");
  assert.deepEqual(said(file, pickRun(file, two, "n20", "n20", { off: true })), ["-b", "+B"]);
  assert.equal(pickRun(file, pickRun(file, NO_PICKS, "n1", "n1"), "n1", "n1", { off: true }), NO_PICKS);
  // A line in the middle taken out leaves two parts, and picks on both sides keep the lines of both.
  assert.deepEqual(said(file, pickRun(file, pickRun(file, NO_PICKS, "n1", "n4"), "n3", "n3", { off: true })), ["@@ -1,2 +1,2 @@", " a", "-b", "+B", "@@ -4 +4 @@", " d"]);
  assert.deepEqual(said(file, pickRun(file, pickRun(file, NO_PICKS, "o2", "o2", { side: "old" }), "n2", "n2", { side: "new" })), ["-b", "+B"]);
  assert.equal(pickedLines(file, pickAll(file)).lines.length, 7);
});

test("a pick across lines that are not shown takes them where they are known and says how many are missing where they are not", () => {
  const old = Array.from({ length: 30 }, (_, i) => "row " + (i + 1)), now = old.map((line, i) => i === 1 || i === 27 ? line + "!" : line);
  const whole = diffText(old.join("\n"), now.join("\n"), { path: "a.md" }), across = pickedLines(whole, pickRun(whole, NO_PICKS, "n2", "n28"));
  assert.deepEqual(across.lines.filter(({ kind }) => kind !== "del").map(({ text }) => text), now.slice(1, 28));
  assert.equal(across.missed, undefined);
  const patch = parsePatch("@@ -1,2 +1,2 @@\n a\n-b\n+B\n@@ -20,2 +20,2 @@\n s\n-t\n+T\n", "a.md")[0]!, part = pickedLines(patch, pickRun(patch, NO_PICKS, "n2", "n20"));
  assert.deepEqual(part.text.split("\n"), ["@@ -2,0 +2 @@", "+B", "@@ -20 +20 @@", " s"]);
  assert.deepEqual(part.lines.map(({ text }) => text), ["B", "s"]);
  assert.deepEqual(part.missed, { count: 17 });
  assert.equal(words.developerEnglish.pickedMissed(17), "17 lines between are not loaded and not included");
  // Nobody said how far apart these are, so no number is made up.
  const april = parsePatch(told)[0]!, all = pickedLines(april, pickAll(april));
  assert.deepEqual(all.missed, { count: undefined });
  assert.equal(all.text.split("\n").filter(line => line === "@@").length, 2);
  assert.deepEqual(lineRanges(april, pickAll(april)), []);
});

test("lines of a file are picked in several runs, in order and never twice", () => {
  const picked = joinRange(joinRange(joinRange([], { start: 9, end: 9 }), { start: 3, end: 5 }), { start: 6, end: 6 });
  assert.deepEqual(picked, [{ start: 3, end: 6 }, { start: 9, end: 9 }]);
  assert.deepEqual(withoutRange(picked, { start: 4, end: 4 }), [{ start: 3, end: 3 }, { start: 5, end: 6 }, { start: 9, end: 9 }]);
  const html = draw(words.CodeView, { value: "a\nb\nc\nd", defaultSelection: [{ start: 1, end: 1 }, { start: 3, end: 4 }] });
  assert.equal(html.split('aria-selected="true"').length - 1, 3);
  // What was picked can be copied where there is nowhere to send it.
  assert.match(html, /role="toolbar" aria-label="Selected lines"><span role="status">3 lines selected/);
});

test("a log keeps the colours that mark trouble, and files keep the language they had", () => {
  assert.equal(languageOf("build/app.log"), "log");
  assert.equal(normalLanguage("output"), "log");
  const line = "2026-12-23 09:14:02 ERROR src/app.ts:12 failed, 1 warning, 3 passed \"quoted\"";
  assert.deepEqual(highlightLines([line], "log")[0]!.map(({ from, to, kind }) => [kind, line.slice(from, to)]), [["comment", "2026-12-23 09:14:02"], ["failure", "ERROR"],
    ["property", "src/app.ts:12"], ["failure", "failed"], ["warning", "warning"], ["success", "passed"], ["string", "\"quoted\""]]);
  assert.match(draw(code.CodeView, { path: "a.log", text: "fatal: no\n" }), /Output · 1 line.*data-token="failure">fatal/s);
  assert.deepEqual(["a.jsonl", "a.vbproj", "a.config", "a.cshtml", "a.gradle", "a.glsl", ".npmrc", ".dockerignore"].map(name => languageOf(name)),
    ["json", "xml", "xml", "html", "kotlin", "cpp", "ini", "shell"]);
  assert.deepEqual(["a.csproj", "a.ini", "Makefile"].map(name => languageName(languageOf(name))), ["XML", "INI", "Makefile"]);
  assert.deepEqual([["<a b=\"c\"/>", "xml"], ["; note", "ini"], ["key = 1", "ini"], ["# note", "make"]].map(([line, id]) => highlightLines([line!], id!)[0]![0]?.kind), ["tag", "comment", "property", "comment"]);
});

test("what stays and what differs between two texts rebuilds both, near or far apart", () => {
  const far = (name: string) => Array.from({ length: 900 }, (_, i) => name + i);
  const texts: [string[], string[]][] = [[[..."abcabba"], [..."cbabac"]], [[], [..."abc"]], [[..."abc"], []], [[..."axbxc"], [..."abc"]], [[..."abcdef"], [..."uvwxyz"]], [far("old "), far("new ")]];
  for (const [old, now] of texts) {
    for (const anchored of [true, false]) {
      const pairs = [...alignSequences(old, now, anchored)].flatMap((to, from) => to < 0 ? [] : [[from, to] as const]);
      assert.ok(pairs.every(([from, to], i) => old[from] === now[to] && (!i || to > pairs[i - 1]![1])), "a line is paired with its own words, in order");
    }
    const lines = diffText(old.join("\n"), now.join("\n"), { path: "a.md", context: 1000 }).hunks.flatMap(hunk => hunk.lines);
    assert.deepEqual(lines.filter(({ kind }) => kind !== "add").map(({ text }) => text), old);
    assert.deepEqual(lines.filter(({ kind }) => kind !== "del").map(({ text }) => text), now);
  }
});

test("a reworded sentence says which words changed, and another way to end a line changes none", () => {
  const before = "# 告示\n\n白鹭组 08:45 集合。\n带望远镜。\n-- 编辑\n", now = "# 告示\n\n白鹭组 09:20 集合。\n带望远镜。\n谢谢。\n";
  const [hunk] = diffText(before, now, { path: "a.md" }).hunks;
  assert.deepEqual(hunk!.lines.filter(({ kind }) => kind !== "context").map(({ kind, text, oldLine, newLine }) => [kind, text, oldLine, newLine]), [
    ["del", "白鹭组 08:45 集合。", 3, undefined], ["add", "白鹭组 09:20 集合。", undefined, 3], ["del", "-- 编辑", 5, undefined], ["add", "谢谢。", undefined, 5]]);
  const line = "白鹭组 09:20 集合。";
  assert.deepEqual(diffWords("白鹭组 08:45 集合。", line)!.new.map(({ from, to }) => line.slice(from, to)), ["09", "20"]);
  assert.deepEqual(diffText(before, before.replaceAll("\n", "\r\n"), { path: "a.md" }).hunks, []);
});

test("where the changes stand is marked beside a long comparison, in either layout", () => {
  const old = Array.from({ length: 40 }, (_, i) => "row " + i), file = diffText(old.join("\n"), old.map((line, i) => i === 9 ? "new" : line).concat("end").join("\n"), { path: "a.md", context: 40 });
  const { count, marks, placeAt } = overviewOf([file], "unified");
  assert.equal(count, 42);
  assert.deepEqual(marks, [{ row: 9, tone: "changed" }, { row: 10, tone: "changed" }, { row: 41, tone: "added" }]);
  assert.deepEqual(placeAt(41), { file: file.id, side: "new", line: 41 });
  assert.equal(overviewOf([file], "split").marks[0]!.row, 9);
  assert.match(draw(diff.DiffView, { before: old.join("\n"), after: old.map(line => line + "!").join("\n"), path: "a.md" }), /du-developer-ruler/);
});

test("a patch of many files is copied whole, as it was handed over", () => {
  assert.match(draw(diff.DiffView, { patch: told }), /aria-label="Copy as patch/);
});

test("one file is named once with its tools, and what can't be read as a patch is still shown", () => {
  const html = draw(diff.DiffView, { path: "notes/april.md", patch: "@@ -1,2 +1,2 @@\n # April\n-Sow outside\n+Sow inside\n", open() {} });
  assert.equal(html.split("april.md</").length - 1, 1);
  for (const name of ["Previous change", "Next change", "Find in changes", "Open file", "Copy as patch"]) assert.match(html, new RegExp(`aria-label="${name}`), name);
  assert.match(draw(diff.DiffView, { patch: "nothing here is a patch" }), /nothing here is a patch/);
});

test("a language is known by the first line when the name does not say, and a page folds by its headings", () => {
  assert.equal(languageOf("run", "#!/usr/bin/env python\n"), "python");
  assert.equal(languageOf("data", "{\n  \"a\": 1\n}\n"), "json");
  const lines = ["# One", "a", "## Two", "b", "```", "# not one", "```", "", "# Three", "c"];
  assert.deepEqual(foldRanges(lines, 4, "markdown").ranges.map(({ start, end }) => [start, end]), [[0, 6], [2, 6], [8, 9]]);
});

test("a long file opens on its line, says when more is to come and keeps a block of code in its place", () => {
  const html = draw(code.CodeView, { path: "a.py", text: "def a():\n    return 1\n", first: 40, line: 41, more() {} });
  assert.match(html, /aria-rowindex="41"[^>]*data-tone="accent"/);
  assert.match(html, /2\+ lines/);
  assert.match(draw(code.CodeBlock, { text: "@@ -1 +1 @@\n-a\n+b\n", language: "diff" }), /du-developer-diff/);
  assert.match(draw(code.CodeBlock, { text: "const a = 1;", language: "ts" }), /data-token="keyword">const/);
});

test("a document keeps its tracked changes and spans on the page, and what it says of itself is in the person's language", t => {
  t.after(() => speech.setLanguage("system"));
  const said = (text: string) => ({ type: "text" as const, text });
  const flow: Paper["flow"] = { blocks: [{ id: "p", type: "paragraph", children: [{ type: "label", label: "comment", value: "Lin" }, said(" "), { type: "removed", children: [said("Wed")] }, { type: "added", children: [said("Thu")] }] },
    { id: "g", type: "grid", head: 1, rows: [[{ children: [{ id: "c", type: "paragraph", children: [said("Time")] }], wide: 2 }, { children: [], tall: 2 }], [{ children: [] }, { children: [] }]] }] };
  const shown = (language: string) => { speech.setLanguage(language); return draw(paper.Flow, { body: flow }) + draw(paper.Leaves, { leaves: [{ width: 10, height: 10, items: [], text: "" }], zoom: 100 }); };
  const [english, chinese] = ["en", "zh-Hans"].map(shown);
  assert.match(english!, /Comment by Lin <del[^>]*>Wed<\/del><ins[^>]*>Thu<\/ins>[^]*<th colSpan="2">[^]*<th rowSpan="2">[^]*aria-label="Page 1"/);
  assert.match(chinese!, /Lin 的批注 <del[^]*aria-label="第 1 页"/);
  // Why one cannot be read is a code in the package and a sentence here.
  for (const trouble of ["locked", "damaged", "older"]) assert.notEqual(speech.say({ key: "desk." + trouble }), "desk." + trouble);
});

test("a text means the same said in a conversation, read as a file and shown by an extension", () => {
  const text = "1、先核对日期\n2、再写说明\n\n> [!WARNING]\n> 别覆盖旧稿\n\n结论见四月的记录[^源]，全文在[日历](notes/calendar.md)。\n\n[^源]: 由**林**抄录\n";
  const visit = () => {}, follow = (to: string) => to === "notes/calendar.md" ? visit : undefined;
  const places = {
    said: draw(talk.Prose, { text, onLink: visit }), result: draw(page.Document, { text, breaks: true }), file: draw(page.DocumentPreview, { path: "a.md", text, complete: true, follow }),
    extension: draw(rich.Rich, { text, visit }),
  };
  for (const [place, html] of Object.entries(places)) {
    assert.match(html, /<ol[^>]*><li[^>]*><p[^>]*>先核对日期<\/p><\/li><li[^>]*><p[^>]*>再写说明</, place);
    assert.match(html, /role="note"[^>]*data-tone="warning"[^]*别覆盖旧稿/, place);
    // A note has a mark in the words and its own place under them. It never turns into an address.
    assert.match(html, /四月的记录<sup[^>]*><button[^>]*data-du-note="源"[^>]*>1<\/button><\/sup>，全文在[^]*<section[^>]*>[^]*由<strong>林<\/strong>抄录/, place);
    assert.doesNotMatch(html, /\[\^|<a [^>]*href="(?:由|%E7%94%B1|#)/, place);
  }
  // Where the address leads is what each place adds.
  assert.match(places.said, /<button[^>]*title="notes\/calendar.md"[^>]*>日历/);
  assert.match(places.result, /<span title="notes\/calendar.md">日历/);
  assert.match(places.file, /<button[^>]*class="reference" title="notes\/calendar.md">日历/);
  assert.match(places.extension, /全文在<span data-page-slot=""><span>日历/);
  // A file may only have wrapped its lines. Whoever speaks broke them.
  assert.doesNotMatch(draw(page.DocumentPreview, { path: "a.md", text: "一行\n二行", complete: true }), /<br/);
  for (const html of [draw(page.Document, { text: "一行\n二行", breaks: true }), draw(rich.Rich, { text: "一行\n二行", visit })]) assert.match(html, /一行<br\/>二行/);
});

test("a page keeps its own reader for code and tables in written words, and fetches no picture by itself", () => {
  const rows = Array.from({ length: 201 }, (_, i) => `| ${i} | **${i}** |`).join("\n");
  const html = draw(page.Document, { text: "# 春\n| 月 | 数 |\n|---|--:|\n" + rows + "\n\n```ts\nconst a = 1;\n```\n\n```diff\n@@ -1 +1 @@\n-a\n+b\n```\n\n![远处](https://a.example/a.png)\n\n![近处](data:image/png;base64,AA==)" });
  assert.match(html, /<h3[^>]*data-level="1"[^>]*>春/);
  assert.match(html, /class="grid" role="region"[^>]*>[^]*<th scope="col" data-align="right"><span[^>]*>数<[^]*<strong>199<\/strong>[^]*Showing 200 of 201 rows/);
  assert.doesNotMatch(html, /<strong>200</);
  assert.match(html, /data-token="keyword">const[^]*du-developer-diff/);
  assert.match(html, /<a target="_blank" rel="noreferrer" href="https:\/\/a.example\/a.png"[^>]*>远处<\/a>/);
  assert.deepEqual([...html.matchAll(/<img [^>]*src="([^"]*)/g)].map(([, src]) => src), ["data:image/png;base64,AA=="]);
  const line = draw(rich.RichLine, { text: "见 **四月**\n的 [记录](https://a.example)[^1]", visit() {} });
  assert.match(line, /^<span[^>]*>见 <strong>四月<\/strong> 的 <span[^>]*><a class="shown-link inline"[^>]*>记录[^]*\[\^1\]<\/span>$/);
});
