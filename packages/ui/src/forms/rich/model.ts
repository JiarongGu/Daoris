import { graphemes } from "../../foundation/utils.ts";
import { clamp, newId } from "../core/base.ts";

/**
 * 富文本的内容模型：一串平铺的段落，缩进是一个数字。
 * 所有改动都是“旧文档 + 位置 → 新文档 + 新位置”的纯函数，没改的段落对象身份不变。
 */
export type MarkName = "bold" | "italic" | "underline" | "strike" | "code";

export interface TextPiece {
  text: string;
  marks?: readonly MarkName[];
  link?: string;
}

export interface Mention {
  /** 提到的是什么：person、file、task…，由使用的一方定 */
  kind: string;
  id: string;
  label: string;
}

export interface MentionPiece {
  mention: Mention;
}

export type Piece = TextPiece | MentionPiece;

export type BlockType =
  | "paragraph" | "heading1" | "heading2" | "heading3"
  | "bullet" | "number" | "todo" | "quote" | "code"
  | "divider" | "picture";

export interface Block {
  id: string;
  type: BlockType;
  pieces: readonly Piece[];
  indent?: number;
  /** 待办是否完成 */
  done?: boolean;
  /** 代码块的语言 */
  language?: string;
  /** 图片地址与说明 */
  src?: string;
  alt?: string;
}

export type Doc = readonly Block[];

/** 第几段的第几个字。一个提及算一个字。 */
export interface Point {
  block: number;
  offset: number;
}

export interface Span {
  anchor: Point;
  focus: Point;
}

export interface Edit {
  doc: Doc;
  span: Span;
  /** 接着打字用什么样式；不写就跟着左边的字 */
  style?: Style;
}

export const maxIndent = 6;
export const atom = "\ufffc";

export const isMention = (piece: Piece): piece is MentionPiece => "mention" in piece;
export const isVoid = (block: Block | undefined): boolean => block?.type === "divider" || block?.type === "picture";
export const isList = (type: BlockType): boolean => type === "bullet" || type === "number" || type === "todo";

export function makeBlock(type: BlockType = "paragraph", pieces: readonly Piece[] = [], rest: Partial<Block> = {}): Block {
  return { ...rest, id: newId("b"), type, pieces };
}

export function emptyDoc(): Doc {
  return [makeBlock()];
}

export const pieceLength = (piece: Piece): number => (isMention(piece) ? 1 : piece.text.length);

export function lengthOf(block: Block | undefined): number {
  return block ? block.pieces.reduce((sum, piece) => sum + pieceLength(piece), 0) : 0;
}

/** 段落的纯文字，提及用一个占位字符代替，位置才能一一对应。 */
export function plainOf(block: Block): string {
  return block.pieces.map((piece) => (isMention(piece) ? atom : piece.text)).join("");
}

export function isEmptyDoc(doc: Doc): boolean {
  return doc.every((block) => !isVoid(block) && block.pieces.every((piece) => !isMention(piece) && piece.text.trim() === ""));
}

const alike = (a: TextPiece, b: TextPiece): boolean =>
  a.link === b.link && (a.marks?.length ?? 0) === (b.marks?.length ?? 0) && (a.marks ?? []).every((mark) => b.marks?.includes(mark));

/** 去掉空的，相邻同样式的并起来。 */
export function tidyPieces(pieces: readonly Piece[]): Piece[] {
  const out: Piece[] = [];
  for (const piece of pieces) {
    if (isMention(piece)) {
      out.push(piece);
      continue;
    }
    if (!piece.text) continue;
    const last = out[out.length - 1];
    if (last && !isMention(last) && alike(last, piece)) out[out.length - 1] = { ...last, text: last.text + piece.text };
    else out.push(piece);
  }
  return out;
}

export function slicePieces(pieces: readonly Piece[], from: number, to = Infinity): Piece[] {
  const out: Piece[] = [];
  let at = 0;
  for (const piece of pieces) {
    const end = at + pieceLength(piece);
    if (end > from && at < to) {
      if (isMention(piece)) out.push(piece);
      else out.push({ ...piece, text: piece.text.slice(Math.max(0, from - at), to - at) });
    }
    at = end;
  }
  return tidyPieces(out);
}

