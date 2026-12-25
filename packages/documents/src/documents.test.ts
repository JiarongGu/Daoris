import { test } from "node:test";
import assert from "node:assert/strict";
import { deflateRawSync, deflateSync } from "node:zlib";
import { inflate, pack } from "./bytes.ts";
import { shown } from "./excel.ts";
import { readPaper } from "./formats.ts";
import { filed, parseMarkdown } from "./markdown.ts";
import { toMarkdown } from "./marked.ts";
import { plainText, type DocumentContent } from "./model.ts";
import { flowOf, textOf, values } from "./paper.ts";
import type { Wording } from "./wording.ts";
import { toExcel, toPage, toWord } from "./write.ts";

const bytes = (text: string) => Uint8Array.from(text, char => char.charCodeAt(0));
const rels = (links: string) => `<Relationships>${links}</Relationships>`, link = (id: string, kind: string, to: string) => `<Relationship Id="${id}" Type="x/${kind}" Target="${to}"/>`;
const deck = (...slides: string[]) => pack([["_rels/.rels", rels(link("a", "officeDocument", "ppt/p.xml"))], ["ppt/_rels/p.xml.rels", rels(slides.map((_, i) => link("r" + i, "slide", `s${i}.xml`)).join(""))],
  ["ppt/p.xml", `<p:presentation><p:sldIdLst>${slides.map((_, i) => `<p:sldId id="${256 + i}" r:id="r${i}"/>`).join("")}</p:sldIdLst><p:sldSz cx="9144000" cy="5143500"/></p:presentation>`],
  ...slides.map((shape, i): [string, string] => [`ppt/s${i}.xml`, `<p:sld><p:cSld><p:spTree>${shape}</p:spTree></p:cSld></p:sld>`])]);
const letter = (body: string, parts: [string, string][] = [], links = "") => pack([["_rels/.rels", rels(link("a", "officeDocument", "word/d.xml"))], ["word/_rels/d.xml.rels", rels(links)],
  ["word/d.xml", `<w:document><w:body>${body}</w:body></w:document>`], ...parts]);

test("what one program packed another unpacks, whichever way it was squeezed", () => {
  const plain = new TextEncoder().encode(Array.from({ length: 4000 }, (_, i) => `第${i * 7919 % 1000}行 heron `).join(""));
  for (const level of [0, 1, 9]) assert.deepEqual(Buffer.from(inflate(deflateRawSync(plain, { level }))), Buffer.from(plain));
});

test("an article saved as Word reads back as the same article", async () => {
  const text = "# 观鸟计划\n\n带**望远镜**和[地图](https://example.org/a)。\n\n- 白鹭\n  - 夜鹭\n- 苍鹭\n\n3. 集合\n4. 出发\n\n| 组 | 人数 |\n| --- | --- |\n| 甲 | 12 |";
  const { paper, trouble } = readPaper("计划.docx", await toWord(parseMarkdown(text, filed)));
  assert.equal(trouble, undefined);
  assert.equal(textOf(paper!), text.replace("| 组 | 人数 |", "| **组** | **人数** |"));
});

test("a table saved as Excel keeps its numbers, and a number that is a name stays words", async () => {
  const rows = [["编号", "金额"], ["007", "12.5"], ["a<b", "-3"]].map(row => row.map(text => ({ text })));
  const { paper } = readPaper("账.xlsx", await toExcel([{ name: "一月/收支", rows }]));
  const [sheet] = paper!.sheets!;
  assert.deepEqual([sheet!.name, values(sheet!)], ["一月 收支", [["编号", "金额"], ["007", "12.5"], ["a<b", "-3"]]]);
  assert.deepEqual(sheet!.rows.slice(1).map(row => row.map(({ value }) => value)), [[undefined, 12.5], [undefined, -3]]);
});

test("a formula nobody has worked out is read as itself, and one that came to nothing stays empty", async () => {
  const cells = '<c r="A1"><v>2</v></c><c r="B1"><f>A1*2</f><v></v></c><c r="C1" t="str"><f>T("")</f><v></v></c><c r="D1"><f>A1*3</f><v>6</v></c>';
  const { paper } = readPaper("a.xlsx", await pack([["_rels/.rels", rels(link("a", "officeDocument", "xl/w.xml"))], ["xl/_rels/w.xml.rels", rels(link("s", "worksheet", "s.xml"))],
    ["xl/w.xml", '<workbook><sheets><sheet name="a" r:id="s"/></sheets></workbook>'], ["xl/s.xml", `<worksheet><sheetData><row r="1">${cells}</row></sheetData></worksheet>`]]));
  assert.deepEqual(paper!.sheets![0]!.rows[0]!.map(({ text, formula }) => [text, formula]), [["2", undefined], ["=A1*2", "=A1*2"], ["", '=T("")'], ["6", "=A1*3"]]);
});

