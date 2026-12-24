import { Archive, decode, latin, pictureOf, unbase64, Unreadable } from "./bytes.ts";
import { filed, parseMarkdown } from "./markdown.ts";
import { gridded, heading, lined, listed, literal, paragraph, placed, together, type Block, type Footnote, type Inline, type SpanType } from "./model.ts";
import type { Cell, Leaf, Missing, Paper, Sheet } from "./paper.ts";
import type { Label } from "./wording.ts";
import { joined } from "./word.ts";
import { beside, deep, down, isTag, parse, tags, words, type Tag } from "./xml.ts";

const looks: Record<string, SpanType> = { b: "strong", strong: "strong", i: "emphasis", em: "emphasis", cite: "emphasis", u: "underline", ins: "added", s: "strike", del: "removed", strike: "strike", mark: "mark", sup: "superscript", sub: "subscript" };
const passages = /^(p|div|section|article|main|header|footer|aside|figure|figcaption|h[1-6]|ul|ol|dl|dt|dd|table|blockquote|pre|hr|body|nav|address|center)$/;

/// A web page's words as passages. `picture` finds what an address inside it stands for.
export function passagesOf(tag: Tag, picture: (address: string) => string | undefined = address => /^data:image\//.test(address) ? address : undefined): Block[] {
  const inline = (kids: (Tag | string)[]): Inline[] => kids.flatMap((kid): Inline[] => {
    if (!isTag(kid)) return [literal(kid.replace(/[ \t\r\n]+/g, " "))];
    if (kid.name === "br") return [{ type: "break" }];
    if (kid.name === "img" || kid.name === "image") { const src = picture(kid.attrs.src ?? kid.attrs.href ?? ""); return src ? [{ type: "image", src, alt: kid.attrs.alt ?? "" }] : kid.attrs.alt ? [literal(`[${kid.attrs.alt}]`)] : []; }
    if (kid.name === "code" || kid.name === "tt") return [{ type: "code", text: words(kid) }];
    if (kid.name === "kbd") return [{ type: "key", text: words(kid) }];
    if (/^(script|style|title|head|template)$/.test(kid.name)) return [];
    const children = inline(kid.kids), type = looks[kid.name];
    return kid.name === "a" && /^(https?:|mailto:)/.test(kid.attrs.href ?? "") ? [{ type: "link", href: kid.attrs.href!, children }] : type ? [{ type, children }] : children;
  });
  const found: Block[] = [];
  let loose: (Tag | string)[] = [];
  const flush = () => { const body = joined(inline(loose)); if (body.some(part => part.type !== "text" || part.text.trim())) found.push(paragraph(body)); loose = []; };
  for (const kid of tag.kids) {
    if (!isTag(kid) || !passages.test(kid.name) && !tags(kid).some(({ name }) => passages.test(name))) { loose.push(kid); continue; }
    flush();
    const level = /^h([1-6])$/.exec(kid.name)?.[1];
    if (level) found.push(heading(Number(level), joined(inline(kid.kids))));
    else if (kid.name === "hr") found.push({ id: "", type: "rule" });
    else if (kid.name === "pre") found.push({ id: "", type: "code", text: words(kid) });
    else if (kid.name === "blockquote") found.push({ id: "", type: "quote", children: passagesOf(kid, picture) });
    else if (kid.name === "ul" || kid.name === "ol") found.push(listed(tags(kid, "li").map(item => ({ children: passagesOf(item, picture) })), kid.name === "ol" ? Number(kid.attrs.start ?? 1) : undefined));
    else if (kid.name === "table") {
      const rows = deep(kid, "tr");
      found.push(gridded(rows.map(row => tags(row).filter(({ name }) => name === "td" || name === "th").map(cell => ({ children: passagesOf(cell, picture), wide: Number(cell.attrs.colspan) || undefined, tall: Number(cell.attrs.rowspan) || undefined }))), rows[0] && !tags(rows[0], "td").length ? 1 : 0));
    }
    else found.push(...passagesOf(kid, picture));
  }
  flush();
  return found;
}

