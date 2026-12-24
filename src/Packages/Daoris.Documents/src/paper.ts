import { inlineMarkdown, toMarkdown } from "./marked.ts";
import { heading, lined, literal, paragraph, placed, type Block, type DocumentContent } from "./model.ts";
import { english, type Wording } from "./wording.ts";

/// A document as every reader of a format gives it, so that showing, searching, comparing, handing over and saving it are each written once.
/// A new format is one function from bytes to this and one line in `formats.ts`.
export type Paper = {
  /** Words that run from top to bottom, with their notes. */ flow?: DocumentContent;
  /** Tables with their own names. */ sheets?: Sheet[];
  /** Pages whose every part has its place. */ leaves?: Leaf[];
  /** What the reader could not show, so nobody takes a gap for the author's. */ missing?: Missing[];
  title?: string; author?: string;
};
export type Missing = "chart" | "picture" | "equation" | "object" | "rows" | "font" | "shading";

export type Cell = { text: string; formula?: string; side?: "right" | "center"; strong?: boolean; value?: number; wide?: number; tall?: number; covered?: boolean };
export type Sheet = { name: string; rows: Cell[][]; hidden?: boolean; widths?: number[] };

export type Item =
  | { kind: "words"; x: number; y: number; size: number; width: number; text: string; color?: string; strong?: boolean; slant?: boolean; fixed?: boolean; turn?: number }
  | { kind: "box"; x: number; y: number; width: number; height: number; body: Line[]; fill?: string; edge?: string; stand?: "top" | "middle" | "bottom"; round?: boolean; turn?: number }
  | { kind: "picture"; at: [number, number, number, number, number, number]; src: string; alt?: string }
  | { kind: "path"; d: string; fill?: string; edge?: string; width?: number; hollow?: boolean };
export type Line = { size: number; side?: "left" | "center" | "right"; bullet?: string; depth?: number; runs: { text: string; color?: string; strong?: boolean; slant?: boolean; under?: boolean; size?: number }[] };
export type Leaf = { width: number; height: number; items: Item[]; text: string; notes?: string; fill?: string };

/// A column's letters, as a spreadsheet writes them.
export function column(index: number): string {
  let name = "";
  for (let at = index + 1; at > 0; at = Math.floor((at - 1) / 26)) name = String.fromCharCode(65 + (at - 1) % 26) + name;
  return name;
}

/// A sheet's rows as plain words, its empty edge left off.
export function values({ rows }: Sheet): string[][] {
  const wide = rows.reduce((most, cells) => Math.max(most, cells.findLastIndex(({ text }) => text) + 1), 0);
  const last = rows.findLastIndex(cells => cells.some(({ text }) => text));
  return rows.slice(0, last + 1).map(cells => Array.from({ length: wide }, (_, i) => cells[i]?.text ?? ""));
}

const row = (cells: string[]) => `| ${cells.join(" | ")} |`;

/// A document's words as Markdown. A sheet and a page each stand under their name.
export function textOf(paper: Paper, word: Wording = english): string {
  const sheets = paper.sheets?.filter(({ hidden }) => !hidden) ?? [];
  return [
    paper.flow && toMarkdown(paper.flow, { basic: true, word }).trim(),
    ...sheets.map(sheet => {
      const [head, ...rest] = values(sheet), safe = (cells: string[]) => row(cells.map(cell => inlineMarkdown(lined(cell), { basic: true }).replace(/\s*\n\s*/g, " ").replace(/\|/g, "\\|")));
      return [sheets.length > 1 && `## ${sheet.name}`, head && [safe(head), row(head.map(() => "---")), ...rest.map(safe)].join("\n")].filter(Boolean).join("\n\n");
    }),
    ...paper.leaves?.map(({ text, notes }, i) => [paper.leaves!.length > 1 && `## ${word("page", String(i + 1))}`, text,
      notes && notes.replace(/^/gm, "> ")].filter(Boolean).join("\n\n")) ?? [],
  ].filter(Boolean).join("\n\n");
}

/// Everything a document holds as words that run, for saving a page or a sheet as an article.
export function flowOf(paper: Paper): DocumentContent {
  if (paper.flow && !paper.sheets && !paper.leaves) return paper.flow;
  const said = (text: string): Block[] => text.split(/\n{2,}/).filter(Boolean).map(part => paragraph(lined(part)));
  return placed([
    ...paper.flow?.blocks ?? [],
    ...paper.sheets?.filter(({ hidden }) => !hidden).flatMap((sheet): Block[] => {
      const [head = [], ...rows] = values(sheet);
      return [heading(2, [literal(sheet.name)]), { id: "", type: "table", align: [], head: head.map(lined), rows: rows.map(cells => cells.map(lined)) }];
    }) ?? [],
    ...paper.leaves?.flatMap(({ text, notes }, i): Block[] => [heading(2, [{ type: "label", label: "page", value: String(i + 1) }]), ...said(text),
      ...notes ? [{ id: "", type: "quote" as const, children: said(notes) }] : []]) ?? [],
  ], paper.flow?.footnotes);
}