test("a cell's number is written as its format asks", () => {
  const cases: [number, string, string][] = [[1234.5, "#,##0.00", "1,234.50"], [0.256, "0.0%", "25.6%"], [46000, "yyyy-mm-dd", "2025-12-09"], [46000.75, 'yyyy"年"m"月"d"日" h:mm', "2025年12月9日 18:00"],
    [-5, "#,##0;(#,##0)", "(5)"], [88, '"¥"#,##0', "¥88"], [0.1 + 0.2, "", "0.3"], [1.5, "[h]:mm", "36:00"]];
  for (const [value, code, said] of cases) assert.equal(shown(value, code), said, code);
});

test("a PDF gives its words in reading order, from packed pages and from a font's own letters", () => {
  const map = "beginbfchar <0001> <767D> <0002> <9E6D> endbfchar", page = "BT /F 12 Tf 72 700 Td (Heron ) Tj (count) Tj 0 -40 Td /G 12 Tf <00010002> Tj ET 1 0 0 rg 10 10 50 20 re f";
  const packed = deflateSync(page).toString("latin1");
  const { paper, trouble } = readPaper("a.pdf", bytes(`%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Kids[3 0 R]/Count 1/MediaBox[0 0 612 792]>>endobj
3 0 obj<</Type/Page/Contents 4 0 R/Resources<</Font<</F 5 0 R/G 6 0 R>>>>>>endobj\n4 0 obj<</Filter/FlateDecode/Length ${packed.length}>>stream\n${packed}\nendstream endobj
5 0 obj<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>endobj\n6 0 obj<</Type/Font/Subtype/Type0/Encoding/Identity-H/DescendantFonts[<</DW 1000>>]/ToUnicode 7 0 R>>endobj
7 0 obj<</Length ${map.length}>>stream\n${map}\nendstream endobj\ntrailer<</Root 1 0 R>>`));
  assert.equal(trouble, undefined);
  assert.equal(paper!.leaves![0]!.text, "Heron count\n\n白鹭");
  assert.deepEqual(paper!.leaves![0]!.items.filter(({ kind }) => kind === "path").map(item => item.kind === "path" && item.fill), ["#ff0000"]);
});

test("a slide gives its words and where they stand, and words that stand nowhere are still said", async () => {
  const said = (words: string) => `<p:txBody><a:p><a:r><a:t>${words}</a:t></a:r></a:p></p:txBody>`;
  const { paper } = readPaper("a.pptx", await deck(`<p:sp><p:nvSpPr><p:nvPr><p:ph type="title"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x="127000" y="254000"/><a:ext cx="1270000" cy="635000"/></a:xfrm></p:spPr>${said("秋季观鸟")}</p:sp>`,
    `<p:sp><p:spPr/>${said("没有位置的话")}</p:sp><p:sp><p:spPr/><p:txBody><a:p/></p:txBody></p:sp>`));
  const [leaf, lost] = paper!.leaves!, [box] = leaf!.items;
  assert.deepEqual([leaf!.width, leaf!.text, box!.kind === "box" && [box!.x, box!.y, box!.width, box!.height]], [720, "### 秋季观鸟", [10, 20, 100, 50]]);
  assert.deepEqual([lost!.text, lost!.items, paper!.missing], ["没有位置的话", [], ["object"]]);
});

test("tracked changes keep what was taken out and put in, and a cell keeps the rows and columns it spans through a save", async () => {
  const p = (words: string) => `<w:p><w:r><w:t>${words}</w:t></w:r></w:p>`, cell = (words: string, own = "") => `<w:tc><w:tcPr>${own}</w:tcPr>${words && p(words)}</w:tc>`;
  const { paper } = readPaper("a.docx", await letter(`<w:p><w:r><w:t>每周</w:t></w:r><w:del><w:r><w:delText>三</w:delText></w:r></w:del><w:ins><w:r><w:t>四</w:t></w:r></w:ins></w:p>
    <w:tbl><w:tr>${cell("时间", '<w:gridSpan w:val="2"/>')}${cell("地点", '<w:vMerge w:val="restart"/>')}</w:tr><w:tr>${cell("早")}${cell("晚")}${cell("", "<w:vMerge/>")}</w:tr></w:tbl>`));
  const plain = (text: string) => [{ type: "text", text }];
  assert.deepEqual(paper!.flow!.blocks[0], { id: ":0", type: "paragraph", children: [...plain("每周"), { type: "removed", children: plain("三") }, { type: "added", children: plain("四") }] });
  const spans = (flow: DocumentContent = paper!.flow!) => flow.blocks.flatMap(block => block.type === "grid" ? block.rows.map(row => row.map(({ children, wide, tall }) => [toMarkdown(children).trim(), wide, tall])) : []);
  assert.deepEqual(spans(), [[["时间", 2, undefined], ["地点", undefined, 2]], [["早", undefined, undefined], ["晚", undefined, undefined]]]);
  assert.deepEqual(spans(readPaper("b.docx", await toWord(paper!.flow!)).paper!.flow!), spans());
  assert.match(toPage(paper!.flow!, ""), /<del>三<\/del><ins>四<\/ins>[^]*<th colspan="2">[^]*<th rowspan="2">/);
});

