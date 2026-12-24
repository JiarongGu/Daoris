import { Archive, Unreadable } from "./bytes.ts";
import { gridded, heading, listed, literal, paragraph, placed, type Align, type Block, type Footnote, type GridCell, type Inline, type SpanType } from "./model.ts";
import type { Missing, Paper } from "./paper.ts";
import { deep, down, on, parse, relations, tags, words, type Tag } from "./xml.ts";

type Style = { name: string; base?: string; level?: number; list?: Tag; strong?: boolean; slant?: boolean };
type Level = { format: string; text: string; start: number };

const numerals = ["", "一", "二", "三", "四", "五", "六", "七", "八", "九"];
function han(value: number): string {
  if (value < 10) return numerals[value] || "零";
  if (value < 20) return "十" + numerals[value % 10];
  if (value < 100) return numerals[Math.floor(value / 10)] + "十" + numerals[value % 10];
  return numerals[Math.floor(value / 100)] + "百" + (value % 100 ? (value % 100 < 10 ? "零" : value % 100 < 20 ? "一" : "") + han(value % 100) : "");
}
const roman = (value: number) => ([[1000, "m"], [900, "cm"], [500, "d"], [400, "cd"], [100, "c"], [90, "xc"], [50, "l"], [40, "xl"], [10, "x"], [9, "ix"], [5, "v"], [4, "iv"], [1, "i"]] as const)
  .reduce((text, [size, mark]) => { while (value >= size) { text += mark; value -= size; } return text; }, "");
/// A number the way a list was told to write it.
export function numbered(value: number, format: string): string {
  switch (format) {
    case "lowerLetter": case "upperLetter": {
      const letter = String.fromCharCode(97 + (value - 1) % 26).repeat(Math.ceil(value / 26));
      return format === "upperLetter" ? letter.toUpperCase() : letter;
    }
    case "lowerRoman": return roman(value);
    case "upperRoman": return roman(value).toUpperCase();
    case "chineseCounting": case "chineseCountingThousand": case "japaneseCounting": case "taiwaneseCountingThousand": case "ideographDigital": return han(value);
    case "decimalZero": return String(value).padStart(2, "0");
    case "decimalEnclosedCircle": case "decimalEnclosedCircleChinese": return value <= 20 ? String.fromCharCode(0x245f + value) : String(value);
    case "none": return "";
    default: return String(value);
  }
}

/// Puts words that look the same into one piece, and leaves out what is empty.
export function joined(body: Inline[]): Inline[] {
  const found: Inline[] = [];
  for (const part of body) {
    const last = found.at(-1);
    if (part.type === "text") {
      if (!part.text) continue;
      if (last?.type === "text") found[found.length - 1] = literal(last.text + part.text);
      else found.push(part);
    }
    else if ("children" in part && part.type !== "link" && last?.type === part.type) found[found.length - 1] = { type: part.type, children: joined([...last.children, ...part.children]) };
    else found.push(part);
  }
  return found;
}

/// Turns paragraphs that carry a depth into lists inside lists.
export function nested(items: { depth: number; start?: number; body: Inline[] }[]): Block[] {
  const found: Block[] = [];
  for (let at = 0; at < items.length;) {
    const { depth, start } = items[at]!, list: { children: Block[] }[] = [];
    while (at < items.length && items[at]!.depth >= depth && (items[at]!.depth > depth || (items[at]!.start === undefined) === (start === undefined))) {
      if (items[at]!.depth === depth) list.push({ children: [paragraph(items[at++]!.body)] });
      else {
        const inner = items.slice(at).findIndex(item => item.depth <= depth), end = inner < 0 ? items.length : at + inner;
        list.at(-1)!.children.push(...nested(items.slice(at, end)));
        at = end;
      }
    }
    found.push(listed(list, start));
  }
  return found;
}