/// An OpenDocument text, workbook or presentation, as LibreOffice and WPS also write them.
export function open(data: Uint8Array): Paper {
  const archive = new Archive(data), source = archive.text("content.xml");
  if (source === undefined) throw new Unreadable("damaged");
  if (/<[\w:]*encryption-data/.test(archive.text("META-INF/manifest.xml") ?? "")) throw new Unreadable("locked");
  const root = tags(parse(source))[0], missing = new Set<Missing>(), styles = new Map(deep(down(root, "automatic-styles"), "style").map(tag => [tag.attrs["style:name"], down(tag, "text-properties")?.attrs ?? {}]));
  const notes: Footnote[] = [];
  const note = (children: Block[]): Inline[] => { const id = String(notes.length + 1); notes.push({ id, children }); return [{ type: "footnote", id }]; };
  const inline = (tag: Tag): Inline[] => tag.kids.flatMap((kid): Inline[] => {
    if (!isTag(kid)) return [literal(kid.replace(/\s+/g, " "))];
    switch (kid.name) {
      case "s": return [literal(" ".repeat(Number(kid.attrs.c ?? 1)))];
      case "tab": return [literal("\t")];
      case "line-break": return [{ type: "break" }];
      case "note": return note(passages(down(kid, "note-body")));
      case "annotation": case "tracked-changes": return [];
      case "a": return [{ type: "link", href: kid.attrs.href ?? "", children: inline(kid) }];
      case "image": { const src = archive.picture(kid.attrs.href ?? ""); if (!src) missing.add("picture"); return src ? [{ type: "image", src, alt: "" }] : []; }
      case "object": missing.add("object"); return [];
      case "span": {
        const look = styles.get(kid.attrs["text:style-name"]) ?? {}, kinds = [look["font-weight"] === "bold" && "strong", look["font-style"] === "italic" && "emphasis", look["text-underline-style"] && look["text-underline-style"] !== "none" && "underline"] as const;
        return kinds.reduce<Inline[]>((children, type) => type ? [{ type, children }] : children, inline(kid));
      }
      default: return inline(kid);
    }
  });
  const passages = (tag?: Tag): Block[] => tags(tag).flatMap((kid): Block[] => {
    switch (kid.name) {
      case "h": return [heading(Number(kid.attrs["outline-level"] ?? kid.attrs["text:outline-level"] ?? 1), joined(inline(kid)))];
      case "p": { const body = joined(inline(kid)); return body.length ? [paragraph(body)] : []; }
      case "list": return [listed(tags(kid).filter(({ name }) => name === "list-item" || name === "list-header").map(item => ({ children: passages(item) })))];
      case "table": return [gridded(deep(kid, "table-row").map(row => tags(row, "table-cell").map(cell => ({ children: passages(cell), wide: Number(cell.attrs["number-columns-spanned"]) || undefined, tall: Number(cell.attrs["number-rows-spanned"]) || undefined }))), down(kid, "table-header-rows") ? 1 : 0)];
      case "section": case "text-box": case "frame": case "soft-page-break": case "index-body": case "table-of-content": return passages(kid);
      default: return [];
    }
  });
  const body = down(root, "body"), book = down(body, "spreadsheet"), deck = down(body, "presentation");
  if (book) return { missing: [...missing], sheets: tags(book, "table").map((table): Sheet => {
    const rows: Cell[][] = [];
    for (const row of deep(table, "table-row")) {
      const cells: Cell[] = [];
      for (const cell of tags(row)) {
        if (cell.name !== "table-cell" && cell.name !== "covered-table-cell") continue;
        const text = tags(cell, "p").map(line => words(line)).join("\n"), value = cell.attrs["office:value"], times = Number(cell.attrs["number-columns-repeated"] ?? 1);
        const made: Cell = { text, value: value === undefined ? undefined : Number(value), side: value === undefined ? undefined : "right", formula: cell.attrs.formula?.replace(/^\w+:/, "").replace(/\[\.?([^\]]+)\]/g, (_, at: string) => at.replaceAll(":.", ":")),
          covered: cell.name === "covered-table-cell" || undefined, wide: Number(cell.attrs["number-columns-spanned"]) || undefined, tall: Number(cell.attrs["number-rows-spanned"]) || undefined };
        // The rest of an empty sheet is written as one cell repeated to its far edge.
        for (let i = 0; i < Math.min(times, text ? 1024 : 256); i++) cells.push({ ...made });
      }
      const empty = !cells.some(({ text }) => text), times = Number(row.attrs["number-rows-repeated"] ?? 1);
      if (empty && times > 1000) break;
      for (let i = 0; i < times && rows.length < 50_000; i++) rows.push(cells);
    }
    return { name: table.attrs["table:name"] ?? table.attrs.name ?? "", rows };
  }) };
  if (deck) {
    const units: Record<string, number> = { cm: 28.3465, mm: 2.83465, in: 72, pt: 1, px: 0.75 }, length = (text = "0") => parseFloat(text) * (units[/[a-z]+$/.exec(text)?.[0] ?? "pt"] ?? 1);
    const page = deep(tags(parse(archive.text("styles.xml") ?? ""))[0], "page-layout-properties")[0]?.attrs, width = length(page?.["page-width"] ?? "28cm"), height = length(page?.["page-height"] ?? "15.75cm");
    return { missing: [...missing], leaves: tags(deck, "page").map((slide): Leaf => {
      const items: Leaf["items"] = [], said: string[] = [];
      for (const frame of deep(slide, "frame")) {
        const box = { x: length(frame.attrs.x), y: length(frame.attrs.y), width: length(frame.attrs.width), height: length(frame.attrs.height) }, picture = archive.picture(down(frame, "image")?.attrs.href ?? ""), text = down(frame, "text-box"), title = frame.attrs["presentation:class"] === "title";
        if (picture) items.push({ kind: "picture", at: [box.width, 0, 0, box.height, box.x, box.y], src: picture });
        if (!text) continue;
        const lines = [...deep(text, "p"), ...deep(text, "h")].map(words);
        said.push(...lines.map(line => (title ? "### " : "") + line));
        items.push({ kind: "box", ...box, body: lines.map(text => ({ size: title ? 36 : 20, runs: [{ text }] })) });
      }
      return { width, height, items, text: said.join("\n"), fill: "#ffffff", notes: deep(down(slide, "notes"), "p").map(words).join("\n").trim() || undefined };
    }) };
  }
  return { flow: placed(passages(down(body, "text")), notes), missing: [...missing] };
}