test("a document is the same in every language, and whoever shows it gives the words it has none for", async () => {
  const word: Wording = (label, value) => ({ page: `第 ${value} 页`, comment: `${value} 的批注`, from: "发件人", picture: "图片" } as Partial<Record<typeof label, string>>)[label] ?? label;
  const slides = readPaper("a.pptx", await deck("", "")).paper!, mail = readPaper("a.eml", new TextEncoder().encode("From: a@example.org\r\nSubject: Beds\r\n\r\nHello")).paper!;
  assert.deepEqual([textOf(slides), textOf(slides, word)], ["## Page 1\n\n## Page 2", "## 第 1 页\n\n## 第 2 页"]);
  assert.deepEqual([textOf(mail), textOf(mail, word)], ["**From**", "**发件人**"].map(from => `# Beds\n\n${from}  a@example.org\n\n---\n\nHello`));
  const { flow } = readPaper("a.docx", await letter('<w:p><w:r><w:t>看</w:t><w:commentReference w:id="0"/><w:drawing><a:blip r:embed="gone"/></w:drawing></w:r></w:p>',
    [["word/c.xml", '<w:comments><w:comment w:id="0" w:author="Lin"><w:p><w:r><w:t>改</w:t></w:r></w:p></w:comment></w:comments>']], link("c", "comments", "c.xml"))).paper!;
  assert.equal(toMarkdown(flow!, { basic: true }), "看[^1]\\[picture not shown\\]\n\n[^1]: **Comment by Lin** 改\n");
  // A file saved from it is worded the same way, whichever it is saved as.
  assert.match(toPage(flow!, "", word), /看<sup><a role="doc-noteref"[^>]*>1<\/a><\/sup>[^]*<li id="note-1"><p><strong>Lin 的批注<\/strong> 改/);
  assert.equal(textOf(readPaper("b.docx", await toWord(flowOf(slides), word)).paper!), textOf(slides, word));
});

test("a note keeps its place and its words through Word, with what its own part links to", async () => {
  const text = "水温要低[^1]，再看[^b]，还是[^1]。\n\n> [!WARNING] 小心\n> 先停服务\n\n[^1]: 见[手册](https://a.example/一)\n\n    第二段\n\n[^b]: 来源";
  const { paper, trouble } = readPaper("a.docx", await toWord(parseMarkdown(text, filed)));
  assert.equal(trouble, undefined);
  // Word tells a second mark of one note by its number alone.
  assert.equal(textOf(paper!), "水温要低[^1]，再看[^2]，还是1。\n\n**小心**\n\n先停服务\n\n[^1]: 见[手册](https://a.example/一)\n\n    第二段\n\n[^2]: 来源");
  assert.deepEqual(paper!.flow!.footnotes!.map(({ children }) => children.map(block => block.type === "paragraph" && plainText(block.children))), [["见手册", "第二段"], ["来源"]]);
  const page = toPage(parseMarkdown(text, filed), "");
  assert.match(page, /<blockquote class="warning"><p><strong>小心<\/strong><\/p>\n<p>先停服务<\/p><\/blockquote>/);
  assert.match(page, /id="mark-1" href="#note-1">1<\/a>[^]*href="#note-2">2<\/a>[^]*<section role="doc-endnotes"><ol><li id="note-1">/);
});

test("a note in an OpenDocument text is a note, and a notebook's cells keep theirs apart", async () => {
  const { paper } = readPaper("a.odt", await pack([["content.xml", '<office:document-content><office:body><office:text><text:p>水温<text:note><text:note-citation>1</text:note-citation><text:note-body><text:p>见手册</text:p></text:note-body></text:note>要低</text:p></office:text></office:body></office:document-content>']]));
  assert.equal(textOf(paper!), "水温[^1]要低\n\n[^1]: 见手册");
  const cell = (words: string) => ({ cell_type: "markdown", source: [`1、${words}[^1]\n\n`, `[^1]: ${words}注`] });
  const book = readPaper("a.ipynb", new TextEncoder().encode(JSON.stringify({ cells: [cell("甲"), cell("乙")] }))).paper!;
  assert.equal(textOf({ flow: { ...book.flow!, blocks: book.flow!.blocks.slice(1) } }).startsWith("1. 乙[^1-2]"), true);
  assert.deepEqual(book.flow!.footnotes!.map(({ id }) => id), ["1", "1-2"]);
});

test("a file that cannot be read says why", () => {
  assert.equal(readPaper("a.docx", bytes("not a document")).trouble, "damaged");
  assert.equal(readPaper("a.docx", bytes("\xd0\xcf\x11\xe0\xa1\xb1\x1a\xe1....")).trouble, "older");
  assert.equal(readPaper("a.doc", bytes("")).trouble, "older");
  assert.equal(readPaper("a.pdf", bytes("%PDF-1.4\n1 0 obj<<>>endobj trailer<</Encrypt 1 0 R>>")).trouble, "locked");
  assert.equal(textOf(readPaper("a.rtf", bytes("{\\rtf1\\ansi {\\b Heron} \\u30333?\\par}")).paper!), "**Heron** 白");
});
