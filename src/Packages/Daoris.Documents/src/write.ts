import { pack, unbase64 } from "./bytes.ts";
import { contentOf, leavesOf, lined, literal, mapInlines, mentionText, paragraph, plainText, worded, type Block, type CalloutBlock, type DocumentContent, type Footnote, type Inline, type SpanType, type ToggleBlock } from "./model.ts";
import { column, values, type Sheet } from "./paper.ts";
import { english, type Wording } from "./wording.ts";
import { escape } from "./xml.ts";

const head = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n';
const office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", packed = "http://schemas.openxmlformats.org/package/2006";
const rels = (links: [string, string, string, boolean?][]) => head + `<Relationships xmlns="${packed}/relationships">` + links.map(([id, kind, to, outside]) =>
  `<Relationship Id="${id}" Type="${office}/${kind}" Target="${escape(to)}"${outside ? ' TargetMode="External"' : ""}/>`).join("") + "</Relationships>";
const contents = (parts: [string, string][]) => head + `<Types xmlns="${packed}/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>` +
  '<Default Extension="png" ContentType="image/png"/><Default Extension="jpeg" ContentType="image/jpeg"/><Default Extension="gif" ContentType="image/gif"/>' +
  parts.map(([name, type]) => `<Override PartName="/${name}" ContentType="application/vnd.openxmlformats-officedocument.${type}+xml"/>`).join("") + "</Types>";

/// How large a picture is, read from its own first bytes.
export function measure(data: Uint8Array): [number, number] {
  const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
  if (data[0] === 0x89 && data.length > 24) return [view.getUint32(16), view.getUint32(20)];
  if (data[0] === 0x47 && data.length > 10) return [view.getUint16(6, true), view.getUint16(8, true)];
  if (data[0] === 0xff) for (let at = 2; at + 9 < data.length; at += 2 + view.getUint16(at + 2)) if (data[at + 1]! >= 0xc0 && data[at + 1]! <= 0xc3) return [view.getUint16(at + 7), view.getUint16(at + 5)];
  return [480, 320];
}

/// What a callout or a folded passage says first: its title, or the callout's kind where the author gave none.
const titleOf = (block: CalloutBlock | ToggleBlock, word: Wording): Block[] => {
  const title = block.type === "toggle" ? block.summary : block.title ?? [literal(word(block.tone))];
  return title.length ? [paragraph([{ type: "strong", children: title }])] : [];
};

