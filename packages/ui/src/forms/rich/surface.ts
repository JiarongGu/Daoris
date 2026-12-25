import { atom, isMention, isVoid, lengthOf, numbersOf, plainOf } from "./model.ts";
import type { Block, Doc, Piece, Point, Span } from "./model.ts";

/**
 * 文档与页面之间的一层：把段落画成元素，把浏览器的选区读成“第几段第几个字”，再写回去。
 * 可编辑区里的元素由它自己管理，不交给 React：输入法会直接改这里的内容，两边都来管就会互相踩。
 */
const gap = "\u200b";

export interface SurfaceWords {
  heading1: string;
  heading2: string;
  heading3: string;
  markDone: string;
  markUndone: string;
  codeLanguage: string;
  plainText: string;
}

export interface SurfaceOptions {
  words: SurfaceWords;
  placeholder: string;
  readOnly: boolean;
  /** 选中的分隔线或图片 */
  held: number | null;
  onToggle: (block: number) => void;
  onLanguage: (block: number, anchor: HTMLElement) => void;
}

interface Drawn {
  block: Block;
  text: HTMLElement | null;
  mark?: HTMLButtonElement;
  language?: HTMLButtonElement;
}

const drawn = new WeakMap<Element, Drawn>();

const tagOf = (block: Block): string => {
  switch (block.type) {
    case "heading1": return "h1";
    case "heading2": return "h2";
    case "heading3": return "h3";
    case "quote": return "blockquote";
    case "code": return "pre";
    default: return "div";
  }
};

function drawPiece(piece: Piece): Node {
  if (isMention(piece)) {
    const node = document.createElement("span");
    node.className = "du-forms-mention";
    node.contentEditable = "false";
    node.dataset.atom = piece.mention.kind;
    node.dataset.id = piece.mention.id;
    node.textContent = `@${piece.mention.label}`;
    return node;
  }
  const { text, marks = [], link } = piece;
  if (!marks.length && !link) return document.createTextNode(text);
  const node = document.createElement(link ? "a" : marks.includes("code") ? "code" : "span");
  if (link) {
    node.setAttribute("href", link);
    node.setAttribute("rel", "noreferrer noopener");
    node.title = link;
  }
  node.className = ["du-forms-run", ...marks.map((mark) => `is-${mark}`), link ? "is-link" : ""].filter(Boolean).join(" ");
  node.textContent = text;
  return node;
}

function drawText(target: HTMLElement, block: Block): void {
  const nodes: Node[] = [];
  let touching = true;
  for (const piece of block.pieces) {
    const mention = isMention(piece);
    // 提及不可编辑，紧挨着它的地方要有一个看不见的字，光标才落得下
    if (mention && touching) nodes.push(document.createTextNode(gap));
    nodes.push(drawPiece(piece));
    touching = mention;
  }
  const text = plainOf(block);
  if (touching && text) nodes.push(document.createTextNode(gap));
  // 空段落和结尾的换行，都要有一个占位才有高度
  if (!text || text.endsWith("\n")) nodes.push(document.createElement("br"));
  target.replaceChildren(...nodes);
}

function build(block: Block): HTMLElement {
  const node = document.createElement(tagOf(block));
  node.className = "du-forms-block";
  node.dataset.block = block.id;
  node.dataset.type = block.type;
  const state: Drawn = { block, text: null };
  if (isVoid(block)) {
    node.contentEditable = "false";
    if (block.type === "divider") node.append(document.createElement("hr"));
    else {
      const image = document.createElement("img");
      image.src = block.src ?? "";
      image.alt = block.alt ?? "";
      image.draggable = false;
      image.onerror = () => {
        node.dataset.broken = block.alt || block.src || "";
      };
      node.append(image);
      if (block.alt) {
        const note = document.createElement("span");
        note.className = "du-forms-picture-note";
        note.textContent = block.alt;
        node.append(note);
      }
    }
  } else {
    const text = document.createElement(block.type === "code" ? "code" : "div");
    text.className = "du-forms-block-text";
    text.dataset.text = "";
    if (block.type === "code") text.setAttribute("spellcheck", "false");
    drawText(text, block);
    node.append(text);
    state.text = text;
    const button = (name: string) => {
      const made = document.createElement("button");
      made.type = "button";
      made.tabIndex = -1;
      made.contentEditable = "false";
      made.className = name;
      node.append(made);
      return made;
    };
    if (block.type === "todo") state.mark = button("du-foundation-check du-forms-todo");
    if (block.type === "code") state.language = button("du-forms-language");
  }
  drawn.set(node, state);
  return node;
}

