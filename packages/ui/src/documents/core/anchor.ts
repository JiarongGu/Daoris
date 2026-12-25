/*
  把一段文字记住，再找回来。

  记下的是起止位置，加上原话和前后各一小段。文档没变时直接按位置取；变了就按原话找，
  同一句话出现多次时比前后文；原话也改过时看前后文之间还剩什么。都找不到就如实说找不到。
*/

import { leavesOf, type Block, type DocumentContent, type TextLeaf } from "@daoris/documents";

export interface TextPoint {
  /** 叶子的编号。 */
  block: string;
  offset: number;
}

export interface TextAnchor {
  start: TextPoint;
  end: TextPoint;
  /** 选中的原话。跨段时段与段之间是换行。 */
  quote: string;
  before?: string;
  after?: string;
}

/** 一片叶子里的一段。 */
export interface TextSpan {
  block: string;
  start: number;
  end: number;
}

export interface TextIndex {
  leaves: TextLeaf[];
  /** 每片叶子在全文里的起点。 */
  starts: number[];
  places: Map<string, number>;
  /** 全文，叶子之间隔一个换行。 */
  text: string;
}

export interface ResolvedAnchor {
  spans: TextSpan[];
  /** exact：原处原话；moved：换了地方；changed：原话也改过，按前后文推出来的。 */
  match: "exact" | "moved" | "changed";
  /** 在全文里的位置，用来排先后。 */
  from: number;
  to: number;
}

const CONTEXT = 32;

export function indexLeaves(leaves: TextLeaf[]): TextIndex {
  const starts: number[] = [];
  const places = new Map<string, number>();
  let at = 0;
  leaves.forEach((leaf, position) => {
    starts.push(at);
    places.set(leaf.id, position);
    at += leaf.text.length + 1;
  });
  return { leaves, starts, places, text: leaves.map((leaf) => leaf.text).join("\n") };
}

export const indexContent = (content: DocumentContent | readonly Block[]): TextIndex => indexLeaves(leavesOf(content));

/** 全文里的一段拆到各片叶子上。 */
export function spansOf(index: TextIndex, from: number, to: number): TextSpan[] {
  const spans: TextSpan[] = [];
  for (let at = leafAt(index, from); at < index.leaves.length && index.starts[at] <= to; at += 1) {
    const { id, text } = index.leaves[at];
    const start = Math.max(0, from - index.starts[at]);
    const end = Math.min(text.length, to - index.starts[at]);
    if (end > start || (from === to && start <= text.length)) spans.push({ block: id, start, end: Math.max(start, end) });
    if (from === to) break;
  }
  return spans;
}

function leafAt(index: TextIndex, position: number): number {
  let low = 0;
  let high = index.starts.length - 1;
  while (low < high) {
    const middle = Math.ceil((low + high) / 2);
    if (index.starts[middle] <= position) low = middle;
    else high = middle - 1;
  }
  return Math.max(0, low);
}

export function positionOf(index: TextIndex, point: TextPoint): number | undefined {
  const at = index.places.get(point.block);
  if (at === undefined || point.offset > index.leaves[at].text.length) return undefined;
  return index.starts[at] + point.offset;
}

/** 全文里的一段记成锚点。 */
export function anchorAt(index: TextIndex, from: number, to: number): TextAnchor | undefined {
  if (index.leaves.length === 0) return undefined;
  const first = leafAt(index, from);
  const last = leafAt(index, to);
  return {
    start: { block: index.leaves[first].id, offset: from - index.starts[first] },
    end: { block: index.leaves[last].id, offset: to - index.starts[last] },
    quote: index.text.slice(from, to),
    before: index.text.slice(Math.max(0, from - CONTEXT), from),
    after: index.text.slice(to, to + CONTEXT),
  };
}

/** 按一句话做锚点。occurrence 从 0 起，指第几次出现。 */
export function anchorOf(content: DocumentContent | readonly Block[] | TextIndex, quote: string, occurrence = 0): TextAnchor | undefined {
  const index = isIndex(content) ? content : indexContent(content);
  let at = -1;
  for (let count = 0; count <= occurrence; count += 1) {
    at = index.text.indexOf(quote, at + 1);
    if (at < 0) return undefined;
  }
  return anchorAt(index, at, at + quote.length);
}