/// A Word document: its words in order with headings, numbering, tables, pictures, notes, comments and tracked changes.
export function word(data: Uint8Array): Paper {
  const archive = new Archive(data), roots = relations(archive, "");
  const main = [...roots.values()].find(({ kind }) => kind === "officeDocument")?.to ?? "word/document.xml", source = archive.text(main);
  if (source === undefined) throw new Unreadable("damaged");
  const own = relations(archive, main), missing = new Set<Missing>();
  // What a link or a picture stands for is told beside the part it stands in: the article, or its notes.
  let links = own;
  const pathOf = (kind: string) => [...own.values()].find(link => link.kind === kind)?.to;
  const part = (kind: string) => {
    const path = pathOf(kind), text = path && archive.text(path);
    return text ? tags(parse(text))[0] : undefined;
  };

  const styles = new Map<string, Style>(tags(part("styles"), "style").map(tag => {
    const own = down(tag, "pPr"), run = down(tag, "rPr"), outline = down(own, "outlineLvl")?.attrs.val;
    return [tag.attrs.styleId!, { name: down(tag, "name")?.attrs.val ?? "", base: down(tag, "basedOn")?.attrs.val, level: outline === undefined ? undefined : Number(outline) + 1,
      list: down(own, "numPr"), strong: down(run, "b") && on(down(run, "b")), slant: down(run, "i") && on(down(run, "i")) }];
  }));
  function styled<K extends keyof Style>(id: string | undefined, key: K): Style[K] | undefined {
    for (let at = id, left = 12; at && left > 0; left--) {
      const style = styles.get(at);
      if (style?.[key] !== undefined) return style[key];
      at = style?.base;
    }
  }
  const headingOf = (id: string | undefined, own: Tag | undefined): number | undefined => {
    const said = down(own, "outlineLvl")?.attrs.val, name = id && styles.get(id)?.name || id || "";
    const level = said !== undefined ? Number(said) + 1 : Number(/^(?:heading|标题)\s*(\d)/i.exec(name)?.[1]) || (/^(title|标题)$/i.test(name) ? 1 : styled(id, "level"));
    return level && level < 10 ? level : undefined;
  };

  const numbering = part("numbering"), counts = new Map<string, number[]>();
  const kinds = new Map(tags(numbering, "abstractNum").map(tag => [tag.attrs.abstractNumId, tag]));
  const levels = new Map(tags(numbering, "num").map(tag => {
    const kind = down(tag, "abstractNumId")?.attrs.val ?? "", found = new Map<number, Level>();
    for (const level of [...tags(kinds.get(kind), "lvl"), ...tags(tag, "lvlOverride").flatMap(over => tags(over, "lvl"))])
      found.set(Number(level.attrs.ilvl), { format: down(level, "numFmt")?.attrs.val ?? "decimal", text: down(level, "lvlText")?.attrs.val ?? "", start: Number(down(level, "start")?.attrs.val ?? 1) });
    for (const over of tags(tag, "lvlOverride")) {
      const start = down(over, "startOverride")?.attrs.val, level = found.get(Number(over.attrs.ilvl));
      if (start !== undefined && level) found.set(Number(over.attrs.ilvl), { ...level, start: Number(start) });
    }
    // Lists made from one definition count on together, unless one of them was told to begin again.
    return [tag.attrs.numId!, { found, group: down(tag, "lvlOverride") ? "own/" + tag.attrs.numId : kind }];
  }));
  function mark(id: string, depth: number): { label: string; level: Level; value: number } | undefined {
    const list = levels.get(id), level = list?.found.get(depth);
    if (!list || !level) return;
    const at = counts.get(list.group) ?? [];
    at[depth] = at[depth] === undefined ? level.start : at[depth]! + 1;
    at.length = depth + 1;
    counts.set(list.group, at);
    const label = level.format === "bullet" ? "•" : level.text.replace(/%(\d)/g, (_, n) => {
      const upper = list.found.get(Number(n) - 1);
      return numbered(at[Number(n) - 1] ?? upper?.start ?? 1, upper?.format ?? "decimal");
    });
    return { label, level, value: at[depth]! };
  }

  const notes: Footnote[] = [], noted = new Map<string, string>();
  const noteParts = new Map(["footnote", "endnote", "comment"].map(kind => [kind, new Map(tags(part(kind + "s"), kind).map(tag => [tag.attrs.id, tag]))]));
  // A footnote, an endnote and a comment are each a note of the document. A comment says whose it is.
  function note(kind: string, id?: string): Inline[] {
    const tag = id === undefined ? undefined : noteParts.get(kind)?.get(id), key = `${kind}/${id}`;
    if (!tag) return [];
    let name = noted.get(key);
    if (!name) {
      const entry: Footnote = { id: name = String(notes.length + 1), children: [] };
      noted.set(key, name);
      notes.push(entry);
      const outer = links, path = pathOf(kind + "s");
      links = path ? relations(archive, path) : links;
      const [first, ...rest] = blocksOf(tag), words = first?.type === "paragraph" ? first.children : [];
      links = outer;
      if (words[0]?.type === "text") words[0] = literal(words[0].text.trimStart());
      const by: Inline[] = kind === "comment" ? [{ type: "strong", children: [{ type: "label", label: "comment", ...tag.attrs.author && { value: tag.attrs.author } }] }, literal(" ")] : [];
      entry.children = [paragraph(joined([...by, ...words])), ...first && first.type !== "paragraph" ? [first] : [], ...rest].filter(block => block.type !== "paragraph" || block.children.length);
    }
    return [{ type: "footnote", id: name }];
  }

  let boxes: Block[] = [];
  function picture(tag: Tag): Inline[] {
    const about = deep(tag, "docPr")[0]?.attrs, id = deep(tag, "blip")[0]?.attrs["r:embed"] ?? deep(tag, "imagedata")[0]?.attrs["r:id"];
    for (const box of deep(tag, "txbxContent")) boxes.push(...blocksOf(box));
    if (deep(tag, "chart").length) missing.add("chart");
    if (!id) return [];
    const path = links.get(id)?.to, src = path && archive.picture(path);
    if (!src) missing.add("picture");
    return src ? [{ type: "image", src, alt: about?.descr || about?.title || "" }] : [literal("["), { type: "label", label: "picture" }, literal("]")];
  }

  function run(tag: Tag): Inline[] {
    const look = down(tag, "rPr"), style = down(look, "rStyle")?.attrs.val, body: Inline[] = [];
    if (on(down(look, "vanish"))) return [];
    for (const kid of tags(tag)) switch (kid.name) {
      case "t": case "delText": body.push(literal(words(kid))); break;
      case "tab": body.push(literal("\t")); break;
      case "br": case "cr": if (kid.attrs.type !== "page") body.push({ type: "break" }); break;
      case "noBreakHyphen": body.push(literal("-")); break;
      case "sym": { const code = parseInt(kid.attrs.char ?? "", 16); body.push(literal(code >= 0xf000 ? ({ 0xf0fe: "☑", 0xf0a8: "☐", 0xf06f: "☐", 0xf0fc: "✓", 0xf0e0: "→", 0xf0b7: "•" })[code] ?? "•" : code ? String.fromCharCode(code) : "")); break; }
      case "drawing": case "pict": case "object": body.push(...picture(kid)); break;
      case "AlternateContent": body.push(...tags(down(kid, "Choice") ?? down(kid, "Fallback")).flatMap(picture)); break;
      case "footnoteReference": body.push(...note("footnote", kid.attrs.id)); break;
      case "endnoteReference": body.push(...note("endnote", kid.attrs.id)); break;
      case "commentReference": body.push(...note("comment", kid.attrs.id)); break;
    }
    const set = (name: string, own?: boolean) => down(look, name) ? on(down(look, name)) : !!own, raised = down(look, "vertAlign")?.attrs.val;
    const looks: (SpanType | false)[] = [set("b", styled(style, "strong")) && "strong", set("i", styled(style, "slant")) && "emphasis", set("u") && "underline", (set("strike") || set("dstrike")) && "strike",
      set("highlight") && "mark", raised === "superscript" && "superscript", raised === "subscript" && "subscript"];
    // What a note is called by is no part of how its mark is set.
    if (body.every(({ type }) => type === "footnote")) return body;
    return looks.reduce<Inline[]>((inside, type) => type ? [{ type, children: inside }] : inside, body);
  }

  // A field keeps how it was worked out beside what it says. Only what it says is for reading.
  function runs(tag: Tag, field = { depth: 0, asking: false }): Inline[] {
    return tags(tag).flatMap((kid): Inline[] => {
      switch (kid.name) {
        case "r": {
          const change = down(kid, "fldChar")?.attrs.fldCharType;
          if (change === "begin") { field.depth++; field.asking = true; }
          else if (change === "separate") field.asking = false;
          else if (change === "end") { field.depth--; field.asking = false; }
          return change || field.asking ? [] : run(kid);
        }
        case "hyperlink": {
          const to = links.get(kid.attrs["r:id"] ?? ""), body = joined(runs(kid, field));
          return to?.outside && body.length ? [{ type: "link", href: to.to, children: body }] : body;
        }
        case "ins": case "moveTo": return [{ type: "added", children: runs(kid, field) }];
        case "del": case "moveFrom": return [{ type: "removed", children: runs(kid, field) }];
        case "oMath": case "oMathPara": missing.add("equation"); return [{ type: "code", text: deep(kid, "t").map(words).join("") }];
        case "sdt": return runs(down(kid, "sdtContent") ?? kid, field);
        case "smartTag": case "fldSimple": case "customXml": return runs(kid, field);
        default: return [];
      }
    });
  }

  function table(tag: Tag): Block {
    const rows: GridCell[][] = [], open = new Map<number, { tall?: number }>();
    let head = 0;
    for (const [i, line] of tags(tag, "tr").entries()) {
      const cells: GridCell[] = [];
      let at = Number(down(line, "trPr", "gridBefore")?.attrs.val ?? 0);
      if (at) cells.push({ children: [], wide: at });
      for (const cell of tags(line).flatMap(kid => kid.name === "tc" ? [kid] : kid.name === "sdt" ? deep(kid, "tc") : [])) {
        const own = down(cell, "tcPr"), wide = Number(down(own, "gridSpan")?.attrs.val ?? 1), merge = down(own, "vMerge");
        const above = open.get(at);
        if (merge && merge.attrs.val !== "restart" && above) above.tall = (above.tall ?? 1) + 1;
        else {
          const made: GridCell = { children: blocksOf(cell), ...wide > 1 && { wide } };
          cells.push(made);
          if (merge) open.set(at, made); else open.delete(at);
        }
        at += wide;
      }
      if (i === head && on(down(line, "trPr", "tblHeader"))) head++;
      rows.push(cells);
    }
    return gridded(rows, head || (rows.length > 1 && down(tag, "tblPr", "tblLook")?.attrs.firstRow !== "0" ? 1 : 0));
  }

  function blocksOf(tag: Tag): Block[] {
    const found: Block[] = [];
    let items: { depth: number; start?: number; body: Inline[] }[] = [];
    const flush = () => { if (items.length) found.push(...nested(items)); items = []; };
    for (const kid of tags(tag)) {
      if (kid.name === "sdt") { flush(); found.push(...blocksOf(down(kid, "sdtContent") ?? kid)); continue; }
      if (kid.name === "ins" || kid.name === "customXml") { flush(); found.push(...blocksOf(kid)); continue; }
      if (kid.name === "tbl") { flush(); found.push(table(kid)); continue; }
      if (kid.name !== "p") continue;
      const own = down(kid, "pPr"), style = down(own, "pStyle")?.attrs.val, level = headingOf(style, own), list = down(own, "numPr") ?? styled(style, "list");
      const id = down(list, "numId")?.attrs.val ?? down(styled(style, "list"), "numId")?.attrs.val, depth = Number(down(list, "ilvl")?.attrs.val ?? (level ? level - 1 : 0));
      const before = boxes;
      boxes = [];
      const body = joined(runs(kid)), inside = boxes;
      boxes = before;
      const label = id && id !== "0" && (body.length || inside.length) ? mark(id, depth) : undefined;
      const align = ({ center: "center", right: "right", end: "right" } as Record<string, Align>)[down(own, "jc")?.attrs.val ?? ""], all = label?.label ? joined([literal(label.label + " "), ...body]) : body;
      if (level && body.length) { flush(); found.push(heading(level, all)); }
      else if (label && (label.level.format === "bullet" || label.level.format === "decimal" && /^%\d[.)、．]?$/.test(label.level.text)))
        items.push({ depth, start: label.level.format === "bullet" ? undefined : label.value, body });
      else if (body.length) { flush(); found.push(paragraph(all, align)); }
      if (inside.length) { flush(); found.push({ id: "", type: "quote", children: inside }); }
      if (deep(kid, "br").some(({ attrs }) => attrs.type === "page")) { flush(); found.push({ id: "", type: "rule" }); }
    }
    flush();
    return found;
  }

  const flow = placed(blocksOf(down(tags(parse(source))[0], "body")!), notes);
  const about = archive.text([...roots.values()].find(({ kind }) => kind === "core-properties")?.to ?? "docProps/core.xml"), core = about ? tags(parse(about))[0] : undefined;
  return { flow, missing: [...missing], title: words(down(core, "title")) || undefined, author: words(down(core, "creator")) || undefined };
}
