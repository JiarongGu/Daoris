import { createContext, type MouseEvent, type ReactNode } from "react";
import type { CodeBlockData, CustomBlock, FigureBlock, Footnote, GridBlock, TableBlock } from "@daoris/documents";
import type { Source } from "../core/model.ts";
import type { HighlightTone } from "../core/people.ts";

/** 画在一片叶子上的一段标记。 */
export interface LeafMark {
  /** 属于哪条标注或建议。不含空格。 */
  id: string;
  variant: "highlight" | "comment" | "added" | "removed";
  start: number;
  end: number;
  tone?: HighlightTone;
  active?: boolean;
  /** 能按：可用键盘走到，按下告诉外面。 */
  press?: boolean;
  /** 这条标记的第一段。跨段时只有它占一个 Tab 位。 */
  head?: boolean;
  label?: string;
  /** 正文里没有的字，画在 end 之后，不算进位置。 */
  ghost?: { variant: "added" | "removed"; text: string };
}

/** 换掉某一种内容的画法。没给的照旧。 */
export interface ArticleParts {
  /** 整块代码。 */
  code?: (block: CodeBlockData) => ReactNode;
  /** 行内代码在链接外的显示。保留 children，便于选取和查找。 */
  inlineCode?: (text: string, children: ReactNode) => ReactNode;
  /** 只给代码着色。返回的文字必须与原文一字不差，标注和查找才对得上。 */
  codeText?: (text: string, language: string | undefined) => ReactNode;
  math?: (text: string, display: boolean) => ReactNode;
  /** 返回 undefined 照旧。 */
  figure?: (block: FigureBlock) => ReactNode;
  /** 单元格里的字用 `Leaf` 放。 */
  table?: (block: TableBlock) => ReactNode;
  /** 单元格能合并、里面能放整段内容的表，多半来自 Word。里面的内容用 `Blocks` 放。 */
  grid?: (block: GridBlock) => ReactNode;
  /** 链接能不能按、按下去哪里。返回 undefined 照旧。返回的内容里要有 children，标注和查找才对得上。 */
  link?: (link: { href: string; title?: string | undefined; children: ReactNode }) => ReactNode | undefined;
  /** 夹在文字里的图，`linked` 是它本身就在链接里。返回 undefined 照旧。独占一段的图走 figure。 */
  image?: (image: { src: string; alt: string; title?: string | undefined; linked: boolean }) => ReactNode | undefined;
  mention?: (mention: { id: string; label: string }) => ReactNode;
  custom?: (block: CustomBlock) => ReactNode;
}

export type CitationStyle = "number" | "name";

export interface ArticleValue {
  /** 页面元素 id 的前缀，同页放几篇也不会撞。 */
  prefix: string;
  parts: ArticleParts;
  /** 外面的图先问再取。 */
  asks?: boolean;
  headingShift: number;
  numbers: ReadonlyMap<string, string>;
  notes: ReadonlyMap<string, { number: number; note?: Footnote }>;
  sources: ReadonlyMap<string, Source>;
  citeNumbers: ReadonlyMap<string, number>;
  citations: CitationStyle;
  navigate: (id: string, keyboard: boolean) => void;
  toNote: (id: string, from: Element | null) => void;
  toReference: (id: string) => void;
  link?: ((href: string, event: MouseEvent<HTMLAnchorElement>) => void) | undefined;
  task?: ((itemId: string, checked: boolean) => void) | undefined;
  image?: ((figure: FigureBlock) => void) | undefined;
  headingLink?: ((heading: { id: string; text: string }) => void) | undefined;
}

const nothing = () => undefined;

export const ArticleContext = createContext<ArticleValue>({
  prefix: "",
  parts: {},
  headingShift: 0,
  numbers: new Map(),
  notes: new Map(),
  sources: new Map(),
  citeNumbers: new Map(),
  citations: "number",
  navigate: nothing,
  toNote: nothing,
  toReference: nothing,
});

export type MarkMap = ReadonlyMap<string, readonly LeafMark[]>;

/* 标记常变，正文不常变，所以分开放：标记动了只有叶子重画。 */
export const MarksContext = createContext<MarkMap>(new Map());