/// Laid out words as a Word document that opens with real headings, lists, tables, pictures and footnotes.
export function toWord(value: DocumentContent | readonly Block[], word: Wording = english): Promise<Uint8Array> {
  type Links = [string, string, string, boolean?][];
  const { blocks: body, footnotes = [] } = worded(contentOf(value), word), main: Links = [["s", "styles", "styles.xml"], ["n", "numbering", "numbering.xml"]], beside: Links = [];
  const media: [string, Uint8Array][] = [], lists: { ordered: boolean; start: number }[] = [], marked = new Set<string>();
  let links = main;
  const looks: Record<SpanType, string> = { strong: "<w:b/>", emphasis: "<w:i/>", strike: "<w:strike/>", removed: "<w:strike/>", underline: '<w:u w:val="single"/>', added: '<w:u w:val="single"/>', mark: '<w:highlight w:val="yellow"/>', superscript: '<w:vertAlign w:val="superscript"/>', subscript: '<w:vertAlign w:val="subscript"/>' };
  const text = (words: string, look: string) => `<w:r>${look && `<w:rPr>${look}</w:rPr>`}${words.split("\t").map(part => `<w:t xml:space="preserve">${escape(part)}</w:t>`).join("<w:tab/>")}</w:r>`;
  const runs = (parts: readonly Inline[], look = ""): string => parts.map(part => {
    switch (part.type) {
      case "text": return text(part.text, look);
      case "break": return "<w:r><w:br/></w:r>";
      case "code": case "key": case "math": return text(part.text, look + '<w:rFonts w:ascii="Consolas" w:hAnsi="Consolas"/>');
      case "mention": case "label": return text(plainText([part]), look);
      case "citation": return text(`[${part.ids.join(", ")}]`, look + looks.superscript);
      case "footnote": {
        const at = footnotes.findIndex(({ id }) => id === part.id);
        if (at < 0) return "";
        // Word has no note inside a note, so there its words stand in place of its mark. One mark of a note is Word's own; a second is its number.
        if (links === beside) return text(` [${leavesOf(footnotes[at]!.children).map(leaf => leaf.text).join(" ")}]`, look);
        if (marked.has(part.id)) return text(String(at + 1), looks.superscript);
        marked.add(part.id);
        return `<w:r><w:rPr>${looks.superscript}</w:rPr><w:footnoteReference w:id="${at + 1}"/></w:r>`;
      }
      case "link": { const id = "r" + links.length; links.push([id, "hyperlink", part.href, true]); return `<w:hyperlink r:id="${id}">${runs(part.children, look + '<w:color w:val="2346A8"/><w:u w:val="single"/>')}</w:hyperlink>`; }
      case "image": {
        const [, type, data] = /^data:image\/(png|jpeg|gif);base64,(.*)$/s.exec(part.src) ?? [];
        if (!type) return part.alt ? text(`[${part.alt}]`, look) : "";
        const bytes = unbase64(data!), id = "r" + links.length, name = `media/${media.length + 1}.${type}`, [width, height] = measure(bytes), scale = Math.min(9525, 5_400_000 / width), size = `cx="${Math.round(width * scale)}" cy="${Math.round(height * scale)}"`;
        links.push([id, "image", name]); media.push(["word/" + name, bytes]);
        return `<w:r><w:drawing><wp:inline><wp:extent ${size}/><wp:docPr id="${media.length}" name="${media.length}" descr="${escape(part.alt)}"/><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture"><pic:pic><pic:nvPicPr><pic:cNvPr id="${media.length}" name="${media.length}"/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill><a:blip r:embed="${id}"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill><pic:spPr><a:xfrm><a:off x="0" y="0"/><a:ext ${size}/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></pic:spPr></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>`;
      }
      default: return runs(part.children, look + looks[part.type]);
    }
  }).join("");
  const line = (inside: string, own = "") => `<w:p>${own && `<w:pPr>${own}</w:pPr>`}${inside}</w:p>`;
  const cells = (rows: { body: string; wide?: number; merge?: "restart" | "go" }[][], heads: number) => {
    const wide = Math.max(1, ...rows.map(row => row.reduce((sum, { wide = 1 }) => sum + wide, 0)));
    return `<w:tbl><w:tblPr><w:tblStyle w:val="Grid"/><w:tblW w:w="5000" w:type="pct"/><w:tblLook w:firstRow="${heads ? 1 : 0}"/></w:tblPr><w:tblGrid>${`<w:gridCol w:w="${Math.floor(9000 / wide)}"/>`.repeat(wide)}</w:tblGrid>` + rows.map((row, at) => `<w:tr>${at < heads ? "<w:trPr><w:tblHeader/></w:trPr>" : ""}${row.map(({ body, wide = 1, merge }) =>
      `<w:tc><w:tcPr>${wide > 1 ? `<w:gridSpan w:val="${wide}"/>` : ""}${merge ? `<w:vMerge${merge === "restart" ? ' w:val="restart"' : ""}/>` : ""}</w:tcPr>${body || "<w:p/>"}</w:tc>`).join("")}</w:tr>`).join("") + "</w:tbl><w:p/>";
  };
  const blocks = (parts: readonly Block[], own = "", depth = 0): string => parts.map((block): string => {
    switch (block.type) {
      case "heading": return line(runs(block.children), `<w:pStyle w:val="Heading${block.level}"/>`);
      case "paragraph": return line(runs(block.children), own + (block.align && block.align !== "left" ? `<w:jc w:val="${block.align}"/>` : ""));
      case "figure": return blocks([paragraph([{ type: "image", src: block.src, alt: block.alt }]), ...block.caption ? [paragraph(block.caption)] : []], own, depth);
      case "custom": return block.text ? blocks([paragraph(lined(block.text))], own, depth) : "";
      case "code": case "math": return block.text.split("\n").map(words => line(text(words, ""), '<w:pStyle w:val="Code"/>')).join("");
      case "quote": return blocks([...block.children, ...block.source ? [paragraph([literal("—— "), ...block.source])] : []], '<w:pStyle w:val="Quote"/>', depth);
      case "callout": return blocks([...titleOf(block, word), ...block.children], '<w:pStyle w:val="Quote"/>', depth);
      case "toggle": return blocks([...titleOf(block, word), ...block.children], own, depth);
      case "rule": return line("", '<w:pBdr><w:bottom w:val="single" w:sz="4" w:space="1" w:color="BFBFBF"/></w:pBdr>');
      case "table": return cells([block.head, ...block.rows].map((row, at) => row.map((cell, i) => ({ body: line(runs(cell, at ? "" : "<w:b/>"), block.align[i] ? `<w:jc w:val="${block.align[i]}"/>` : "") }))), 1);
      case "grid": {
        const open = new Map<number, { left: number; wide: number }>();
        return cells(block.rows.map(row => {
          const found: { body: string; wide?: number; merge?: "restart" | "go" }[] = [];
          let at = 0;
          const above = () => { for (let held = open.get(at); held && held.left > 0; held = open.get(at)) { found.push({ body: "", wide: held.wide, merge: "go" }); held.left--; at += held.wide; } };
          for (const { children, wide = 1, tall = 1 } of row) { above(); found.push({ body: blocks(children), wide, merge: tall > 1 ? "restart" : undefined }); open.set(at, { left: tall - 1, wide }); at += wide; }
          above();
          return found;
        }), block.head);
      }
      case "list": {
        const id = lists.push({ ordered: block.ordered, start: block.start ?? 1 });
        return block.items.map(({ checked, children }) => {
          const [first, ...rest] = children, mark = `<w:numPr><w:ilvl w:val="${Math.min(8, depth)}"/><w:numId w:val="${id}"/></w:numPr>`, box: Inline[] = checked === undefined ? [] : [literal(checked ? "☑ " : "☐ ")];
          return first?.type === "paragraph" ? line(runs([...box, ...first.children]), mark) + blocks(rest, "", depth + 1) : line(runs(box), mark) + blocks(children, "", depth + 1);
        }).join("");
      }
    }
  }).join("");
  const inside = blocks(body);
  links = beside;
  const under = '<w:pStyle w:val="Note"/>', number = `<w:r><w:rPr>${looks.superscript}</w:rPr><w:footnoteRef/></w:r>` + text(" ", "");
  const said = footnotes.map(({ children: [first, ...rest] }, i) => `<w:footnote w:id="${i + 1}">${first?.type === "paragraph" ? line(number + runs(first.children), under) + blocks(rest, under) : line(number, under) + blocks(first ? [first, ...rest] : [], under)}</w:footnote>`).join("");
  if (said) main.push(["f", "footnotes", "footnotes.xml"]);
  const names = { w: "http://schemas.openxmlformats.org/wordprocessingml/2006/main", r: office, wp: "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing", a: "http://schemas.openxmlformats.org/drawingml/2006/main", pic: "http://schemas.openxmlformats.org/drawingml/2006/picture" };
  const space = Object.entries(names).map(([name, address]) => ` xmlns:${name}="${address}"`).join("");
  const style = (id: string, name: string, own: string, look = "", kind = "paragraph") => `<w:style w:type="${kind}" w:styleId="${id}"><w:name w:val="${name}"/>${own && `<w:pPr>${own}</w:pPr>`}${look && `<w:rPr>${look}</w:rPr>`}</w:style>`;
  const styles = head + `<w:styles${space}><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="Segoe UI" w:hAnsi="Segoe UI" w:eastAsia="Microsoft YaHei"/><w:sz w:val="22"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after="140" w:line="300" w:lineRule="auto"/></w:pPr></w:pPrDefault></w:docDefaults>` +
    [36, 30, 26, 24, 22, 22].map((size, i) => style(`Heading${i + 1}`, `heading ${i + 1}`, `<w:keepNext/><w:spacing w:before="${320 - i * 30}" w:after="120"/><w:outlineLvl w:val="${i}"/>`, `<w:b/><w:sz w:val="${size}"/>`)).join("") +
    style("Quote", "Quote", '<w:pBdr><w:left w:val="single" w:sz="12" w:space="8" w:color="BFBFBF"/></w:pBdr><w:ind w:left="360"/>', '<w:color w:val="595959"/>') + style("Note", "footnote text", '<w:spacing w:after="40"/>', '<w:sz w:val="18"/>') + style("Code", "Code", '<w:shd w:val="clear" w:color="auto" w:fill="F2F2F2"/><w:spacing w:after="0"/>', '<w:rFonts w:ascii="Consolas" w:hAnsi="Consolas"/><w:sz w:val="19"/>') +
    `<w:style w:type="table" w:styleId="Grid"><w:name w:val="Table Grid"/><w:tblPr><w:tblBorders>${["top", "left", "bottom", "right", "insideH", "insideV"].map(edge => `<w:${edge} w:val="single" w:sz="4" w:color="BFBFBF"/>`).join("")}</w:tblBorders></w:tblPr></w:style></w:styles>`;
  const levels = (ordered: boolean) => Array.from({ length: 9 }, (_, i) => `<w:lvl w:ilvl="${i}"><w:start w:val="1"/><w:numFmt w:val="${ordered ? "decimal" : "bullet"}"/><w:lvlText w:val="${ordered ? `%${i + 1}.` : "•"}"/><w:pPr><w:ind w:left="${420 * (i + 1)}" w:hanging="420"/></w:pPr></w:lvl>`).join("");
  const numbering = head + `<w:numbering${space}><w:abstractNum w:abstractNumId="0">${levels(false)}</w:abstractNum><w:abstractNum w:abstractNumId="1">${levels(true)}</w:abstractNum>${lists.map(({ ordered, start }, i) =>
    `<w:num w:numId="${i + 1}"><w:abstractNumId w:val="${ordered ? 1 : 0}"/>${ordered ? Array.from({ length: 9 }, (_, at) => `<w:lvlOverride w:ilvl="${at}"><w:startOverride w:val="${start}"/></w:lvlOverride>`).join("") : ""}</w:num>`).join("")}</w:numbering>`;
  return pack([["[Content_Types].xml", contents([["word/document.xml", "wordprocessingml.document.main"], ["word/styles.xml", "wordprocessingml.styles"], ["word/numbering.xml", "wordprocessingml.numbering"], ...said ? [["word/footnotes.xml", "wordprocessingml.footnotes"] as [string, string]] : []])],
    ["_rels/.rels", rels([["d", "officeDocument", "word/document.xml"]])], ["word/_rels/document.xml.rels", rels(main)],
    ...said ? [["word/footnotes.xml", head + `<w:footnotes${space}><w:footnote w:type="separator" w:id="-1"><w:p><w:r><w:separator/></w:r></w:p></w:footnote><w:footnote w:type="continuationSeparator" w:id="0"><w:p><w:r><w:continuationSeparator/></w:r></w:p></w:footnote>${said}</w:footnotes>`], ["word/_rels/footnotes.xml.rels", rels(beside)]] as [string, string][] : [],
    ["word/styles.xml", styles], ["word/numbering.xml", numbering],
    ["word/document.xml", head + `<w:document${space}><w:body>${inside}<w:sectPr><w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1440" w:right="1440" w:bottom="1440" w:left="1440"/></w:sectPr></w:body></w:document>`], ...media]);
}

