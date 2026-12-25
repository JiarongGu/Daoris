/*
  阅读界面自己要的几样：目录、字数、引用资料，以及改字和勾待办。

  文档的结构、Markdown 的读写和“叶子”的算法都在 @daoris/documents，网页、桌面和存成 Word 用的是同一份。
*/

import { contentOf, leavesOf, mapLeaves, mapSame, mentionText, plainText, type Block, type DocumentContent, type Inline } from "@daoris/documents";

/** 一份被引用的资料。 */
export interface Source {
  id: string;
  title: string;
  href?: string;
  /** 站点、刊物或文件夹，显示在标题旁。 */
  origin?: string;
  authors?: string[];
  date?: string;
  /** 被引用的那段话。 */
  excerpt?: string;
  icon?: string;
}

export interface OutlineItem {
  id: string;
  text: string;
  level: number;
  children: OutlineItem[];
}

/* ---------- 目录与统计 ---------- */

/** 标题排成树。跳级的标题挂在最近的上一级下面。 */
export function outlineOf(content: DocumentContent | readonly Block[], deepest = 4): OutlineItem[] {
  const top: OutlineItem[] = [];
  const open: OutlineItem[] = [];
  for (const block of contentOf(content).blocks) {
    if (block.type !== "heading" || block.level > deepest) continue;
    const text = plainText(block.children).trim();
    if (!text) continue;
    const item: OutlineItem = { id: block.id, text, level: block.level, children: [] };
    while (open.length > 0 && open[open.length - 1].level >= block.level) open.pop();
    (open.length > 0 ? open[open.length - 1].children : top).push(item);
    open.push(item);
  }
  return top;
}

export function flattenOutline(items: readonly OutlineItem[]): OutlineItem[] {
  return items.flatMap((item) => [item, ...flattenOutline(item.children)]);
}

export interface DocumentStats {
  /** 汉字、假名、谚文按字算，其余按词算。 */
  words: number;
  characters: number;
  /** 按每分钟 400 字、代码减半估出的分钟数，至少一分钟。 */
  minutes: number;
  images: number;
  tables: number;
  codeBlocks: number;
}