/** 让页面与文档一致。段落对象没变的不碰。 */
export function paint(root: HTMLElement, doc: Doc, options: SurfaceOptions): void {
  const existing = new Map<string, HTMLElement>();
  for (const child of root.children) {
    const state = drawn.get(child);
    if (state) existing.set(state.block.id, child as HTMLElement);
  }
  const numbers = numbersOf(doc);
  const empty = doc.length === 1 && !lengthOf(doc[0]) && doc[0]!.type === "paragraph";
  let at: ChildNode | null = root.firstChild;
  doc.forEach((block, index) => {
    let node = existing.get(block.id);
    let state = node && drawn.get(node);
    const same = state && state.block.type === block.type && !(isVoid(block) && state.block !== block);
    if (!node || !state || !same) {
      node = build(block);
      state = drawn.get(node)!;
    } else {
      existing.delete(block.id);
      if (state.block !== block) {
        if (state.text && state.block.pieces !== block.pieces) drawText(state.text, block);
        state.block = block;
      }
    }
    if (at === node) at = node.nextSibling;
    else root.insertBefore(node, at);

    node.style.setProperty("--du-forms-indent", String(block.indent ?? 0));
    if (numbers[index] === null || numbers[index] === undefined) delete node.dataset.number;
    else node.dataset.number = `${numbers[index]}.`;
    node.classList.toggle("is-held", options.held === index);
    const hint = lengthOf(block) || isVoid(block) ? "" : block.type.startsWith("heading") ? options.words[block.type as "heading1"] : empty ? options.placeholder : "";
    if (hint) node.dataset.hint = hint;
    else delete node.dataset.hint;
    if (state.mark) {
      const done = Boolean(block.done);
      node.classList.toggle("is-done", done);
      state.mark.dataset.state = done ? "on" : "off";
      state.mark.setAttribute("aria-label", done ? options.words.markUndone : options.words.markDone);
      state.mark.setAttribute("aria-pressed", String(done));
      state.mark.disabled = options.readOnly;
      state.mark.onmousedown = (event) => event.preventDefault();
      state.mark.onclick = () => options.onToggle(index);
    }
    if (state.language) {
      const button = state.language;
      button.textContent = block.language || options.words.plainText;
      button.setAttribute("aria-label", `${options.words.codeLanguage}：${button.textContent}`);
      button.disabled = options.readOnly;
      button.onmousedown = (event) => event.preventDefault();
      button.onclick = () => options.onLanguage(index, button);
    }
  });
  // 剩下的是删掉的段落，和浏览器自己塞进来的东西
  while (at) {
    const next: ChildNode | null = at.nextSibling;
    at.remove();
    at = next;
  }
}

/** 输入法直接改过这一段：下次重画时整段重来。 */
export function spoil(root: HTMLElement, id: string): void {
  for (const child of root.children) if (drawn.get(child)?.block.id === id) drawn.delete(child);
}

const seen = (text: string): number => text.length - (text.split(gap).length - 1);

const isAtom = (node: Node): boolean => node instanceof HTMLElement && node.dataset.atom !== undefined;

/** 从段首数到 node 的 offset 处，一共几个字 */
function countTo(text: HTMLElement, node: Node, offset: number): number {
  let total = 0;
  let found = false;
  const walk = (now: Node): void => {
    if (found) return;
    if (isAtom(now)) {
      if (now === node || now.contains(node)) {
        found = true;
        if (offset > 0) total += 1;
      } else total += 1;
      return;
    }
    if (now.nodeType === Node.TEXT_NODE) {
      if (now === node) {
        total += seen((now as Text).data.slice(0, offset));
        found = true;
      } else total += seen((now as Text).data);
      return;
    }
    const children = now.childNodes;
    for (let at = 0; at < children.length; at += 1) {
      if (now === node && at === offset) {
        found = true;
        return;
      }
      walk(children[at]!);
      if (found) return;
    }
    if (now === node) found = true;
  };
  walk(text);
  return total;
}

export function readPoint(root: HTMLElement, node: Node, offset: number): Point | null {
  if (!root.contains(node)) return null;
  const blocks = root.children;
  if (node === root) {
    if (!blocks.length) return null;
    if (offset < blocks.length) return { block: offset, offset: 0 };
    return { block: blocks.length - 1, offset: Infinity };
  }
  let element: Node = node;
  while (element.parentNode !== root) element = element.parentNode!;
  const block = Array.prototype.indexOf.call(blocks, element) as number;
  const text = (element as HTMLElement).querySelector?.<HTMLElement>("[data-text]");
  if (!text) return { block: Math.max(0, block), offset: 0 };
  if (text.contains(node)) return { block, offset: countTo(text, node, offset) };
  if (node === element) return { block, offset: offset === 0 ? 0 : Infinity };
  return { block, offset: text.compareDocumentPosition(node) & Node.DOCUMENT_POSITION_PRECEDING ? 0 : Infinity };
}

export function readSpan(root: HTMLElement): Span | null {
  const selection = document.getSelection();
  if (!selection?.anchorNode || !selection.focusNode) return null;
  const anchor = readPoint(root, selection.anchorNode, selection.anchorOffset);
  const focus = readPoint(root, selection.focusNode, selection.focusOffset);
  return anchor && focus ? { anchor, focus } : null;
}

