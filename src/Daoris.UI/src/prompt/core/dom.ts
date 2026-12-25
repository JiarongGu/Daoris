/*
  草稿与可编辑区之间的来回。
  结构只有一层：文字节点、<br>、标记的外壳。末尾的 <br> 永远只是撑开最后一行，不算内容，
  这正是浏览器对它的画法，所以浏览器自己添上的那一个也不会读成多余的换行。
*/
import { isToken, tidyDraft } from "./draft.ts";
import type { PromptDraft, PromptPart, PromptToken } from "../types.ts";

export interface TokenHost { key: string; host: HTMLElement; token: PromptToken }

const hosts = new WeakMap<Node, { key: string; token: PromptToken }>();
let count = 0;

export const tokenOf = (node: Node | null): PromptToken | undefined => node ? hosts.get(node)?.token : undefined;

/** 在不在标记里面。刚从页面上拿走的标记也算。 */
export function inToken(node: Node | null): boolean {
  for (let here = node; here; here = here.parentNode) if (hosts.has(here)) return true;
  return false;
}

function makeHost(token: PromptToken): HTMLElement {
  const host = document.createElement("span");
  host.contentEditable = "false";
  host.className = "du-prompt-token-host";
  host.dataset.token = token.kind;
  count += 1;
  hosts.set(host, { key: `t${count}`, token });
  return host;
}

type Wanted = { text: string } | { br: true } | { token: PromptToken };

function wantedNodes(draft: PromptDraft): Wanted[] {
  const out: Wanted[] = [];
  for (const part of draft) {
    if (isToken(part)) { out.push({ token: part }); continue; }
    part.split("\n").forEach((line, i) => {
      if (i > 0) out.push({ br: true });
      if (line) out.push({ text: line });
    });
  }
  const last = out.at(-1);
  // 空草稿、末尾换行、末尾标记之后都要有地方放光标。
  if (!last || !("text" in last)) out.push({ br: true });
  return out;
}

function fits(node: Node, want: Wanted): boolean {
  if ("br" in want) return node.nodeName === "BR";
  if ("text" in want) return node.nodeType === Node.TEXT_NODE && (node as Text).data === want.text;
  return tokenOf(node)?.id === want.token.id;
}

/** 把草稿画进去，只换真正不同的那一段。 */
export function paint(root: HTMLElement, draft: PromptDraft): void {
  const want = wantedNodes(draft);
  const have = [...root.childNodes];
  let head = 0;
  while (head < want.length && head < have.length && fits(have[head]!, want[head]!)) head += 1;
  let tail = 0;
  while (tail < want.length - head && tail < have.length - head && fits(have[have.length - 1 - tail]!, want[want.length - 1 - tail]!)) tail += 1;

  const spare = have.slice(head, have.length - tail);
  const until = have[have.length - tail] ?? null;
  const reuse = (token: PromptToken) => {
    const at = spare.findIndex(node => tokenOf(node)?.id === token.id);
    return at < 0 ? undefined : spare.splice(at, 1)[0] as HTMLElement;
  };
  const middle = want.slice(head, want.length - tail).map(item => {
    if ("br" in item) return document.createElement("br");
    if ("text" in item) return document.createTextNode(item.text);
    return reuse(item.token) ?? makeHost(item.token);
  });
  spare.forEach(node => (node as ChildNode).remove());
  middle.forEach(node => root.insertBefore(node, until));

  // 同一枚标记的字或状态可能变了。
  const tokens = draft.filter(isToken);
  let at = 0;
  root.childNodes.forEach(node => {
    const known = hosts.get(node);
    if (known) known.token = tokens[at++] ?? known.token;
  });
}

export function tokenHosts(root: HTMLElement): TokenHost[] {
  const out: TokenHost[] = [];
  root.childNodes.forEach(node => {
    const known = hosts.get(node);
    if (known) out.push({ key: known.key, host: node as HTMLElement, token: known.token });
  });
  return out;
}

/** 浏览器有没有弄出这里不认识的结构。 */
export function isPlain(root: HTMLElement): boolean {
  return [...root.childNodes].every(node => node.nodeType === Node.TEXT_NODE ? !(node as Text).data.includes("\n") : node.nodeName === "BR" || hosts.has(node));
}

export function read(root: HTMLElement): PromptDraft {
  const parts: PromptPart[] = [];
  const visit = (parent: Node) => {
    parent.childNodes.forEach(node => {
      const token = tokenOf(node);
      if (token) parts.push(token);
      else if (node.nodeType === Node.TEXT_NODE) parts.push((node as Text).data.replace(/\u200b/g, ""));
      else if (node.nodeName === "BR") { if (node !== root.lastChild) parts.push("\n"); }
      else {
        if (/^(DIV|P|LI)$/.test(node.nodeName) && parts.length) parts.push("\n");
        visit(node);
      }
    });
  };
  visit(root);
  return tidyDraft(parts);
}

