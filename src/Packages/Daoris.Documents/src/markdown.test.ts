// What people and agents write, read into one structure at any point of its writing, and written back.
import { test } from "node:test";
import assert from "node:assert/strict";
import { article, filed, parseInline, parseMarkdown, previewText, spoken } from "./markdown.ts";
import { toMarkdown } from "./marked.ts";
import { leavesOf, plainText, placed, together, type Block, type DocumentContent, type Inline } from "./model.ts";

/// A structure in short: what each block is and what it says, so a test reads as the document does.
const inline = (parts: readonly Inline[]): string => parts.map(part => "children" in part ? `${part.type}(${inline(part.children)}${part.type === "link" ? " → " + part.href : ""})`
  : part.type === "text" ? part.text : part.type === "break" ? "⏎" : part.type === "footnote" ? `note(${part.id})` : part.type === "citation" ? `cite(${part.ids})` : `${part.type}(${plainText([part])})`).join("");
const short = (blocks: readonly Block[]): unknown[] => blocks.map(block => {
  switch (block.type) {
    case "heading": return `h${block.level} ${inline(block.children)}`;
    case "paragraph": return inline(block.children);
    case "code": return ["code", block.language ?? "", block.text];
    case "list": return [block.ordered ? `from ${block.start ?? 1}` : "list", ...block.items.map(({ checked, children }) => checked === undefined ? short(children) : [checked, ...short(children)])];
    case "quote": return ["quote", ...short(block.children), ...block.source ? [`by ${inline(block.source)}`] : []];
    case "callout": return [block.tone, ...block.title ? [inline(block.title)] : [], short(block.children)];
    case "toggle": return ["toggle", inline(block.summary), short(block.children)];
    case "table": return ["table", block.head.map(inline), ...block.rows.map(row => row.map(inline))];
    default: return block.type;
  }
});
const said = (text: string) => short(parseMarkdown(text, spoken).blocks), file = (text: string) => short(parseMarkdown(text, filed).blocks), whole = (text: string) => short(parseMarkdown(text).blocks);
const notes = ({ footnotes }: DocumentContent) => footnotes?.map(({ id, children }) => [id, ...short(children)]);

test("an unfinished text is already read: an open fence is code, and a mark half typed keeps its signs or shows as it will be", () => {
  assert.deepEqual(said("Look:\n```ts\nconst a = `b`;\n# not a title"), ["Look:", ["code", "ts", "const a = `b`;\n# not a title"]]);
  assert.equal(inline(parseInline("a **bol")), "a **bol");
  assert.deepEqual(short(parseMarkdown("a **bol", { ...spoken, streaming: true }).blocks), ["a strong(bol)"]);
  assert.deepEqual(short(parseMarkdown("| a | b |\n|--", { ...spoken, streaming: true }).blocks), [["table", ["a", "b"]]]);
});

test("a list keeps what is under each item and a table keeps a pipe that belongs to its cell", () => {
  assert.deepEqual(said("1. Lift\n   - dry\n   - dark\n\n2. Mark\n- [x] done"), [["from 1", ["Lift", ["list", ["dry"], ["dark"]]], ["Mark"]], ["list", [true, "done"]]]);
  assert.deepEqual(said("| a | b |\n|:--|--:|\n| `x|y` | 1 \\| 2 |"), [["table", ["a", "b"], ["code(x|y)", "1 | 2"]]]);
  assert.deepEqual(said("In the year\n2026. It rained"), ["In the year⏎2026. It rained"]);
});

test("marks hold beside Chinese and inside names, and a sentence's stop is no part of its address", () => {
  assert.equal(inline(parseInline("**注意：**先看 snake_case_name")), "strong(注意：)先看 snake_case_name");
  assert.equal(inline(parseInline("见 https://a.example/b_(c)。")), "见 link(https://a.example/b_(c) → https://a.example/b_(c))。");
  assert.deepEqual(file("第一行写到这里\n第二行接着写"), ["第一行写到这里第二行接着写"]);
});

test("a number with a Chinese mark is a list, and a callout is one, in a message, a file and an article alike", () => {
  const text = "1、先备份\n2、再升级\n\n> [!WARNING] 小心\n> 先停服务\n\n> [!NOTE]\n> 只读一次\n\n:::tip 省事的办法\n用脚本\n:::";
  for (const read of [said, file, whole]) assert.deepEqual(read(text), [["from 1", ["先备份"], ["再升级"]], ["warning", "小心", ["先停服务"]], ["note", ["只读一次"]], ["tip", "省事的办法", ["用脚本"]]]);
});