const ideograph = /[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}\p{Script=Hangul}]/gu;
const latinWord = /[\p{L}\p{N}]+(?:['’._-][\p{L}\p{N}]+)*/gu;

export function countWords(text: string): number {
  const ideographs = text.match(ideograph)?.length ?? 0;
  return ideographs + (text.replace(ideograph, " ").match(latinWord)?.length ?? 0);
}

export function statsOf(content: DocumentContent | readonly Block[]): DocumentStats {
  const stats: DocumentStats = { words: 0, characters: 0, minutes: 0, images: 0, tables: 0, codeBlocks: 0 };
  let codeWords = 0;
  const walk = (blocks: readonly Block[]) => {
    for (const block of blocks) {
      if (block.type === "figure") stats.images += 1;
      else if (block.type === "table" || block.type === "grid") {
        stats.tables += 1;
        if (block.type === "grid") block.rows.forEach((row) => row.forEach((cell) => walk(cell.children)));
      }
      else if (block.type === "code") { stats.codeBlocks += 1; codeWords += countWords(block.text); }
      else if (block.type === "list") block.items.forEach((item) => walk(item.children));
      else if ("children" in block && block.type !== "heading" && block.type !== "paragraph") walk(block.children);
    }
  };
  walk(contentOf(content).blocks);
  for (const leaf of leavesOf(content)) {
    stats.words += countWords(leaf.text);
    stats.characters += leaf.text.replace(/\s/gu, "").length;
  }
  stats.minutes = stats.words === 0 ? 0 : Math.max(1, Math.round((stats.words + codeWords) / 400));
  return stats;
}

/* ---------- 改字 ---------- */

/** 新旧两份里相同的部分沿用旧的对象。文字每长一点，只有变了的块会重画。 */
export function reuse<T>(before: unknown, after: T): T {
  if (before === after || typeof before !== "object" || typeof after !== "object" || before === null || after === null) return after;
  if (Array.isArray(before) !== Array.isArray(after)) return after;
  const old = before as Record<string, unknown>;
  const fresh = after as Record<string, unknown>;
  const keys = Object.keys(fresh);
  let same = keys.length === Object.keys(old).length;
  const merged: Record<string, unknown> = Array.isArray(after) ? ([] as unknown as Record<string, unknown>) : {};
  for (const key of keys) {
    merged[key] = reuse(old[key], fresh[key]);
    if (merged[key] !== old[key] || !(key in old)) same = false;
  }
  return (same ? before : merged) as T;
}

/**
 * 在一串行内内容里，把 [start, end) 换成 insert。
 * 新字跟随被换掉的第一个字的样式；纯插入时跟随前一个字。
 */
export function replaceInline(inlines: readonly Inline[], start: number, end: number, insert: string): Inline[] {
  let placed = insert === "";
  let at = 0;
  // 前面紧挨着的不是文字：这时落在开头的插入归这一段，否则归前一段
  let fresh = true;
  const cut = (text: string): string => {
    const from = at;
    const to = at + text.length;
    at = to;
    const first = fresh;
    fresh = false;
    if (end < from || start > to) return text;
    const holds = !placed && (start === end ? start > from || first : start < to);
    if (start === end && !holds) return text;
    const head = text.slice(0, Math.max(0, start - from));
    const tail = text.slice(Math.max(0, Math.min(text.length, end - from)));
    if (holds) placed = true;
    return head + (holds ? insert : "") + tail;
  };
  const walk = (nodes: readonly Inline[]): Inline[] => {
    const next: Inline[] = [];
    const before = () => {
      if (placed || start !== end || start !== at) return;
      placed = true;
      next.push({ type: "text", text: insert });
    };
    for (const node of nodes) {
      switch (node.type) {
        case "text": case "code": case "key": case "math": {
          const text = cut(node.text);
          if (text) next.push({ ...node, text });
          break;
        }
        case "break": {
          before();
          const from = at;
          at += 1;
          fresh = true;
          if (!(start <= from && end > from)) next.push(node);
          else if (!placed) { placed = true; next.push({ type: "text", text: insert }); }
          break;
        }
        case "mention": {
          before();
          fresh = true;
          const from = at;
          const text = mentionText(node.label);
          at += text.length;
          if (end <= from || start >= at) next.push(node);
          else {
            at = from;
            const rest = cut(text);
            if (rest) next.push({ type: "text", text: rest });
          }
          break;
        }
        case "image": case "footnote": case "citation": next.push(node); break;
        case "label": { before(); at += plainText([node]).length; fresh = true; next.push(node); break; }
        default: {
          const children = walk(node.children);
          if (children.length > 0) next.push({ ...node, children });
        }
      }
    }
    return next;
  };
  const result = walk(inlines);
  if (!placed) result.push({ type: "text", text: insert });
  return result;
}

/** 正文引过的脚注和资料，各按第一次出现的先后排。 */
export function referencesOf(blocks: readonly Block[]): { notes: string[]; sources: string[] } {
  const notes = new Set<string>();
  const sources = new Set<string>();
  const visit = (inlines: readonly Inline[]) => {
    for (const inline of inlines) {
      if (inline.type === "footnote") notes.add(inline.id);
      else if (inline.type === "citation") inline.ids.forEach((id) => sources.add(id));
      else if ("children" in inline) visit(inline.children);
    }
  };
  mapLeaves(blocks, (_, inlines) => { visit(inlines); return inlines; });
  return { notes: [...notes], sources: [...sources] };
}

/** 勾上或取消一项待办，其余不动。 */
export function setTask(content: DocumentContent, itemId: string, checked: boolean): DocumentContent {
  const walk = (blocks: Block[]): Block[] => mapSame(blocks, (block) => {
    if (block.type === "list") {
      const items = mapSame(block.items, (item) => {
        if (item.id === itemId) return { ...item, checked };
        const children = walk(item.children);
        return children === item.children ? item : { ...item, children };
      });
      return items === block.items ? block : { ...block, items };
    }
    if (block.type === "quote" || block.type === "callout" || block.type === "toggle") {
      const children = walk(block.children);
      return children === block.children ? block : { ...block, children };
    }
    if (block.type === "grid") {
      const rows = mapSame(block.rows, (row) => mapSame(row, (cell) => {
        const children = walk(cell.children);
        return children === cell.children ? cell : { ...cell, children };
      }));
      return rows === block.rows ? block : { ...block, rows };
    }
    return block;
  });
  return { ...content, blocks: walk(content.blocks) };
}
