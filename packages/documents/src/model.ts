import { english, type Label, type Wording } from "./wording.ts";

/// A document as its structure. Every reader gives this and every writer takes it, so what a mark means is decided once, whoever draws it.
/// A place in the words is told by a leaf and an offset: a heading, a paragraph, a cell, a passage of code and a caption are each one leaf with its own id.
/// A line break counts as one character; a picture, a note's mark and a citation count as none.
export type Align = "left" | "center" | "right";
export type CalloutTone = "note" | "tip" | "important" | "warning" | "caution";
/// How a run of words is set. The last two are what a tracked change put in and took out.
export type SpanType = "strong" | "emphasis" | "strike" | "mark" | "underline" | "superscript" | "subscript" | "added" | "removed";

export type Inline =
  | { type: "text"; text: string }
  | { type: SpanType; children: Inline[] }
  | { type: "code" | "key" | "math"; text: string }
  | { type: "link"; href: string; title?: string; children: Inline[] }
  | { type: "image"; src: string; alt: string; title?: string }
  | { type: "break" }
  /** A note's mark. `id` is one of `DocumentContent.footnotes`. It is not a link: it has no address, only a note. */
  | { type: "footnote"; id: string }
  /** What the words rest on, by the ids whoever shows the document knows its sources by. */
  | { type: "citation"; ids: string[] }
  | { type: "mention"; id: string; label: string }
  /** What a reader says of the file in its own voice, left for `worded` to put in the language it is shown in. */
  | { type: "label"; label: Label; value?: string };

export interface BlockBase {
  /** Unique in the document. An outline and an annotation find their place by it. */
  id: string;
  /** The line of the Markdown it starts at, from 0. */
  line?: number;
}
export interface HeadingBlock extends BlockBase { type: "heading"; level: 1 | 2 | 3 | 4 | 5 | 6; children: Inline[] }
export interface ParagraphBlock extends BlockBase { type: "paragraph"; align?: Align; children: Inline[] }
export interface ListItem extends BlockBase { checked?: boolean; children: Block[] }
export interface ListBlock extends BlockBase { type: "list"; ordered: boolean; start?: number; loose?: boolean; items: ListItem[] }
export interface QuoteBlock extends BlockBase { type: "quote"; children: Block[]; source?: Inline[] }
export interface CalloutBlock extends BlockBase { type: "callout"; tone: CalloutTone; title?: Inline[]; children: Block[]; fold?: "open" | "closed" }
export interface CodeBlockData extends BlockBase { type: "code"; text: string; language?: string; title?: string; unfinished?: boolean }
export interface TableBlock extends BlockBase { type: "table"; align: (Align | undefined)[]; head: Inline[][]; rows: Inline[][][]; caption?: Inline[] }
export interface GridCell { children: Block[]; wide?: number; tall?: number }
/// A table whose cells hold whole passages and may span. The first `head` rows name the columns.
export interface GridBlock extends BlockBase { type: "grid"; head: number; rows: GridCell[][] }
export interface FigureBlock extends BlockBase { type: "figure"; src: string; alt: string; caption?: Inline[]; width?: number; height?: number }
export interface ToggleBlock extends BlockBase { type: "toggle"; summary: Inline[]; children: Block[]; open?: boolean }
export interface MathBlock extends BlockBase { type: "math"; text: string }
export interface RuleBlock extends BlockBase { type: "rule" }
/// An application's own content. Only it knows how to draw the data; `text` is what everyone else reads.
export interface CustomBlock extends BlockBase { type: "custom"; name: string; data?: unknown; text?: string }

export type Block =
  | HeadingBlock | ParagraphBlock | ListBlock | QuoteBlock | CalloutBlock | CodeBlockData
  | TableBlock | GridBlock | FigureBlock | ToggleBlock | MathBlock | RuleBlock | CustomBlock;

export interface Footnote { id: string; children: Block[] }

export interface DocumentContent {
  blocks: Block[];
  /** In the order the words first point at them. */
  footnotes?: Footnote[];
  /** The sources the words rest on, in the order they are first named. */
  cited?: string[];
  /** The settings some writers keep above a Markdown file. */
  meta?: Record<string, string>;
}

export const isContent = (value: DocumentContent | readonly Block[]): value is DocumentContent => !Array.isArray(value);
export const contentOf = (value: DocumentContent | readonly Block[]): DocumentContent => isContent(value) ? value : { blocks: [...value] };

