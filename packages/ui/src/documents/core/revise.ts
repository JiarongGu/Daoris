/*
  修改建议与版本对比。

  建议是“这一段换成这几个字”，锚点是空的就是插入，新字是空的就是删除。
  对比先对齐块，再在对上的块里逐词比，画的时候仍是一篇排好版的文章。
*/

import { alignSequences } from "../../foundation/sequence.ts";
import { contentOf, isContent, leafId, leavesOf, mapLeaves, plainText, type Block, type DocumentContent, type Inline } from "@daoris/documents";
import { replaceInline } from "./model.ts";
import { indexContent, resolveAnchor } from "./anchor.ts";
import type { TextAnchor, TextSpan } from "./anchor.ts";

export type RevisionState = "open" | "accepted" | "rejected";

export interface RevisionText {
  id: string;
  anchor: TextAnchor;
  /** 换成的字。空字符串是删除。 */
  insert: string;
  state?: RevisionState;
}

export type RevisionKind = "insert" | "delete" | "replace";

export function kindOfRevision(revision: Pick<RevisionText, "anchor" | "insert">): RevisionKind {
  return revision.anchor.quote === "" ? "insert" : revision.insert === "" ? "delete" : "replace";
}

export interface AppliedRevisions {
  content: DocumentContent;
  /** 找不到原文、或与前一条重叠而没有改上的。 */
  missed: string[];
}

/** 把建议改进文档。默认只改已接受的；要看“全部改完的样子”就传 () => true。 */
export function applyRevisions(value: DocumentContent | readonly Block[], revisions: readonly RevisionText[], when: (revision: RevisionText) => boolean = (revision) => revision.state === "accepted"): AppliedRevisions {
  const content = contentOf(value);
  const index = indexContent(content);
  const missed: string[] = [];
  const edits: { from: number; to: number; spans: TextSpan[]; insert: string }[] = [];
  for (const revision of revisions) {
    if (!when(revision)) continue;
    const found = resolveAnchor(index, revision.anchor);
    if (!found || edits.some((edit) => found.from < edit.to && found.to > edit.from)) missed.push(revision.id);
    else edits.push({ from: found.from, to: found.to, spans: found.spans, insert: revision.insert });
  }
  if (edits.length === 0) return { content, missed };

  // 同一片叶子从后往前改，前面的位置就不会动
  const byLeaf = new Map<string, { start: number; end: number; insert: string }[]>();
  for (const edit of edits.sort((a, b) => b.from - a.from || b.to - a.to)) {
    edit.spans.forEach((span, at) => {
      const list = byLeaf.get(span.block) ?? [];
      list.push({ start: span.start, end: span.end, insert: at === 0 ? edit.insert : "" });
      byLeaf.set(span.block, list);
    });
  }
  const inlines = (id: string, children: Inline[]) =>
    (byLeaf.get(id) ?? []).reduce((now, edit) => replaceInline(now, edit.start, edit.end, edit.insert), children);
  const text = (id: string, old: string) =>
    (byLeaf.get(id) ?? []).reduce((now, edit) => now.slice(0, edit.start) + edit.insert + now.slice(edit.end), old);
  return {
    content: {
      ...content,
      blocks: mapLeaves(content.blocks, inlines, text),
      footnotes: content.footnotes?.map((note) => ({ ...note, children: mapLeaves(note.children, inlines, text) })),
    },
    missed,
  };
}

/* ---------- 逐词比较 ---------- */

export interface TextChange {
  type: "same" | "added" | "removed";
  text: string;
}

let segmenter: Intl.Segmenter | undefined;

/** 汉语按词切，标点和空白各自成段。 */
export function wordsOf(text: string): string[] {
  segmenter ??= new Intl.Segmenter("zh-Hans", { granularity: "word" });
  return [...segmenter.segment(text)].map((part) => part.segment);
}

/** 两串东西一一对上的位置，按先后排。 */
export function align(before: readonly string[], after: readonly string[]): [number, number][] {
  const match = alignSequences(before, after, false);
  return before.flatMap((_, at): [number, number][] => (match[at] < 0 ? [] : [[at, match[at]]]));
}