/// An e-book: its chapters in reading order.
export function book(data: Uint8Array): Paper {
  const archive = new Archive(data), path = deep(parse(archive.text("META-INF/container.xml") ?? ""), "rootfile")[0]?.attrs["full-path"], root = path && archive.text(path);
  if (!path || !root) throw new Unreadable("damaged");
  const about = tags(parse(root))[0], files = new Map(tags(down(about, "manifest"), "item").map(({ attrs }) => [attrs.id, beside(path, decodeURIComponent(attrs.href ?? ""))]));
  const flow = tags(down(about, "spine"), "itemref").flatMap(({ attrs }): Block[] => {
    const at = files.get(attrs.idref), text = at && archive.text(at);
    return at && text ? [...passagesOf(deep(parse(text, true), "body")[0] ?? parse(text, true), address => archive.picture(beside(at, decodeURIComponent(address)))), { id: "", type: "rule" }] : [];
  });
  return { flow: placed(flow.slice(0, -1)), title: words(down(about, "metadata", "title")) || undefined, author: words(down(about, "metadata", "creator")) || undefined };
}

/// Rich text, the format every word processor can write.
export function rich(data: Uint8Array): Paper {
  const text = latin(data);
  if (!text.startsWith("{\\rtf")) throw new Unreadable("damaged");
  let page = new TextDecoder("windows-" + (/\\ansicpg(\d+)/.exec(text)?.[1] ?? "1252").replace(/^936$/, "1252"));
  if (/\\ansicpg936/.test(text)) page = new TextDecoder("gbk");
  type State = { strong: boolean; slant: boolean; under: boolean; quiet: boolean; skip: number };
  let state: State = { strong: false, slant: false, under: false, quiet: false, skip: 1 }, body: Inline[] = [], bytes: number[] = [], left = 0, cells: { children: Block[] }[] = [];
  const stack: State[] = [], flow: Block[] = [];
  const say = (words: string) => {
    if (state.quiet || !words) return;
    let part: Inline = literal(words);
    for (const type of [state.strong && "strong", state.slant && "emphasis", state.under && "underline"] as const) if (type) part = { type, children: [part] };
    body.push(part);
  };
  const flush = () => { if (bytes.length) say(page.decode(Uint8Array.from(bytes))); bytes = []; };
  for (const [, word, number, hex, mark, plain] of text.matchAll(/\\([a-z]+)(-?\d+)? ?|\\'([\da-f]{2})|(\\[^a-z']|[{}])|([^\\{}\r\n]+)/gi)) {
    if (hex) { if (left) left--; else bytes.push(parseInt(hex, 16)); continue; }
    flush();
    if (plain) { say(plain.slice(left)); left = Math.max(0, left - plain.length); }
    else if (mark === "{") stack.push({ ...state });
    else if (mark === "}") state = stack.pop() ?? state;
    else if (mark === "\\*") state.quiet = true;
    else if (mark) say(mark === "\\~" ? "\u00a0" : mark === "\\_" ? "-" : /^\\[\\{}]$/.test(mark) ? mark[1]! : "");
    else switch (word) {
      case "b": state.strong = number !== "0"; break;
      case "i": state.slant = number !== "0"; break;
      case "ul": state.under = number !== "0"; break;
      case "ulnone": state.under = false; break;
      case "plain": state.strong = state.slant = state.under = false; break;
      case "uc": state.skip = Number(number); break;
      case "u": say(String.fromCharCode(Number(number) & 65535)); left = state.skip; break;
      case "par": case "sect": if (body.length && !state.quiet) flow.push(paragraph(joined(body))); body = []; break;
      case "cell": cells.push({ children: [paragraph(joined(body))] }); body = []; break;
      case "row": { const last = flow.at(-1); if (last?.type === "grid") last.rows.push(cells); else flow.push(gridded([cells])); cells = []; break; }
      case "line": if (!state.quiet) body.push({ type: "break" }); break;
      case "tab": say("\t"); break;
      case "emdash": say("—"); break;
      case "endash": say("–"); break;
      case "bullet": say("•"); break;
      case "lquote": say("‘"); break;
      case "rquote": say("’"); break;
      case "ldblquote": say("“"); break;
      case "rdblquote": say("”"); break;
      case "fonttbl": case "colortbl": case "stylesheet": case "info": case "pict": case "header": case "footer": case "listtable": case "generator": case "themedata": state.quiet = true; break;
    }
  }
  flush();
  if (body.length) flow.push(paragraph(joined(body)));
  return { flow: placed(flow), missing: /\\pict\b/.test(text) ? ["picture"] : [] };
}

