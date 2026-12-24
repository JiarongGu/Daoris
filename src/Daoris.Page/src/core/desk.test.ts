import { test } from "node:test";
import assert from "node:assert/strict";
import { article, filed, parseMarkdown, plainText } from "@daoris/documents";
import type { PressReply, PressRequest, Row } from "../gen/views.ts";
import { cells, leads, lookOf, relative, Shelf, whole } from "./files.ts";
import { drafts } from "./outputs.ts";
import { Actions } from "./press.ts";

test("a file taken away is every page of one version, and one that changed on the way is refused", async () => {
  const session = { id: "session/7", version: 3 } as Row;
  let stale = false;
  const asked: unknown[] = [];
  const actions = new Actions(async ({ payload }: PressRequest): Promise<PressReply> => {
    const { offset, stamp } = payload as { offset: number; stamp?: string };
    asked.push([offset, stamp]);
    if (stale && offset) return { retryable: false, refusal: { words: { key: "inspect.changed" } } };
    return { retryable: false, page: offset ? { text: "二", stamp: "v1" } : { text: "一", next: 3, stamp: "v1" } };
  }, () => {});
  assert.deepEqual(await whole(actions, session, { mode: "file", path: "a.md" }), { text: "一二" });
  assert.deepEqual(asked, [[0, undefined], [3, "v1"]]);
  stale = true;
  assert.equal((await whole(actions, session, { mode: "file", path: "a.md" })).refusal?.words.key, "inspect.changed");
});

test("a task's drafts are the ones its story tells, the text on the task among them", () => {
  const line = (id: string, draft?: number, text?: string) => ({ id, at: id, text, step: { who: { key: "views.who" }, draft } }) as unknown as Row;
  const rows = new Map([line("1", 1, "first"), line("2"), line("3", 2, "second")].map(row => [row.id, row]));
  rows.set("place/task/a", { id: "place/task/a", children: ["1", "2", "3"] } as unknown as Row);
  const task = (text: string, number: number) => ({ id: "task/a", task: { result: { text, number } } }) as unknown as Row;
  assert.deepEqual(drafts(rows, task("second", 2)).map(({ number, text }) => [number, text]), [[2, "second"], [1, "first"]]);
  const [newest] = drafts(rows, task("third", 3));
  assert.deepEqual([newest!.key, newest!.number, newest!.text, newest!.source], ["current", 3, "third", undefined]);
  // The third draft has files only. The second is the newest text but still belongs to an earlier version.
  const [prior] = drafts(rows, task("", 3));
  assert.equal(prior!.number, 2);
  assert.equal(prior!.overtaken?.key, "desk.previousText");
});

test("a document's own links stay inside the folder, and each kind of file is read as what it is", () => {
  assert.equal(relative("notes/plan.md", "../图/春.md#今日"), "图/春.md");
  for (const outside of ["../../x.md", "/etc/x", "https://a.example/x", "C:\\x"]) assert.equal(relative("notes/plan.md", outside), undefined);
  assert.deepEqual(["a.md", "a.csv", "a.PNG", "a.ts", "LICENSE"].map(lookOf), ["article", "table", "image", "code", "text"]);
  assert.deepEqual(cells('组,"时间, 地点"\r\n白鹭,"08:45\n石帆渡"\r\n', "a.csv"), [["组", "时间, 地点"], ["白鹭", "08:45\n石帆渡"]]);
});

test("a link leads to the web or to a file and line of the work, and anything else stays words", () => {
  assert.deepEqual(leads("https://a.example"), { web: "https://a.example" });
  assert.deepEqual(leads("src/a%20b.cs#L12"), { file: "src/a b.cs", line: 12 });
  assert.deepEqual(leads("C:/work/a.cs:7"), { file: "C:/work/a.cs", line: 7 });
  assert.equal(leads("javascript:alert(1)"), undefined);
});

test("a document keeps nested lists, tables, code and the words it does not know", () => {
  const text = "---\nauthor: x\n---\n# 春\n- [x] 播种\n  1. 土\n- 浇水\n\n| 月 | 数 |\n|---|--:|\n| 3 | **2** |\n\n```ts\n# not a title\n```\nsnake_case_name * 2";
  const [title, list, table, code, last] = parseMarkdown(article(text), filed).blocks;
  assert.ok(title?.type === "heading" && code?.type === "code" && code.language === "ts" && code.text === "# not a title");
  assert.ok(list?.type === "list" && list.items.length === 2 && list.items[0]!.checked && list.items[0]!.children[1]?.type === "list");
  assert.ok(table?.type === "table" && table.align[1] === "right");
  assert.deepEqual(table.rows, [[[{ type: "text", text: "3" }], [{ type: "strong", children: [{ type: "text", text: "2" }] }]]]);
  assert.ok(last?.type === "paragraph" && plainText(last.children) === "snake_case_name * 2");
  // A picture is told apart from a link, and a line of signs under words makes them a heading.
  const [plan, picture] = parseMarkdown("计划\n===\n![图](a.png)", filed).blocks;
  assert.ok(plan?.type === "heading" && plan.level === 1 && picture?.type === "figure" && picture.src === "a.png" && picture.alt === "图");
});

test("the window keeps what was read of a file, once for each version", () => {
  const shelf = new Shelf();
  for (const key of ["a", "b", "a"]) shelf.keep("notes.md", { key, text: key });
  assert.deepEqual(shelf.of("notes.md").map(({ key }) => key), ["b", "a"]);
});