/** 代码块里没有样式和提及。 */
function flatten(pieces: readonly Piece[]): Piece[] {
  const text = pieces.map((piece) => (isMention(piece) ? `@${piece.mention.label}` : piece.text)).join("");
  return text ? [{ text }] : [];
}

const fit = (block: Block, pieces: readonly Piece[]): Block => ({ ...block, pieces: block.type === "code" ? flatten(pieces) : tidyPieces(pieces) });

export const before = (a: Point, b: Point): boolean => a.block < b.block || (a.block === b.block && a.offset < b.offset);
export const samePoint = (a: Point, b: Point): boolean => a.block === b.block && a.offset === b.offset;
export const isCaret = (span: Span): boolean => samePoint(span.anchor, span.focus);
export const caret = (block: number, offset: number): Span => ({ anchor: { block, offset }, focus: { block, offset } });
export const edges = ({ anchor, focus }: Span): [Point, Point] => (before(focus, anchor) ? [focus, anchor] : [anchor, focus]);

export function keepPoint(doc: Doc, point: Point): Point {
  const block = clamp(point.block, 0, doc.length - 1);
  return { block, offset: clamp(point.offset, 0, lengthOf(doc[block])) };
}

export function keepSpan(doc: Doc, span: Span): Span {
  return { anchor: keepPoint(doc, span.anchor), focus: keepPoint(doc, span.focus) };
}

export function wholeSpan(doc: Doc): Span {
  return { anchor: { block: 0, offset: 0 }, focus: { block: doc.length - 1, offset: lengthOf(doc[doc.length - 1]) } };
}

function splice(doc: Doc, from: number, count: number, ...blocks: Block[]): Doc {
  const next = [...doc.slice(0, from), ...blocks, ...doc.slice(from + count)];
  return next.length ? next : emptyDoc();
}

export function removeSpan(doc: Doc, span: Span): Edit {
  const [start, end] = edges(span);
  if (samePoint(start, end)) return { doc, span: { anchor: start, focus: start } };
  const first = doc[start.block]!;
  const last = doc[end.block]!;
  if (start.block === end.block) {
    const pieces = [...slicePieces(first.pieces, 0, start.offset), ...slicePieces(first.pieces, end.offset)];
    return { doc: splice(doc, start.block, 1, fit(first, pieces)), span: caret(start.block, start.offset) };
  }
  const rest = isVoid(last) ? [] : slicePieces(last.pieces, end.offset);
  const count = end.block - start.block + 1;
  // 从分隔线开始选的：分隔线整个去掉，留下后一段的剩余部分
  if (isVoid(first)) return { doc: splice(doc, start.block, count, isVoid(last) ? makeBlock() : fit(last, rest)), span: caret(start.block, 0) };
  return {
    doc: splice(doc, start.block, count, fit(first, [...slicePieces(first.pieces, 0, start.offset), ...rest])),
    span: caret(start.block, start.offset),
  };
}

export interface Style {
  marks: readonly MarkName[];
  link?: string;
}

/** 在这里打字会是什么样式：跟着左边的字；链接只在两边都是同一个时才延续。 */
export function styleAt(block: Block | undefined, offset: number): Style {
  if (!block || block.type === "code") return { marks: [] };
  const near = (at: number): TextPiece | null => {
    const piece = slicePieces(block.pieces, at, at + 1)[0];
    return piece && !isMention(piece) ? piece : null;
  };
  const left = offset > 0 ? near(offset - 1) : null;
  const right = near(offset);
  const from = offset > 0 ? left : right;
  return { marks: from?.marks ?? [], link: left && right && left.link === right.link ? left.link : undefined };
}

const styled = (text: string, style: Style): TextPiece => ({
  text,
  ...(style.marks.length ? { marks: style.marks } : {}),
  ...(style.link ? { link: style.link } : {}),
});