/// A notebook: what was written, what was run and what came of it.
export function notebook(data: Uint8Array): Paper {
  type Out = { text?: string | string[]; data?: Record<string, string | string[]>; ename?: string; evalue?: string };
  let kept: { cells?: { cell_type: string; source: string | string[]; outputs?: Out[] }[]; metadata?: { kernelspec?: { language?: string } } };
  try { kept = JSON.parse(decode(data)); } catch { throw new Unreadable("damaged"); }
  const said = (text: string | string[] = "") => Array.isArray(text) ? text.join("") : text;
  const language = kept.metadata?.kernelspec?.language;
  return { flow: together((kept.cells ?? []).map(({ cell_type, source, outputs = [] }) => cell_type === "markdown" ? parseMarkdown(said(source), filed) : { blocks: [
    { id: "", type: "code", ...cell_type === "code" && language && { language }, text: said(source) },
    ...outputs.flatMap(({ text, data = {}, ename, evalue }): Block[] => {
      const picture = ["image/png", "image/jpeg"].find(type => data[type]), words = said(text ?? data["text/plain"]) || (ename ? `${ename}: ${evalue}` : "");
      return picture ? [paragraph([{ type: "image", src: `data:${picture};base64,${said(data[picture]).replace(/\s/g, "")}`, alt: "" }])] : words ? [{ id: "", type: "quote", children: [{ id: "", type: "code", text: words.trimEnd() }] }] : [];
    })] })) };
}