/// Words a spreadsheet may take for a number without losing anything: no leading nought, no more digits than it can hold.
const isNumber = (text: string) => /^-?(0|[1-9]\d{0,14})(\.\d+)?$/.test(text) && text.replace(/\D/g, "").length <= 15;

/// Tables as an Excel workbook, numbers as numbers and the first row kept in sight.
export function toExcel(sheets: readonly Sheet[]): Promise<Uint8Array> {
  const used = new Set<string>(), names = sheets.map(({ name }, i) => {
    const base = name.replace(/[\\/?*[\]:]/g, " ").trim().slice(0, 28) || `Sheet${i + 1}`;
    let unique = base;
    for (let n = 2; used.has(unique.toLowerCase()); n++) unique = `${base} ${n}`;
    used.add(unique.toLowerCase());
    return unique;
  });
  const main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
  const page = (sheet: Sheet) => {
    const rows = values(sheet), wide = rows[0]?.length ?? 0, widths = Array.from({ length: wide }, (_, i) => Math.min(60, Math.max(8, ...rows.slice(0, 500).map(row => [...row[i]!].reduce((sum, char) => sum + (char > "\u2e7f" ? 2 : 1), 2)))));
    const merges = sheet.rows.flatMap((row, y) => row.flatMap(({ wide = 1, tall = 1 }, x) => wide > 1 || tall > 1 ? [`${column(x)}${y + 1}:${column(x + wide - 1)}${y + tall}`] : []));
    return head + `<worksheet xmlns="${main}"><sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>${wide ? `<cols>${widths.map((width, i) => `<col min="${i + 1}" max="${i + 1}" width="${width}" customWidth="1"/>`).join("")}</cols>` : ""}<sheetData>${rows.map((row, y) => `<row r="${y + 1}">${row.map((text, x) => {
      if (!text) return "";
      const at = `r="${column(x)}${y + 1}" s="${y ? 0 : 1}"`;
      return y && isNumber(text) ? `<c ${at}><v>${text}</v></c>` : `<c ${at} t="inlineStr"><is><t xml:space="preserve">${escape(text)}</t></is></c>`;
    }).join("")}</row>`).join("")}</sheetData>${merges.length ? `<mergeCells count="${merges.length}">${merges.map(ref => `<mergeCell ref="${ref}"/>`).join("")}</mergeCells>` : ""}</worksheet>`;
  };
  const styles = head + `<styleSheet xmlns="${main}"><fonts count="2"><font><sz val="11"/><name val="Segoe UI"/></font><font><b/><sz val="11"/><name val="Segoe UI"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="2"><xf xfId="0"/><xf xfId="0" fontId="1" applyFont="1"/></cellXfs></styleSheet>`;
  return pack([["[Content_Types].xml", contents([["xl/workbook.xml", "spreadsheetml.sheet.main"], ["xl/styles.xml", "spreadsheetml.styles"], ...names.map((_, i): [string, string] => [`xl/worksheets/sheet${i + 1}.xml`, "spreadsheetml.worksheet"])])],
    ["_rels/.rels", rels([["d", "officeDocument", "xl/workbook.xml"]])], ["xl/_rels/workbook.xml.rels", rels([...names.map((_, i): [string, string, string] => [`r${i + 1}`, "worksheet", `worksheets/sheet${i + 1}.xml`]), ["s", "styles", "styles.xml"]])], ["xl/styles.xml", styles],
    ["xl/workbook.xml", head + `<workbook xmlns="${main}" xmlns:r="${office}"><sheets>${names.map((name, i) => `<sheet name="${escape(name)}" sheetId="${i + 1}" r:id="r${i + 1}"/>`).join("")}</sheets></workbook>`], ...sheets.map((sheet, i): [string, string] => [`xl/worksheets/sheet${i + 1}.xml`, page(sheet)])]);
}