export function compareText(before: string, after: string): TextChange[] {
  if (before === after) return before ? [{ type: "same", text: before }] : [];
  const old = wordsOf(before);
  const fresh = wordsOf(after);
  const changes: TextChange[] = [];
  const add = (type: TextChange["type"], text: string) => {
    if (!text) return;
    const last = changes[changes.length - 1];
    if (last?.type === type) last.text += text;
    else changes.push({ type, text });
  };
  let a = 0;
  let b = 0;
  for (const [left, right] of [...align(old, fresh), [old.length, fresh.length]]) {
    add("removed", old.slice(a, left).join(""));
    add("added", fresh.slice(b, right).join(""));
    if (left < old.length) add("same", old[left]);
    a = left + 1;
    b = right + 1;
  }
  return smooth(changes);
}

/** 两处改动只隔着一个标点或空白时并成一处，读起来才像一次修改。 */
function smooth(changes: TextChange[]): TextChange[] {
  const result: TextChange[] = [];
  let removed = "";
  let added = "";
  const flush = () => {
    if (removed) result.push({ type: "removed", text: removed });
    if (added) result.push({ type: "added", text: added });
    removed = "";
    added = "";
  };
  changes.forEach((change, at) => {
    if (change.type === "removed") removed += change.text;
    else if (change.type === "added") added += change.text;
    else if (removed && added && at < changes.length - 1 && /^[\s\p{P}]$/u.test(change.text)) { removed += change.text; added += change.text; }
    else { flush(); result.push(change); }
  });
  flush();
  return result;
}

/** 0 到 1，相同的字占多少。 */
export function similarity(before: string, after: string): number {
  if (before === after) return 1;
  const total = before.length + after.length;
  if (total === 0) return 1;
  const same = compareText(before, after).reduce((sum, change) => sum + (change.type === "same" ? change.text.replace(/[\s\p{P}]/gu, "").length : 0), 0);
  const letters = (before + after).replace(/[\s\p{P}]/gu, "").length;
  return letters === 0 ? 0 : (2 * same) / letters;
}

/* ---------- 逐块比较 ---------- */

/** 画在叶子上的改动。added、removed 是范围；gone 是只在旧版里的字，画在 start 处。 */
export type LeafChange =
  | { type: "added" | "removed"; start: number; end: number }
  | { type: "gone"; start: number; text: string };

export interface ComparedBlock {
  key: string;
  type: "same" | "added" | "removed" | "changed";
  before?: Block;
  after?: Block;
  /** 旧块上要标出的删除，按叶子。 */
  beforeChanges: Map<string, LeafChange[]>;
  /** 新块上要标出的新增，以及合并显示时夹在中间的旧字。 */
  afterChanges: Map<string, LeafChange[]>;
}

export interface Comparison {
  blocks: ComparedBlock[];
  added: number;
  removed: number;
  changed: number;
}

/** 列表按项拆开，增删一项时不必整张列表重来。 */
function explode(blocks: readonly Block[]): Block[] {
  return blocks.flatMap((block): Block[] => (block.type === "list" && block.items.length > 1
    ? block.items.map((item, at) => ({ ...block, id: `${block.id}#${at}`, start: (block.start ?? 1) + at, items: [item] }))
    : [block]));
}

function signature(block: Block): string {
  const shape = block.type === "heading" ? `h${block.level}` : block.type === "list" ? `${block.ordered ? "ol" : "ul"}${block.items[0]?.checked ?? ""}`
    : block.type === "callout" ? block.tone : block.type === "code" ? block.language ?? "" : block.type === "figure" ? block.src : block.type === "custom" ? block.name : "";
  return `${block.type}|${shape}|${leavesOf([block]).map((leaf) => leaf.text).join("\n")}`;
}