function isIndex(value: DocumentContent | readonly Block[] | TextIndex): value is TextIndex {
  return !Array.isArray(value) && "leaves" in value;
}

export function resolveAnchor(index: TextIndex, anchor: TextAnchor): ResolvedAnchor | undefined {
  const { quote } = anchor;
  const before = anchor.before ?? "";
  const after = anchor.after ?? "";
  const from = positionOf(index, anchor.start);
  const to = positionOf(index, anchor.end);
  const found = (start: number, end: number, match: ResolvedAnchor["match"]): ResolvedAnchor => ({ spans: spansOf(index, start, end), match, from: start, to: end });

  if (from !== undefined && to !== undefined && to >= from && index.text.slice(from, to) === quote) {
    // 插入点没有原话可比，前后文至少要有一边对得上
    const fits = quote !== "" || (!before && !after)
      || (before !== "" && index.text.slice(0, from).endsWith(before.slice(-8)))
      || (after !== "" && index.text.slice(from).startsWith(after.slice(0, 8)));
    if (fits) return found(from, to, "exact");
  }

  const near = from ?? Math.min(index.text.length, index.starts[index.places.get(anchor.start.block) ?? -1] ?? 0);
  if (quote) {
    let best: { at: number; score: number } | undefined;
    for (let at = index.text.indexOf(quote), seen = 0; at >= 0 && seen < 400; at = index.text.indexOf(quote, at + 1), seen += 1) {
      const score = common(index.text.slice(Math.max(0, at - CONTEXT), at), before, true) + common(index.text.slice(at + quote.length, at + quote.length + CONTEXT), after, false)
        - Math.abs(at - near) / (index.text.length + 1);
      if (!best || score > best.score) best = { at, score };
    }
    // 太短的词到处都有，前后文都对不上时不算找到
    if (best && (quote.length >= 6 || best.score > 2)) return found(best.at, best.at + quote.length, "moved");
  }

  for (const size of [CONTEXT, 16, 8]) {
    const head = before.slice(-size);
    const tail = after.slice(0, size);
    if (head.length < Math.min(4, size) && tail.length < 4) break;
    const start = head ? closest(index.text, head, near - head.length) : -1;
    if (start < 0 && head) continue;
    const begin = head ? start + head.length : near;
    const end = tail ? index.text.indexOf(tail, begin) : begin + quote.length;
    if (end < begin || end - begin > quote.length * 2 + 24) continue;
    if (!head && begin !== end - quote.length) continue;
    return found(begin, Math.min(end, index.text.length), quote === "" && end === begin ? "moved" : "changed");
  }
  return undefined;
}

function common(actual: string, expected: string, fromEnd: boolean): number {
  const most = Math.min(actual.length, expected.length);
  let count = 0;
  while (count < most && (fromEnd ? actual[actual.length - 1 - count] === expected[expected.length - 1 - count] : actual[count] === expected[count])) count += 1;
  return count;
}

function closest(text: string, part: string, near: number): number {
  const later = text.indexOf(part, Math.max(0, near));
  const earlier = text.lastIndexOf(part, Math.max(0, near));
  if (later < 0 || earlier < 0) return Math.max(later, earlier);
  return later - near < near - earlier ? later : earlier;
}

/* ---------- 页面上的文字 ---------- */

/** 叶子在页面上带着这个属性；带 data-du-skip 的是界面，不算文字。 */
export const LEAF = "data-du-text";
export const SKIP = "data-du-skip";

/** 画成别的样子的公式、提及：显示的字与原文不同，按这个长度整块算。 */
export const LENGTH = "data-du-length";
export const VALUE = "data-du-value";

interface Bit {
  node: ChildNode;
  length: number;
  text: string;
}

function* bitsOf(leaf: Node): Generator<Bit> {
  for (const node of leaf.childNodes) {
    if (node instanceof Text) yield { node, length: node.data.length, text: node.data };
    else if (node instanceof HTMLBRElement) yield { node, length: 1, text: "\n" };
    else if (node instanceof Element && !node.hasAttribute(SKIP)) {
      const text = node.hasAttribute(LENGTH) ? node.getAttribute(VALUE) ?? "" : undefined;
      if (text === undefined) yield* bitsOf(node);
      else yield { node, length: text.length, text };
    }
  }
}