test("a note is a note and never a link, wherever its text says what it holds", () => {
  const text = "水温要低[^1]，再看[^b]。\n\n[^1]: 见 [手册](https://a.example)\n    第二段还在注里\n\n[^b]: 来源";
  for (const options of [spoken, filed, {}]) {
    const content = parseMarkdown(text, options);
    assert.deepEqual(short(content.blocks), ["水温要低note(1)，再看note(b)。"]);
    assert.deepEqual(notes(content)!.map(([id]) => id), ["1", "b"]);
    assert.match(String(notes(content)![0]![1]), /^见 link\(手册 → https:\/\/a\.example\)/);
    assert.equal(content.blocks.flatMap(block => block.type === "paragraph" ? block.children : []).some(part => part.type === "link"), false);
  }
  // What only looks like one stays the words it is: a class of characters, a place in an array, a note nobody wrote or nobody points at.
  for (const words of ["用 [^abc] 排除", "arr[^1]", "见[^9]", "[^1]: 没人引用"]) {
    assert.deepEqual([said(words), file(words)], [[words], [words]]);
    assert.deepEqual(short(parseMarkdown(words, { ...spoken, streaming: true }).blocks), [words]);
  }
});

test("words that were only said lose nothing to an article's marks", () => {
  const text = "设 $HOME 和 $PATH，a == b == c，<div>，&amp;，[@types/node]";
  assert.deepEqual([said(text), file(text)], [[text], [text]]);
  assert.match(String(whole(text)[0]), /，&，cite\(types\/node\)$/);
  // A line of a log is no definition, and a line of dashes under a message is a line; under a passage of a file it makes a heading.
  assert.deepEqual(said("[INFO]: http://a.example/x"), ["[INFO]: link(http://a.example/x → http://a.example/x)"]);
  assert.deepEqual([said("总结\n---\n好"), file("总结\n---\n好")], [["总结", "rule", "好"], ["h2 总结", "好"]]);
  assert.equal(article("---\ntitle: a\n---\n# B\n"), "# B\n");
});

test("what was read is written back as it was, for an article and for words handed on", () => {
  const text = "# 标题\n\n第一段，**粗**、*斜*、~~删~~和`码`。\n\n1. 一\n   - 子项\n2. 二\n\n   第二段\n\n> [!TIP] 提示\n> 内容\n\n| 甲 | 乙 |\n| --- | :-: |\n| a\\|b | 2 |\n\n看这里[^1]。\n\n[^1]: 注一\n\n    注二\n";
  for (const options of [{ basic: true }, {}]) {
    const once = parseMarkdown(text, options), again = parseMarkdown(toMarkdown(once, options), options);
    assert.deepEqual([short(again.blocks), notes(again)], [short(once.blocks), notes(once)]);
    assert.equal(toMarkdown(again, options), toMarkdown(once, options));
  }
  // Signs that were words stay words, and a picture kept inside a file is handed on by its name.
  const words = "# 不是标题\n- 也不是\n1. 不是 [a](b) $5 <b> snake_case --- `";
  const block: Block = { id: "", type: "paragraph", children: words.split("\n").flatMap((line, i): Inline[] => [...i ? [{ type: "break" } as const] : [], { type: "text", text: line }]) };
  assert.deepEqual(leavesOf(parseMarkdown(toMarkdown([block], { basic: true }), filed)).map(({ text }) => text), [words]);
  assert.deepEqual(leavesOf(parseMarkdown(toMarkdown([block]))).map(({ text }) => text), [words]);
  const drawn = (src: string) => toMarkdown([{ id: "", type: "paragraph", children: [{ type: "image", src, alt: "苗床" }] }], { basic: true });
  assert.deepEqual([drawn("data:image/png;base64,AA"), drawn("https://a.example/a.png")], ["\\[苗床\\]\n", "![苗床](https://a.example/a.png)\n"]);
});

test("blocks put together get the ids reading gives them, and two texts keep their own notes", () => {
  const { blocks } = parseMarkdown("# 一\n\n- a\n  - b\n\n> c\n\n# 一", filed);
  const ids = (parts: readonly Block[]): string[] => parts.flatMap(block => [block.id, ...block.type === "list" ? block.items.flatMap(({ id, children }) => [id, ...ids(children)]) : block.type === "quote" ? ids(block.children) : []]);
  assert.deepEqual(ids(placed(JSON.parse(JSON.stringify(blocks).replace(/"id":"[^"]*"/g, '"id":""'))).blocks), ids(blocks));
  const both = together(["甲[^1]\n\n[^1]: 甲注", "乙[^1]\n\n[^1]: 乙注"].map(text => parseMarkdown(text, filed)));
  assert.deepEqual([short(both.blocks), notes(both)], [["甲note(1)", "乙note(1-2)"], [["1", "甲注"], ["1-2", "乙注"]]]);
});

test("a message's beginning is told without its marks", () => {
  assert.equal(previewText("# 结论\n\n**可以** 发布，见 [说明](https://a.example)"), "结论 可以 发布，见 说明");
});