export function insertPieces(doc: Doc, span: Span, pieces: readonly Piece[]): Edit {
  const cut = removeSpan(doc, span);
  const at = cut.span.focus;
  const block = cut.doc[at.block]!;
  const length = pieces.reduce((sum, piece) => sum + pieceLength(piece), 0);
  if (isVoid(block)) {
    return { doc: splice(cut.doc, at.block + 1, 0, makeBlock("paragraph", tidyPieces(pieces))), span: caret(at.block + 1, length) };
  }
  const next = fit(block, [...slicePieces(block.pieces, 0, at.offset), ...pieces, ...slicePieces(block.pieces, at.offset)]);
  const grown = lengthOf(next) - lengthOf(block);
  return { doc: splice(cut.doc, at.block, 1, next), span: caret(at.block, at.offset + grown) };
}

export function insertText(doc: Doc, span: Span, text: string, style?: Style): Edit {
  const [start] = edges(span);
  const from = style ?? (isCaret(span) ? styleAt(doc[start.block], start.offset) : styleAt(doc[start.block], start.offset + 1));
  return insertPieces(doc, span, [styled(text, from)]);
}

/** 粘贴几段进来。第一段接在光标前，后半段接在最后一段后面。 */
export function insertBlocks(doc: Doc, span: Span, blocks: readonly Block[]): Edit {
  if (!blocks.length) return { doc, span };
  const only = blocks[0]!;
  const cut = removeSpan(doc, span);
  const at = cut.span.focus;
  const block = cut.doc[at.block]!;
  if (block.type === "code") {
    return insertPieces(cut.doc, cut.span, [{ text: blocks.map((one) => flatten(one.pieces).map((piece) => (piece as TextPiece).text).join("")).join("\n") }]);
  }
  if (blocks.length === 1 && only.type === "paragraph") return insertPieces(cut.doc, cut.span, only.pieces);
  const fresh = blocks.map((one) => ({ ...one, id: newId("b") }));
  const head = isVoid(block) ? [] : slicePieces(block.pieces, 0, at.offset);
  const tail = isVoid(block) ? [] : slicePieces(block.pieces, at.offset);
  const made: Block[] = [];
  if (isVoid(block)) made.push(block);
  else if (head.length) {
    if (fresh[0]!.type === "paragraph") made.push(fit(block, [...head, ...fresh.shift()!.pieces]));
    else made.push(fit(block, head));
  }
  made.push(...fresh);
  let end = made[made.length - 1]!;
  let offset = lengthOf(end);
  if (tail.length || isVoid(end)) {
    if (isVoid(end) || end.type === "code") {
      end = makeBlock(tail.length ? block.type : "paragraph", tail);
      offset = 0;
      made.push(end);
    } else made[made.length - 1] = fit(end, [...end.pieces, ...tail]);
  }
  return { doc: splice(cut.doc, at.block, 1, ...made), span: caret(at.block + made.length - 1, offset) };
}

/** 回车。列表里空着回车就退出列表，代码块末尾空一行再回车就离开代码块。 */
export function breakBlock(doc: Doc, span: Span): Edit {
  const cut = removeSpan(doc, span);
  const at = cut.span.focus;
  const block = cut.doc[at.block]!;
  if (isVoid(block)) return { doc: splice(cut.doc, at.block + 1, 0, makeBlock()), span: caret(at.block + 1, 0) };
  const text = plainOf(block);
  if (block.type === "code") {
    const end = at.offset === text.length;
    if (end && /(^|\n)\n$/.test(text)) {
      const kept = { ...block, pieces: flatten([{ text: text.replace(/\n{1,2}$/, "") }]) };
      return { doc: splice(cut.doc, at.block, 1, kept, makeBlock()), span: caret(at.block + 1, 0) };
    }
    const line = text.slice(text.lastIndexOf("\n", at.offset - 1) + 1, at.offset);
    return insertPieces(cut.doc, cut.span, [{ text: `\n${/^[ \t]*/.exec(line)![0]}` }]);
  }
  if (!text && block.type !== "paragraph") return outdentOrPlain(cut.doc, at.block);
  if (at.offset === 0 && text && !isList(block.type)) {
    return { doc: splice(cut.doc, at.block, 0, makeBlock("paragraph", [], { indent: block.indent })), span: caret(at.block + 1, 0) };
  }
  const type = isList(block.type) || block.type === "quote" ? block.type : "paragraph";
  const next = makeBlock(type, slicePieces(block.pieces, at.offset), { indent: block.indent, ...(type === "todo" ? { done: false } : {}) });
  return { doc: splice(cut.doc, at.block, 1, fit(block, slicePieces(block.pieces, 0, at.offset)), next), span: caret(at.block + 1, 0) };
}