/// A table as commas, marked as UTF-8 so that a spreadsheet opens Chinese as Chinese.
export const toCommas = (rows: readonly string[][]) => "\ufeff" + rows.map(row => row.map(cell => /[",\r\n]/.test(cell) ? `"${cell.replaceAll('"', '""')}"` : cell).join(",")).join("\r\n") + "\r\n";

/// A page that stands alone: it opens in any browser and prints as it reads. A note is told as one, so a reader's own program can show it where its mark stands.
export function toPage(value: DocumentContent | readonly Block[], title: string, word: Wording = english): string {
  const { blocks: body, footnotes = [] } = worded(contentOf(value), word), marked = new Set<string>();
  const looks: Record<SpanType, string> = { strong: "strong", emphasis: "em", strike: "s", underline: "u", mark: "mark", superscript: "sup", subscript: "sub", added: "ins", removed: "del" };
  const inline = (parts: readonly Inline[]): string => parts.map((part): string => {
    switch (part.type) {
      case "text": return escape(part.text);
      case "break": return "<br>";
      case "label": return escape(plainText([part]));
      case "mention": return escape(mentionText(part.label));
      case "code": case "math": return `<code>${escape(part.text)}</code>`;
      case "key": return `<kbd>${escape(part.text)}</kbd>`;
      case "image": return `<img src="${escape(part.src)}" alt="${escape(part.alt)}">`;
      case "citation": return `<sup>[${escape(part.ids.join(", "))}]</sup>`;
      case "footnote": {
        const at = footnotes.findIndex(({ id }) => id === part.id) + 1, first = !marked.has(part.id);
        marked.add(part.id);
        return at ? `<sup><a role="doc-noteref"${first ? ` id="mark-${at}"` : ""} href="#note-${at}">${at}</a></sup>` : "";
      }
      case "link": return /^(https?:|mailto:)/i.test(part.href) ? `<a href="${escape(part.href)}">${inline(part.children)}</a>` : inline(part.children);
      default: return `<${looks[part.type]}>${inline(part.children)}</${looks[part.type]}>`;
    }
  }).join("");
  const side = (value?: string) => value ? ` style="text-align:${value}"` : "";
  const blocks = (parts: readonly Block[]): string => parts.map((block): string => {
    switch (block.type) {
      case "heading": return `<h${block.level}>${inline(block.children)}</h${block.level}>`;
      case "paragraph": return `<p${side(block.align)}>${inline(block.children)}</p>`;
      case "code": case "math": return `<pre><code>${escape(block.text)}</code></pre>`;
      case "quote": return `<blockquote>${blocks(block.children)}${block.source ? `<p>—— ${inline(block.source)}</p>` : ""}</blockquote>`;
      case "callout": return `<blockquote class="${block.tone}">${blocks([...titleOf(block, word), ...block.children])}</blockquote>`;
      case "toggle": return `<details${block.open ? " open" : ""}><summary>${inline(block.summary)}</summary>${blocks(block.children)}</details>`;
      case "figure": return `<figure><img src="${escape(block.src)}" alt="${escape(block.alt)}">${block.caption ? `<figcaption>${inline(block.caption)}</figcaption>` : ""}</figure>`;
      case "custom": return block.text ? `<p>${inline(lined(block.text))}</p>` : "";
      case "rule": return "<hr>";
      case "table": return `<table><thead><tr>${block.head.map((cell, i) => `<th${side(block.align[i])}>${inline(cell)}</th>`).join("")}</tr></thead><tbody>${block.rows.map(row => `<tr>${row.map((cell, i) => `<td${side(block.align[i])}>${inline(cell)}</td>`).join("")}</tr>`).join("")}</tbody></table>`;
      case "grid": return `<table>${block.rows.map((row, at) => `<tr>${row.map(({ children, wide, tall }) => { const name = at < block.head ? "th" : "td"; return `<${name}${wide ? ` colspan="${wide}"` : ""}${tall ? ` rowspan="${tall}"` : ""}>${blocks(children)}</${name}>`; }).join("")}</tr>`).join("")}</table>`;
      case "list": { const name = block.ordered ? "ol" : "ul"; return `<${name}${block.start === undefined ? "" : ` start="${block.start}"`}>${block.items.map(({ checked, children }) => `<li>${checked === undefined ? "" : checked ? "☑ " : "☐ "}${children.length === 1 && children[0]!.type === "paragraph" ? inline(children[0]!.children) : blocks(children)}</li>`).join("")}</${name}>`; }
    }
  }).join("\n");
  const inside = blocks(body), first = body.find(block => block.type === "heading"), named = first ? plainText(mapInlines(first.children, part => part.type === "removed" ? undefined : part)) : "";
  const under = ({ children }: Footnote, i: number) => `<li id="note-${i + 1}">${blocks(children)}${marked.has(footnotes[i]!.id) ? ` <a role="doc-backlink" href="#mark-${i + 1}">↩</a>` : ""}</li>`;
  return `<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>${escape(title || named)}</title><style>body{max-width:46rem;margin:2rem auto;padding:0 1rem;font:16px/1.7 "Segoe UI","Microsoft YaHei",sans-serif;color:#17191c}img{max-width:100%}table{border-collapse:collapse;width:100%}td,th{border:1px solid #ccc;padding:.3rem .6rem;text-align:start;vertical-align:top}td>p,th>p{margin:0}pre{background:#f4f4f5;padding:.8rem;white-space:pre-wrap}blockquote{margin-inline:0;padding-inline-start:1rem;border-inline-start:3px solid #ccc;color:#555}section{margin-top:2rem;border-top:1px solid #ccc;font-size:.875em}section li>p{display:inline}tr,img{break-inside:avoid}</style></head><body>\n${inside}${footnotes.length ? `\n<section role="doc-endnotes"><ol>${footnotes.map(under).join("")}</ol></section>` : ""}\n</body></html>`;
}