/** 某个位置在页面里是哪个节点的哪一处 */
function locate(root: HTMLElement, point: Point): [Node, number] | null {
  const block = root.children[point.block] as HTMLElement | undefined;
  if (!block) return null;
  const text = block.querySelector<HTMLElement>("[data-text]");
  if (!text) return [block, 0];
  let rest = point.offset;
  let last: [Node, number] = [text, 0];
  const walk = (node: Node): [Node, number] | null => {
    if (isAtom(node)) {
      rest -= 1;
      last = [node.parentNode!, Array.prototype.indexOf.call(node.parentNode!.childNodes, node) + 1];
      return null;
    }
    if (node.nodeType === Node.TEXT_NODE) {
      const { data } = node as Text;
      const length = seen(data);
      if (rest <= length && rest >= 0) {
        let at = 0;
        for (let count = 0; at < data.length && (count < rest || data[at] === gap); at += 1) if (data[at] !== gap) count += 1;
        return [node, at];
      }
      rest -= length;
      last = [node, data.length];
      return null;
    }
    for (const child of node.childNodes) {
      const found = walk(child);
      if (found) return found;
    }
    return null;
  };
  return walk(text) ?? last;
}

export function writeSpan(root: HTMLElement, span: Span): void {
  const selection = document.getSelection();
  const anchor = locate(root, span.anchor);
  const focus = locate(root, span.focus);
  if (!selection || !anchor || !focus) return;
  if (selection.anchorNode === anchor[0] && selection.anchorOffset === anchor[1] && selection.focusNode === focus[0] && selection.focusOffset === focus[1]) return;
  selection.setBaseAndExtent(anchor[0], anchor[1], focus[0], focus[1]);
}

export function rangeOf(root: HTMLElement, from: Point, to: Point): Range | null {
  const start = locate(root, from);
  const end = locate(root, to);
  if (!start || !end) return null;
  const range = document.createRange();
  range.setStart(start[0], start[1]);
  range.setEnd(end[0], end[1]);
  return range;
}

/** 选区或光标在屏幕上的位置 */
export function rectOf(root: HTMLElement, from: Point, to: Point = from): DOMRect | null {
  const range = rangeOf(root, from, to);
  if (!range) return null;
  const rects = [...range.getClientRects()].filter((rect) => rect.height > 0);
  if (rects.length) {
    const left = Math.min(...rects.map((rect) => rect.left));
    const top = Math.min(...rects.map((rect) => rect.top));
    return new DOMRect(left, top, Math.max(...rects.map((rect) => rect.right)) - left, Math.max(...rects.map((rect) => rect.bottom)) - top);
  }
  // 空段落量不出光标，用这一段的左上角
  const text = root.children[from.block]?.querySelector<HTMLElement>("[data-text]") ?? (root.children[from.block] as HTMLElement | undefined);
  if (!text) return null;
  const area = text.getBoundingClientRect();
  const line = parseFloat(getComputedStyle(text).lineHeight) || 20;
  return new DOMRect(area.left, area.top, 0, Math.min(area.height, line));
}

/** 这一段现在写着什么（输入法刚改过，文档还不知道） */
export function readText(root: HTMLElement, block: number): string {
  const text = root.children[block]?.querySelector<HTMLElement>("[data-text]");
  if (!text) return "";
  let out = "";
  const walk = (node: Node): void => {
    if (isAtom(node)) out += atom;
    else if (node.nodeType === Node.TEXT_NODE) out += (node as Text).data;
    else node.childNodes.forEach(walk);
  };
  walk(text);
  return out.split(gap).join("").replace(/\u00a0/g, " ");
}

/** 光标是不是在这一段的第一行（或最后一行） */
export function atEdge(root: HTMLElement, point: Point, way: "up" | "down"): boolean {
  const text = root.children[point.block]?.querySelector<HTMLElement>("[data-text]");
  const here = rectOf(root, point);
  if (!text || !here) return true;
  const area = text.getBoundingClientRect();
  const { paddingTop, paddingBottom } = getComputedStyle(text);
  const gap = way === "up" ? here.top - area.top - parseFloat(paddingTop) : area.bottom - parseFloat(paddingBottom) - here.bottom;
  return gap < here.height * 0.8;
}

export function pointFrom(root: HTMLElement, x: number, y: number): Point | null {
  const doc = document as Document & { caretPositionFromPoint?: (x: number, y: number) => { offsetNode: Node; offset: number } | null };
  const position = doc.caretPositionFromPoint?.(x, y);
  if (position) return readPoint(root, position.offsetNode, position.offset);
  const range = document.caretRangeFromPoint?.(x, y);
  return range ? readPoint(root, range.startContainer, range.startOffset) : null;
}