function outdentOrPlain(doc: Doc, at: number): Edit {
  const block = doc[at]!;
  const next: Block = block.indent
    ? { ...block, indent: block.indent - 1 }
    : { id: block.id, type: "paragraph", pieces: block.pieces };
  return { doc: splice(doc, at, 1, next), span: caret(at, 0) };
}

const words = typeof Intl !== "undefined" && "Segmenter" in Intl ? new Intl.Segmenter("zh", { granularity: "word" }) : null;

export type Reach = "letter" | "word" | "line";

function backFrom(text: string, reach: Reach): number {
  if (reach === "line") return text.length - (text.lastIndexOf("\n", text.length - 2) + 1) || 1;
  const cutter = reach === "word" ? words : graphemes;
  if (!cutter) return 1;
  // 只看最后一小截就够了
  const part = text.slice(-120);
  const trimmed = reach === "word" ? part.trimEnd() : part;
  if (!trimmed) return part.length;
  const last = [...cutter.segment(trimmed)].pop()!;
  return part.length - last.index;
}

function forwardFrom(text: string, reach: Reach): number {
  if (reach === "line") return text.indexOf("\n", 1) < 0 ? text.length : text.indexOf("\n", 1);
  const cutter = reach === "word" ? words : graphemes;
  if (!cutter) return 1;
  const part = text.slice(0, 120);
  const lead = reach === "word" ? part.length - part.trimStart().length : 0;
  const first = cutter.segment(part.slice(lead))[Symbol.iterator]().next().value;
  return lead + (first?.segment.length ?? 0);
}

export function eraseBack(doc: Doc, span: Span, reach: Reach = "letter"): Edit {
  if (!isCaret(span)) return removeSpan(doc, span);
  const at = span.focus;
  const block = doc[at.block]!;
  if (isVoid(block)) {
    // 选中的分隔线或图片：去掉它，光标回到上一段末尾
    const previous = doc[at.block - 1];
    if (previous && !isVoid(previous)) return { doc: splice(doc, at.block, 1), span: caret(at.block - 1, lengthOf(previous)) };
    return { doc: splice(doc, at.block, 1, makeBlock()), span: caret(at.block, 0) };
  }
  if (at.offset > 0) {
    const count = backFrom(plainOf(block).slice(0, at.offset), reach);
    return removeSpan(doc, { anchor: { block: at.block, offset: at.offset - count }, focus: at });
  }
  // 段首退格：先去掉样式，再与上一段合并
  if (block.indent || block.type !== "paragraph") return outdentOrPlain(doc, at.block);
  const previous = doc[at.block - 1];
  if (!previous) return { doc, span };
  if (isVoid(previous)) return { doc: lengthOf(block) ? doc : splice(doc, at.block, 1), span: caret(at.block - 1, 0) };
  const joint = lengthOf(previous);
  return { doc: splice(doc, at.block - 1, 2, fit(previous, [...previous.pieces, ...block.pieces])), span: caret(at.block - 1, joint) };
}

export function eraseForward(doc: Doc, span: Span, reach: Reach = "letter"): Edit {
  if (!isCaret(span)) return removeSpan(doc, span);
  const at = span.focus;
  const block = doc[at.block]!;
  if (isVoid(block)) {
    return doc[at.block + 1] ? { doc: splice(doc, at.block, 1), span: caret(at.block, 0) } : eraseBack(doc, span);
  }
  const text = plainOf(block);
  if (at.offset < text.length) {
    return removeSpan(doc, { anchor: at, focus: { block: at.block, offset: at.offset + forwardFrom(text.slice(at.offset), reach) } });
  }
  const next = doc[at.block + 1];
  if (!next) return { doc, span };
  if (isVoid(next)) return { doc: splice(doc, at.block + 1, 1), span };
  if (!text && block.type === "paragraph") return { doc: splice(doc, at.block, 1), span: caret(at.block, 0) };
  return { doc: splice(doc, at.block, 2, fit(block, [...block.pieces, ...next.pieces])), span };
}