/// A saved letter: who wrote to whom, what it said and what came with it.
export function letter(data: Uint8Array): Paper {
  type Part = { head: Map<string, string>; body: string };
  const cut = (text: string): Part => {
    const at = /\r?\n\r?\n/.exec(text), head = at ? text.slice(0, at.index) : text;
    return { head: new Map(head.replace(/\r?\n[ \t]+/g, " ").split(/\r?\n/).map(line => [line.slice(0, line.indexOf(":")).toLowerCase(), line.slice(line.indexOf(":") + 1).trim()])), body: at ? text.slice(at.index + at[0].length) : "" };
  };
  const speak = (bytes: Uint8Array, name = "utf-8") => { try { return new TextDecoder(name).decode(bytes); } catch { return decode(bytes); } };
  const quoted = (text: string) => Uint8Array.from(text.replace(/=\r?\n/g, "").replace(/=([\da-f]{2})/gi, (_, hex) => String.fromCharCode(parseInt(hex, 16))), char => char.charCodeAt(0));
  const unwrapped = (text = "") => text.replace(/\?=\s+=\?/g, "?==?").replace(/=\?([^?]+)\?([bq])\?([^?]*)\?=/gi, (_, name, kind, body) => speak(/b/i.test(kind) ? unbase64(body) : quoted(body.replaceAll("_", " ")), name));
  const bytesOf = ({ head, body }: Part) => { const kind = head.get("content-transfer-encoding")?.toLowerCase(); return kind === "base64" ? unbase64(body.replace(/[^\w+/=]/g, "")) : kind === "quoted-printable" ? quoted(body) : Uint8Array.from(body, char => char.charCodeAt(0)); };
  const setting = (text: string | undefined, name: string) => new RegExp(`${name}\\*?=(?:"([^"]*)"|([^;\\s]+))`, "i").exec(text ?? "")?.slice(1).find(Boolean);
  const all = cut(latin(data)), attached: string[] = [], pages: Tag[] = [], texts: string[] = [], pictures = new Map<string, string>();
  const visit = (part: Part) => {
    const kind = part.head.get("content-type") ?? "text/plain", edge = setting(kind, "boundary"), name = setting(part.head.get("content-disposition"), "filename") ?? setting(kind, "name");
    if (edge) { for (const inner of part.body.split("--" + edge).slice(1)) if (!inner.startsWith("--")) visit(cut(inner.replace(/^\r?\n/, ""))); return; }
    if (/^image\//i.test(kind)) { const id = part.head.get("content-id")?.replace(/[<>]/g, ""), src = pictureOf(bytesOf(part), "x." + kind.split(/[/;]/)[1]); if (id && src) pictures.set("cid:" + id, src); }
    if (name) attached.push(unwrapped(name));
    else if (/^text\/html/i.test(kind)) pages.push(parse(speak(bytesOf(part), setting(kind, "charset")), true));
    else if (/^text\//i.test(kind)) texts.push(speak(bytesOf(part), setting(kind, "charset")));
  };
  visit(all);
  const facts = (["from", "to", "cc", "date"] as const).flatMap((label): [Label, string][] => all.head.get(label) ? [[label, unwrapped(all.head.get(label))]] : []);
  if (attached.length) facts.push(["attached", attached.join(" · ")]);
  const title = unwrapped(all.head.get("subject"));
  return { title, flow: placed([heading(1, [title ? literal(title) : { type: "label", label: "letter" }]),
    ...facts.map(([label, value]) => paragraph([{ type: "strong", children: [{ type: "label", label }] }, literal("  " + value)])), { id: "", type: "rule" },
    ...pages.length ? passagesOf(deep(pages[0], "body")[0] ?? pages[0]!, address => pictures.get(address)) : texts.flatMap(text => text.trim().split(/(?:\r?\n){2,}/).map(part => paragraph(lined(part))))]) };
}