/// The ids of a block's leaves where it has several. A `row` of -1 is the head.
export const leafId = {
  title: (block: BlockBase) => `${block.id}/title`,
  source: (block: BlockBase) => `${block.id}/source`,
  caption: (block: BlockBase) => `${block.id}/caption`,
  cell: (block: BlockBase, row: number, column: number) => `${block.id}/${row < 0 ? "head" : row}/${column}`,
};

// Words.

export const mentionText = (label: string): string => label.startsWith("@") ? label : `@${label}`;

/// The characters some inlines stand for, one for one with what is drawn.
export function plainText(inlines: readonly Inline[]): string {
  let text = "";
  for (const inline of inlines) switch (inline.type) {
    case "text": case "code": case "key": case "math": text += inline.text; break;
    case "break": text += "\n"; break;
    case "mention": text += mentionText(inline.label); break;
    case "label": text += english(inline.label, inline.value); break;
    case "image": case "footnote": case "citation": break;
    default: text += plainText(inline.children);
  }
  return text;
}

export interface TextLeaf { id: string; text: string }

/// Every leaf in reading order, the notes last.
export function leavesOf(content: DocumentContent | readonly Block[]): TextLeaf[] {
  const leaves: TextLeaf[] = [], { blocks, footnotes } = contentOf(content);
  const add = (id: string, inlines: readonly Inline[]) => { leaves.push({ id, text: plainText(inlines) }); return inlines as Inline[]; };
  const keep = (id: string, text: string) => { leaves.push({ id, text }); return text; };
  mapLeaves(blocks, add, keep);
  footnotes?.forEach(note => mapLeaves(note.children, add, keep));
  return leaves;
}

// Changing.

/// `map`, but the same array back when nothing in it changed.
export function mapSame<T>(items: T[], each: (item: T, at: number) => T): T[] {
  let moved = false;
  const next = items.map((item, at) => {
    const result = each(item, at);
    moved ||= result !== item;
    return result;
  });
  return moved ? next : items;
}

/// Changes what each leaf holds, in reading order. A block nothing changed in stays the object it was, so it is not drawn again.
export function mapLeaves(blocks: readonly Block[], change: (id: string, inlines: Inline[]) => Inline[], changeText: (id: string, text: string) => string = (_, text) => text): Block[] {
  const walk = (inner: Block[]): Block[] => mapSame(inner, one);
  function one(block: Block): Block {
    switch (block.type) {
      case "heading": case "paragraph": {
        const children = change(block.id, block.children);
        return children === block.children ? block : { ...block, children };
      }
      case "code": case "math": {
        const text = changeText(block.id, block.text);
        return text === block.text ? block : { ...block, text };
      }
      case "list": {
        const items = mapSame(block.items, item => {
          const children = walk(item.children);
          return children === item.children ? item : { ...item, children };
        });
        return items === block.items ? block : { ...block, items };
      }
      case "quote": {
        const children = walk(block.children), source = block.source && change(leafId.source(block), block.source);
        return children === block.children && source === block.source ? block : { ...block, children, source };
      }
      case "callout": {
        const title = block.title && change(leafId.title(block), block.title), children = walk(block.children);
        return children === block.children && title === block.title ? block : { ...block, title, children };
      }
      case "toggle": {
        const summary = change(leafId.title(block), block.summary), children = walk(block.children);
        return children === block.children && summary === block.summary ? block : { ...block, summary, children };
      }
      case "table": {
        const caption = block.caption && change(leafId.caption(block), block.caption);
        const head = mapSame(block.head, (cell, column) => change(leafId.cell(block, -1, column), cell));
        const rows = mapSame(block.rows, (row, at) => mapSame(row, (cell, column) => change(leafId.cell(block, at, column), cell)));
        return caption === block.caption && head === block.head && rows === block.rows ? block : { ...block, caption, head, rows };
      }
      case "grid": {
        const rows = mapSame(block.rows, row => mapSame(row, cell => {
          const children = walk(cell.children);
          return children === cell.children ? cell : { ...cell, children };
        }));
        return rows === block.rows ? block : { ...block, rows };
      }
      case "figure": {
        const caption = block.caption && change(leafId.caption(block), block.caption);
        return caption === block.caption ? block : { ...block, caption };
      }
      case "rule": case "custom": return block;
    }
  }
  return walk(blocks as Block[]);
}

/// Changes inlines at every depth, the outer before the inner. One changed to nothing is taken out.
export function mapInlines(inlines: Inline[], change: (inline: Inline) => Inline | undefined): Inline[] {
  let moved = false;
  const next = inlines.flatMap(inline => {
    let made = change(inline);
    if (made && "children" in made) {
      const children = mapInlines(made.children, change);
      if (children !== made.children) made = { ...made, children };
    }
    moved ||= made !== inline;
    return made ? [made] : [];
  });
  return moved ? next : inlines;
}