/** 对选区里每一段的那一部分做同一件事。 */
function eachPart(doc: Doc, span: Span, change: (piece: TextPiece) => TextPiece): Doc {
  const [start, end] = edges(span);
  return doc.map((block, at) => {
    if (at < start.block || at > end.block || isVoid(block) || block.type === "code") return block;
    const from = at === start.block ? start.offset : 0;
    const to = at === end.block ? end.offset : Infinity;
    if (from === to) return block;
    return fit(block, [
      ...slicePieces(block.pieces, 0, from),
      ...slicePieces(block.pieces, from, to).map((piece) => (isMention(piece) ? piece : change(piece))),
      ...slicePieces(block.pieces, to),
    ]);
  });
}

function textIn(doc: Doc, span: Span): TextPiece[] {
  const [start, end] = edges(span);
  return doc.slice(start.block, end.block + 1).flatMap((block, index) => {
    if (block.type === "code" || isVoid(block)) return [];
    const at = start.block + index;
    return slicePieces(block.pieces, at === start.block ? start.offset : 0, at === end.block ? end.offset : Infinity)
      .filter((piece): piece is TextPiece => !isMention(piece));
  });
}

export function hasMark(doc: Doc, span: Span, mark: MarkName): boolean {
  const pieces = textIn(doc, span).filter((piece) => piece.text.trim());
  return pieces.length > 0 && pieces.every((piece) => piece.marks?.includes(mark));
}

const withMark = (marks: readonly MarkName[], mark: MarkName, on: boolean): readonly MarkName[] =>
  on ? (marks.includes(mark) ? marks : [...marks, mark]) : marks.filter((one) => one !== mark);

export function flipMark(marks: readonly MarkName[], mark: MarkName): readonly MarkName[] {
  return withMark(marks, mark, !marks.includes(mark));
}

export function toggleMark(doc: Doc, span: Span, mark: MarkName): Edit {
  const on = !hasMark(doc, span, mark);
  return {
    doc: eachPart(doc, span, ({ marks = [], ...piece }) => {
      const next = withMark(marks, mark, on);
      return next.length ? { ...piece, marks: next } : piece;
    }),
    span,
  };
}

export function clearMarks(doc: Doc, span: Span): Edit {
  return { doc: eachPart(doc, span, ({ text }) => ({ text })), span };
}

export function setLink(doc: Doc, span: Span, href: string | null): Edit {
  return {
    doc: eachPart(doc, span, ({ link: _, ...piece }) => (href ? { ...piece, link: href } : piece)),
    span,
  };
}

/** 光标所在的整条链接 */
export function linkAround(doc: Doc, point: Point): { span: Span; href: string } | null {
  const block = doc[point.block];
  if (!block) return null;
  let at = 0;
  let from = -1;
  let href: string | undefined;
  for (const piece of [...block.pieces, { text: "" }] as Piece[]) {
    const link = isMention(piece) ? undefined : piece.link;
    if (link !== href) {
      if (href && point.offset >= from && point.offset <= at) {
        return { href, span: { anchor: { block: point.block, offset: from }, focus: { block: point.block, offset: at } } };
      }
      href = link;
      from = at;
    }
    at += pieceLength(piece);
  }
  return null;
}

const styles = (type: BlockType, block: Block): Block => ({
  id: block.id,
  type,
  pieces: type === "code" ? flatten(block.pieces) : block.pieces,
  ...(isList(type) && block.indent ? { indent: block.indent } : {}),
  ...(type === "todo" ? { done: false } : {}),
});