export function compareDocuments(before: DocumentContent | readonly Block[], after: DocumentContent | readonly Block[]): Comparison {
  const old = explode(isContent(before) ? before.blocks : before).map((block) => ({ block, sign: signature(block), text: leavesOf([block]).map((leaf) => leaf.text).join("\n") }));
  const fresh = explode(isContent(after) ? after.blocks : after).map((block) => ({ block, sign: signature(block), text: leavesOf([block]).map((leaf) => leaf.text).join("\n") }));
  const result: Comparison = { blocks: [], added: 0, removed: 0, changed: 0 };
  const push = (row: Omit<ComparedBlock, "key" | "beforeChanges" | "afterChanges"> & Partial<ComparedBlock>) => {
    result.blocks.push({ beforeChanges: new Map(), afterChanges: new Map(), key: `${row.before?.id ?? ""}>${row.after?.id ?? ""}`, ...row });
    if (row.type !== "same") result[row.type] += 1;
  };

  let a = 0;
  let b = 0;
  const pairs = align(old.map((entry) => entry.sign), fresh.map((entry) => entry.sign));
  for (const [left, right] of [...pairs, [old.length, fresh.length]]) {
    const gone = old.slice(a, left);
    const come = fresh.slice(b, right);
    // 中间没对上的一段里，长得像的两块算作改动，按先后配
    let next = 0;
    for (const entry of gone) {
      let best = -1;
      let score = 0.42;
      for (let at = next; at < Math.min(come.length, next + 12); at += 1) {
        if (come[at].block.type !== entry.block.type) continue;
        const value = similarity(entry.text, come[at].text);
        if (value > score) { best = at; score = value; }
      }
      const inner = best >= 0 ? compareLeaves(entry.block, come[best].block) : undefined;
      if (!inner) { push({ type: "removed", before: entry.block }); continue; }
      for (; next < best; next += 1) push({ type: "added", after: come[next].block });
      push({ type: "changed", before: entry.block, after: come[best].block, ...inner });
      next = best + 1;
    }
    for (; next < come.length; next += 1) push({ type: "added", after: come[next].block });
    if (left < old.length) push({ type: "same", before: old[left].block, after: fresh[right].block });
    a = left + 1;
    b = right + 1;
  }
  return result;
}

/** 叶子数目对得上才逐词比；对不上（比如表格加了一列）就整块算换掉。 */
function compareLeaves(before: Block, after: Block): Pick<ComparedBlock, "beforeChanges" | "afterChanges"> | undefined {
  const old = leavesOf([before]);
  const fresh = leavesOf([after]);
  if (old.length !== fresh.length) return undefined;
  const beforeChanges = new Map<string, LeafChange[]>();
  const afterChanges = new Map<string, LeafChange[]>();
  old.forEach((leaf, at) => {
    const other = fresh[at];
    if (leaf.text === other.text) return;
    let left = 0;
    let right = 0;
    const removed: LeafChange[] = [];
    const added: LeafChange[] = [];
    for (const change of compareText(leaf.text, other.text)) {
      if (change.type === "removed") {
        removed.push({ type: "removed", start: left, end: left + change.text.length });
        added.push({ type: "gone", start: right, text: change.text });
        left += change.text.length;
      } else if (change.type === "added") {
        added.push({ type: "added", start: right, end: right + change.text.length });
        right += change.text.length;
      } else {
        left += change.text.length;
        right += change.text.length;
      }
    }
    beforeChanges.set(leaf.id, removed);
    afterChanges.set(other.id, added);
  });
  return { beforeChanges, afterChanges };
}

/** 一块的标题或第一句，用在改动列表里。 */
export function blockLabel(block: Block, most = 40): string {
  const text = block.type === "toggle" ? plainText(block.summary)
    : block.type === "figure" ? block.alt || (block.caption ? plainText(block.caption) : "")
      : leavesOf([block]).find((leaf) => leaf.text.trim() && leaf.id !== leafId.caption(block))?.text ?? "";
  const line = text.trim().split("\n")[0];
  return line.length > most ? `${line.slice(0, most)}…` : line;
}