function sizeOf(root: Node, node: Node): number {
  if (hosts.has(node)) return 1;
  if (node.nodeType === Node.TEXT_NODE) return (node as Text).data.length;
  if (node.nodeName === "BR") return node === root.lastChild ? 0 : 1;
  let total = 0;
  node.childNodes.forEach(child => { total += sizeOf(root, child); });
  return total;
}

/** 页面里的一点落在草稿的第几位。 */
export function positionOf(root: HTMLElement, node: Node, offset: number): number {
  let total = 0;
  let here: Node = node;
  if (node === root || (node.nodeType !== Node.TEXT_NODE && !hosts.has(node))) {
    const children = node.childNodes;
    for (let i = 0; i < offset && i < children.length; i += 1) total += sizeOf(root, children[i]!);
  } else if (node.nodeType === Node.TEXT_NODE) total = offset;
  while (here !== root) {
    // 落在标记里面，就算在它后面。
    if (hosts.has(here)) total = 1;
    let before = here.previousSibling;
    while (before) { total += sizeOf(root, before); before = before.previousSibling; }
    if (!here.parentNode) return total;
    here = here.parentNode;
  }
  return total;
}

export function locate(root: HTMLElement, position: number): { node: Node; offset: number } {
  let left = Math.max(0, position);
  const children = root.childNodes;
  for (let i = 0; i < children.length; i += 1) {
    const node = children[i]!;
    const size = sizeOf(root, node);
    if (node.nodeType === Node.TEXT_NODE) {
      if (left <= size) return { node, offset: left };
    } else if (left === 0) return { node: root, offset: i };
    left -= size;
  }
  return { node: root, offset: root.lastChild?.nodeName === "BR" ? children.length - 1 : children.length };
}

export interface Range2 { start: number; end: number }

export function readSelection(root: HTMLElement): Range2 | undefined {
  const selection = root.ownerDocument.getSelection();
  if (!selection || selection.rangeCount === 0) return undefined;
  const range = selection.getRangeAt(0);
  if (!root.contains(range.startContainer) || !root.contains(range.endContainer)) return undefined;
  const start = positionOf(root, range.startContainer, range.startOffset);
  return { start, end: range.collapsed ? start : Math.max(start, positionOf(root, range.endContainer, range.endOffset)) };
}

export function writeSelection(root: HTMLElement, start: number, end = start): void {
  const selection = root.ownerDocument.getSelection();
  if (!selection) return;
  const from = locate(root, start), to = end === start ? from : locate(root, end);
  selection.setBaseAndExtent(from.node, from.offset, to.node, to.offset);
}

export function rangeOf(root: HTMLElement, range: StaticRange): Range2 {
  return { start: positionOf(root, range.startContainer, range.startOffset), end: positionOf(root, range.endContainer, range.endOffset) };
}

/** 光标在屏幕上的位置。空行没有方框，用所在行的 <br> 代替。 */
export function caretBox(root: HTMLElement): DOMRect | undefined {
  const selection = root.ownerDocument.getSelection();
  if (!selection || selection.rangeCount === 0 || !root.contains(selection.focusNode)) return undefined;
  const range = selection.getRangeAt(0).cloneRange();
  range.collapse(false);
  const box = range.getClientRects()[0];
  if (box) return box;
  const node = range.startContainer === root ? root.childNodes[range.startOffset] ?? root.lastChild : range.startContainer;
  return node instanceof Element ? node.getBoundingClientRect() : undefined;
}

/** 光标落在滚动区外时滚到看得见。 */
export function showCaret(root: HTMLElement): void {
  const box = caretBox(root);
  if (!box) return;
  const view = root.getBoundingClientRect();
  if (box.bottom > view.bottom - 4) root.scrollTop += box.bottom - view.bottom + 8;
  else if (box.top < view.top + 4) root.scrollTop -= view.top - box.top + 8;
}

/** 光标上面、下面还有没有行。决定方向键是移动还是翻历史。 */
export function atEdge(root: HTMLElement, side: "top" | "bottom"): boolean {
  const box = caretBox(root);
  if (!box) return true;
  const view = root.getBoundingClientRect();
  const look = getComputedStyle(root);
  const line = parseFloat(look.lineHeight) || 22;
  return side === "top"
    ? root.scrollTop < 2 && box.top - view.top - parseFloat(look.paddingTop) < line * 0.8
    : root.scrollTop + root.clientHeight > root.scrollHeight - 2 && view.bottom - parseFloat(look.paddingBottom) - box.bottom < line * 0.8;
}