/** 改段落样式；已经全是这个样式时改回正文。 */
export function setType(doc: Doc, span: Span, type: BlockType): Edit {
  const [start, end] = edges(span);
  const chosen = doc.slice(start.block, end.block + 1).filter((block) => !isVoid(block));
  const back = type !== "paragraph" && chosen.length > 0 && chosen.every((block) => block.type === type);
  if (type === "code" && !back && chosen.length > 1) {
    // 几段一起变成一个代码块
    const text = chosen.map((block) => flatten(block.pieces).map((piece) => (piece as TextPiece).text).join("")).join("\n");
    return {
      doc: splice(doc, start.block, end.block - start.block + 1, makeBlock("code", [{ text }])),
      span: caret(start.block, text.length),
    };
  }
  const next = doc.map((block, at) => (at < start.block || at > end.block || isVoid(block) ? block : styles(back ? "paragraph" : type, block)));
  return { doc: next, span: keepSpan(next, span) };
}

export function insertVoid(doc: Doc, span: Span, block: Block): Edit {
  const cut = removeSpan(doc, span);
  const at = cut.span.focus;
  const here = cut.doc[at.block]!;
  if (!isVoid(here) && !lengthOf(here)) {
    const after = cut.doc[at.block + 1] ? [] : [makeBlock()];
    return { doc: splice(cut.doc, at.block, 1, block, ...after), span: caret(at.block + 1, 0) };
  }
  if (isVoid(here)) return { doc: splice(cut.doc, at.block + 1, 0, block, makeBlock()), span: caret(at.block + 2, 0) };
  const tail = slicePieces(here.pieces, at.offset);
  return {
    doc: splice(cut.doc, at.block, 1, fit(here, slicePieces(here.pieces, 0, at.offset)), block, makeBlock("paragraph", tail)),
    span: caret(at.block + 2, 0),
  };
}

/** 缩进。一项最多比上一项深一级。 */
export function shiftIndent(doc: Doc, span: Span, by: 1 | -1): Edit {
  const [start, end] = edges(span);
  const next = [...doc];
  for (let at = start.block; at <= end.block; at += 1) {
    const block = next[at]!;
    if (isVoid(block) || block.type === "code") continue;
    const above = next[at - 1];
    const most = by > 0 ? Math.min(maxIndent, above ? (above.indent ?? 0) + 1 : 0) : maxIndent;
    const indent = clamp((block.indent ?? 0) + by, 0, Math.max(most, by > 0 ? block.indent ?? 0 : 0));
    if (indent !== (block.indent ?? 0)) next[at] = { ...block, indent };
  }
  return { doc: next, span };
}

export function moveBlocks(doc: Doc, span: Span, by: 1 | -1): Edit {
  const [start, end] = edges(span);
  if (start.block + by < 0 || end.block + by >= doc.length) return { doc, span };
  const chosen = doc.slice(start.block, end.block + 1);
  const rest = [...doc.slice(0, start.block), ...doc.slice(end.block + 1)];
  rest.splice(start.block + by, 0, ...chosen);
  const shift = (point: Point): Point => ({ ...point, block: point.block + by });
  return { doc: rest, span: { anchor: shift(span.anchor), focus: shift(span.focus) } };
}

export function changeBlock(doc: Doc, at: number, change: Partial<Omit<Block, "id" | "pieces">>): Doc {
  const block = doc[at];
  return block ? splice(doc, at, 1, { ...block, ...change }) : doc;
}

/** 取出选区里的内容，复制时用。 */
export function copySpan(doc: Doc, span: Span): Doc {
  const [start, end] = edges(span);
  return doc.slice(start.block, end.block + 1).map((block, index) => {
    const at = start.block + index;
    return isVoid(block) ? block : { ...block, pieces: slicePieces(block.pieces, at === start.block ? start.offset : 0, at === end.block ? end.offset : Infinity) };
  });
}

/** 编号列表每一项的序号。被别的段落隔开就重新数；更深的一层不打断外层。 */
export function numbersOf(doc: Doc): (number | null)[] {
  const counts: number[] = [];
  return doc.map((block) => {
    const depth = block.indent ?? 0;
    if (block.type !== "number") {
      counts.length = isList(block.type) ? Math.min(counts.length, depth) : depth > 0 ? Math.min(counts.length, depth) : 0;
      return null;
    }
    counts.length = Math.min(counts.length, depth + 1);
    counts[depth] = (counts[depth] ?? 0) + 1;
    return counts[depth]!;
  });
}