/// `mapInlines` over a whole document, its notes too.
export function mapContent(content: DocumentContent, change: (inline: Inline) => Inline | undefined): DocumentContent {
  const each = (_: string, inlines: Inline[]) => mapInlines(inlines, change), blocks = mapLeaves(content.blocks, each);
  const footnotes = content.footnotes && mapSame(content.footnotes, note => {
    const children = mapLeaves(note.children, each);
    return children === note.children ? note : { ...note, children };
  });
  return blocks === content.blocks && footnotes === content.footnotes ? content : { ...content, blocks, ...footnotes && { footnotes } };
}

/// What a reader said in its own voice, as words of the language the document is shown in.
export const worded = (content: DocumentContent, word: Wording): DocumentContent =>
  mapContent(content, inline => inline.type === "label" ? { type: "text", text: word(inline.label, inline.value) } : inline);

// Making.

export const literal = (text: string): Inline => ({ type: "text", text });
export const paragraph = (children: Inline[], align?: Align): ParagraphBlock => ({ id: "", type: "paragraph", ...align && { align }, children });
export const heading = (level: number, children: Inline[]): HeadingBlock => ({ id: "", type: "heading", level: Math.min(6, Math.max(1, level)) as 1, children });
export const listed = (items: { checked?: boolean; children: Block[] }[], start?: number): ListBlock =>
  ({ id: "", type: "list", ordered: start !== undefined, ...start !== undefined && start !== 1 && { start }, items: items.map(item => ({ id: "", ...item })) });
export const gridded = (rows: GridCell[][], head = 0): GridBlock => ({ id: "", type: "grid", head, rows });
/// Lines of words, each on a line of its own.
export const lined = (text: string): Inline[] => text.split(/\r?\n/).flatMap((line, i): Inline[] => [...i ? [{ type: "break" } as const] : [], ...line ? [literal(line)] : []]);

/// Names headings after their words, and the second of a name after its place.
export function naming(): (text: string) => string {
  const used = new Map<string, number>();
  return text => {
    const count = used.get(text) ?? 0;
    used.set(text, count + 1);
    return count ? `${text}-${count}` : text;
  };
}
export const slug = (children: readonly Inline[]): string => plainText(children).trim().toLowerCase().replace(/[^\p{L}\p{N}\s_-]/gu, "").replace(/\s+/gu, "-") || "section";

/// Gives blocks put together by hand, or from several texts, their ids: the same ids Markdown of the same shape is read with.
export function placed(blocks: readonly Block[], footnotes: readonly Footnote[] = []): DocumentContent {
  const name = naming();
  const walk = (inner: readonly Block[], path: string): Block[] => inner.map((block, at): Block => {
    const id = path + at;
    switch (block.type) {
      case "heading": return { ...block, id: name(slug(block.children)) };
      case "list": return { ...block, id, items: block.items.map((item, i) => ({ ...item, id: `${id}.${i}`, children: walk(item.children, `${id}.${i}.`) })) };
      case "quote": case "callout": case "toggle": return { ...block, id, children: walk(block.children, id + ".") };
      case "grid": return { ...block, id, rows: block.rows.map((row, y) => row.map((cell, x) => ({ ...cell, children: walk(cell.children, `${id}.${y}/${x}.`) }))) };
      default: return { ...block, id };
    }
  });
  const content: DocumentContent = { blocks: walk(blocks, ":") };
  if (footnotes.length) content.footnotes = footnotes.map(({ id, children }) => ({ id, children: walk(children, `:note-${id}.`) }));
  return content;
}

/// Several texts as one, one after another. A note keeps to the text it was written in, though two texts call theirs by one name.
export function together(contents: readonly DocumentContent[]): DocumentContent {
  const notes: Footnote[] = [], taken = new Set<string>();
  const blocks = contents.flatMap(content => {
    const names = new Map(content.footnotes?.map(({ id }) => {
      let free = id;
      for (let n = 2; taken.has(free); n++) free = `${id}-${n}`;
      taken.add(free);
      return [id, free];
    }));
    const own = mapContent(content, inline => inline.type === "footnote" && names.get(inline.id) !== inline.id ? { ...inline, id: names.get(inline.id) ?? inline.id } : inline);
    notes.push(...own.footnotes?.map(note => ({ ...note, id: names.get(note.id)! })) ?? []);
    return own.blocks;
  });
  return placed(blocks, notes);
}