export function leafElements(root: ParentNode): HTMLElement[] {
  return [...root.querySelectorAll<HTMLElement>(`[${LEAF}]`)];
}

export function leafText(leaf: Node): string {
  let text = "";
  for (const bit of bitsOf(leaf)) text += bit.text;
  return text;
}

/** 读页面上实际显示的文字，任何带 data-du-text 的内容都行，不限于本库渲染的。 */
export function indexElement(root: ParentNode): TextIndex {
  return indexLeaves(leafElements(root).map((leaf) => ({ id: leaf.getAttribute(LEAF) ?? "", text: leafText(leaf) })));
}

function offsetIn(leaf: HTMLElement, node: Node, offset: number): number {
  const reach = document.createRange();
  reach.setStart(leaf, 0);
  reach.setEnd(node, offset);
  let count = 0;
  for (const bit of bitsOf(leaf)) {
    if (bit.node === node) return count + (bit.node instanceof Text ? offset : 0);
    if (reach.comparePoint(bit.node, 0) > 0) break;
    count += bit.length;
  }
  return count;
}

/** 选区记成锚点。选区两头落在段落之间时，收到最近的文字上。 */
export function describeRange(root: HTMLElement, range: Range): TextAnchor | undefined {
  if (range.collapsed) return undefined;
  const leaves = leafElements(root);
  const index = indexLeaves(leaves.map((leaf) => ({ id: leaf.getAttribute(LEAF) ?? "", text: leafText(leaf) })));
  let from: number | undefined;
  let to = 0;
  for (let at = 0; at < leaves.length; at += 1) {
    const leaf = leaves[at];
    if (!range.intersectsNode(leaf)) continue;
    const start = leaf.contains(range.startContainer) ? offsetIn(leaf, range.startContainer, range.startOffset) : 0;
    const end = leaf.contains(range.endContainer) ? offsetIn(leaf, range.endContainer, range.endOffset) : index.leaves[at].text.length;
    if (end <= start) continue;
    from ??= index.starts[at] + start;
    to = index.starts[at] + end;
  }
  if (from === undefined) return undefined;
  // 首尾的空白不算选中
  while (from < to && /\s/u.test(index.text[from])) from += 1;
  while (to > from && /\s/u.test(index.text[to - 1])) to -= 1;
  return to > from ? anchorAt(index, from, to) : undefined;
}

export function leafElement(root: ParentNode, id: string): HTMLElement | null {
  return root.querySelector<HTMLElement>(`[${LEAF}="${CSS.escape(id)}"]`);
}

/** 一次要取很多段时先建好这张表，不用每段都去页面上找。 */
export function leafMap(root: ParentNode): Map<string, HTMLElement> {
  return new Map(leafElements(root).map((leaf) => [leaf.getAttribute(LEAF) ?? "", leaf]));
}

/** 一段文字在页面上的范围。 */
export function rangeOf(root: ParentNode | ReadonlyMap<string, HTMLElement>, spans: readonly TextSpan[]): Range | undefined {
  const first = spans[0];
  const last = spans[spans.length - 1];
  if (!first || !last) return undefined;
  const find = (id: string) => (root instanceof Map ? (root as ReadonlyMap<string, HTMLElement>).get(id) : leafElement(root as ParentNode, id));
  const head = find(first.block);
  const foot = first.block === last.block ? head : find(last.block);
  if (!head || !foot) return undefined;
  const range = document.createRange();
  const start = pointIn(head, first.start, false);
  const end = pointIn(foot, last.end, true);
  range.setStart(start.node, start.offset);
  range.setEnd(end.node, end.offset);
  return range;
}

function pointIn(leaf: HTMLElement, offset: number, closing: boolean): { node: Node; offset: number } {
  let count = 0;
  let last: { node: Node; offset: number } = { node: leaf, offset: 0 };
  for (const { node, length } of bitsOf(leaf)) {
    const inside = closing ? offset <= count + length : offset < count + length;
    if (node instanceof Text) {
      if (inside) return { node, offset: Math.max(0, offset - count) };
      last = { node, offset: length };
    } else {
      const parent = node.parentNode ?? leaf;
      const place = [...parent.childNodes].indexOf(node);
      if (inside) return { node: parent, offset: place + (closing && offset > count ? 1 : 0) };
      last = { node: parent, offset: place + 1 };
    }
    count += length;
  }
  return last;
}
