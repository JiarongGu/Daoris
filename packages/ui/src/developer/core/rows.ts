/** 把一份文件变更排成要画的行：变更块的标题、代码行、评论、正在写的评论。纯函数，不碰界面。 */
import { highlightLines, type Token } from "./highlight.ts";
import { pairHunk, type DiffLine, type DiffSide, type FileChange, type Hunk } from "./diff.ts";
import type { DiffAnchor, ReviewThread } from "./review.ts";

export type DiffMode = "unified" | "split";

/** 每个空隙已展开的行数：`top` 贴着上一块往下，`bottom` 贴着下一块往上。 */
export type Expansions = Readonly<Record<number, { top: number; bottom: number } | undefined>>;

export type DiffRow =
  | {
    kind: "bar"; key: string; gap: number; hidden: number; hunk?: Hunk;
    /** 隐藏的行能不能展开；没有全文时不能。 */
    known: boolean;
    /** 能从哪一侧展开。 */
    up: boolean; down: boolean;
    /** 藏在里面的评论条数。 */
    comments: number;
  }
  | { kind: "line"; key: string; hunk?: Hunk; line: DiffLine; change: number }
  | { kind: "pair"; key: string; hunk?: Hunk; left?: DiffLine; right?: DiffLine; change: number }
  | { kind: "threads"; key: string; side: DiffSide; threads: ReviewThread[] }
  | { kind: "draft"; key: string; side: DiffSide; anchor: DiffAnchor };

export interface DiffRows {
  rows: DiffRow[];
  at: ReadonlyMap<string, number>;
  /** 每一处连续改动从第几行开始。 */
  changes: number[];
  /** 锚点已不在这份变更里的评论。 */
  stray: ReviewThread[];
}

const beforeOld = (hunk: Hunk) => hunk.oldCount ? hunk.oldStart - 1 : hunk.oldStart;
const beforeNew = (hunk: Hunk) => hunk.newCount ? hunk.newStart - 1 : hunk.newStart;

export function lineKey(line: DiffLine): string {
  return line.newLine !== undefined ? `n${line.newLine}` : `o${line.oldLine}`;
}

export function anchorKey(anchor: DiffAnchor): string {
  return `${anchor.side}:${anchor.startLine ?? anchor.line}-${anchor.line}`;
}

export interface RowOptions {
  mode: DiffMode;
  expansions: Expansions;
  threads: readonly ReviewThread[];
  drafts: readonly DiffAnchor[];
  /** 每个变更块都要一条标题，因为上面有操作。 */
  bars: boolean;
}

export function buildRows(file: FileChange, options: RowOptions): DiffRows {
  const { mode, expansions, threads, drafts, bars } = options;
  const rows: DiffRow[] = [];
  const changes: number[] = [];
  const after = file.after;
  let changing = false;

  const threadsAt = new Map<string, ReviewThread[]>();
  for (const thread of threads) {
    const key = `${thread.anchor.side}${thread.anchor.line}`;
    const list = threadsAt.get(key);
    if (list) list.push(thread);
    else threadsAt.set(key, [thread]);
  }
  const draftsAt = new Map<string, DiffAnchor[]>();
  for (const anchor of drafts) {
    const key = `${anchor.side}${anchor.line}`;
    draftsAt.set(key, [...(draftsAt.get(key) ?? []), anchor]);
  }
  const placed = new Set<string>();

  const attach = (side: DiffSide, line: number | undefined) => {
    if (line === undefined) return;
    const key = `${side}${line}`;
    if (placed.has(key)) return;
    placed.add(key);
    const here = threadsAt.get(key);
    if (here) rows.push({ kind: "threads", key: `t${key}`, side, threads: here });
    for (const anchor of draftsAt.get(key) ?? []) rows.push({ kind: "draft", key: `d${anchorKey(anchor)}`, side, anchor });
  };
  const mark = (changed: boolean) => {
    if (changed && !changing) changes.push(rows.length);
    changing = changed;
    return changed ? changes.length - 1 : -1;
  };
  const put = (line: DiffLine, hunk?: Hunk) => {
    const change = mark(line.kind !== "context");
    if (mode === "split") rows.push({ kind: "pair", key: lineKey(line), hunk, left: line, right: line, change });
    else rows.push({ kind: "line", key: lineKey(line), hunk, line, change });
    attach("old", line.oldLine);
    attach("new", line.newLine);
  };

  const gapAt = (gap: number, hunk: Hunk | undefined, oldFrom: number, newFrom: number, count: number) => {
    const known = !!after;
    const opened = expansions[gap] ?? { top: 0, bottom: 0 };
    const top = known ? Math.min(opened.top, count) : 0;
    const bottom = known ? Math.min(opened.bottom, count - top) : 0;
    const context = (offset: number) => put({
      kind: "context", text: after![newFrom + offset] ?? "", oldLine: oldFrom + offset + 1, newLine: newFrom + offset + 1,
    }, undefined);
    for (let offset = 0; offset < top; offset++) context(offset);
    const hidden = count - top - bottom;
    // 没写行号的两块之间隔着多少不知道，也不能让它们看着像连在一起。
    if (hidden > 0 || (hunk && (bars || (hunk.unnumbered && (gap > 0 || hunk.heading))))) {
      let comments = 0;
      for (const [key, list] of threadsAt) {
        const line = Number(key.slice(3));
        const from = (key.startsWith("old") ? oldFrom : newFrom) + top;
        if (line > from && line <= from + hidden) comments += list.length;
      }
      rows.push({
        kind: "bar", key: `g${gap}`, gap, hidden, hunk, known, comments,
        up: known && hidden > 0 && !!hunk, down: known && hidden > 0 && gap > 0,
      });
      changing = false;
    }
    for (let offset = count - bottom; offset < count; offset++) context(offset);
  };

  let oldAt = 0;
  let newAt = 0;
  file.hunks.forEach((hunk, index) => {
    gapAt(index, hunk, oldAt, newAt, Math.max(0, beforeNew(hunk) - newAt));
    if (mode === "split") {
      for (const pair of pairHunk(hunk)) {
        if (pair.context) { put(pair.context, hunk); continue; }
        const change = mark(true);
        rows.push({ kind: "pair", key: lineKey((pair.add ?? pair.del)!), hunk, left: pair.del, right: pair.add, change });
        attach("old", pair.del?.oldLine);
        attach("new", pair.add?.newLine);
      }
    } else for (const line of hunk.lines) put(line, hunk);
    oldAt = beforeOld(hunk) + hunk.oldCount;
    newAt = beforeNew(hunk) + hunk.newCount;
  });
  if (after && file.hunks.length) gapAt(file.hunks.length, undefined, oldAt, newAt, Math.max(0, after.length - newAt));

  const at = new Map<string, number>();
  rows.forEach((row, index) => at.set(row.key, index));
  const inside = (thread: ReviewThread) => rows.some((row) => row.kind === "bar" && row.comments > 0 && hides(file, row, thread, expansions));
  const stray = threads.filter((thread) => !placed.has(`${thread.anchor.side}${thread.anchor.line}`) && !inside(thread));
  return { rows, at, changes, stray };
}

export interface ChangePlace { file: string; side: DiffSide; line: number }

/** 几份文件连着排时，每处改动在全部行里的位置，给滚动条旁的标尺用。展开的上下文和评论不算在内。 */
export function overviewOf(files: readonly FileChange[], mode: DiffMode): {
  count: number; marks: { row: number; tone: "added" | "removed" | "changed" }[]; placeAt: (row: number) => ChangePlace | undefined;
} {
  const marks: { row: number; tone: "added" | "removed" | "changed" }[] = [];
  const places = new Map<number, ChangePlace>();
  let count = 0;
  for (const file of files) {
    const { rows, changes } = buildRows(file, { mode, expansions: {}, threads: [], drafts: [], bars: false });
    changes.forEach((start, change) => {
      let end = start;
      let added = false;
      let removed = false;
      for (let row = rows[end]; row && (row.kind === "line" || row.kind === "pair") && row.change === change; row = rows[++end]) {
        const lines = row.kind === "line" ? [row.line] : [row.left, row.right];
        for (const line of lines) if (line) { added ||= line.kind === "add"; removed ||= line.kind === "del"; }
        const first = lines.find(Boolean)!;
        places.set(count + end, first.newLine !== undefined ? { file: file.id, side: "new", line: first.newLine } : { file: file.id, side: "old", line: first.oldLine! });
      }
      const tone = added && removed ? "changed" : added ? "added" : "removed";
      for (let row = start; row < end; row++) marks.push({ row: count + row, tone });
    });
    count += rows.length;
  }
  return { count, marks, placeAt: (row) => places.get(row) };
}

/** 一条空隙里（展开之前）的行号范围，不含首行。 */
export function gapRange(file: FileChange, gap: number): { old: number; new: number; count: number } {
  const previous = file.hunks[gap - 1];
  const next = file.hunks[gap];
  const oldFrom = previous ? beforeOld(previous) + previous.oldCount : 0;
  const newFrom = previous ? beforeNew(previous) + previous.newCount : 0;
  const end = next ? beforeNew(next) : file.after?.length ?? newFrom;
  return { old: oldFrom, new: newFrom, count: Math.max(0, end - newFrom) };
}

function hides(file: FileChange, row: Extract<DiffRow, { kind: "bar" }>, thread: ReviewThread, expansions: Expansions): boolean {
  const range = gapRange(file, row.gap);
  const from = (thread.anchor.side === "old" ? range.old : range.new) + Math.min(expansions[row.gap]?.top ?? 0, range.count);
  return thread.anchor.line > from && thread.anchor.line <= from + row.hidden;
}

/** 某一行藏在哪个空隙里；看得见或不在文件里时返回 -1。 */
export function gapOf(file: FileChange, anchor: DiffAnchor): number {
  for (let gap = 0; gap <= file.hunks.length; gap++) {
    const range = gapRange(file, gap);
    const from = anchor.side === "old" ? range.old : range.new;
    if (anchor.line > from && anchor.line <= from + range.count) return gap;
  }
  return -1;
}

const cache = new WeakMap<Hunk, { language: string; tokens: Map<DiffLine, readonly Token[]> }>();

/** 没有全文时，按变更块各自高亮：两侧分开算，免得删掉的引号影响新增的行。 */
export function hunkTokens(hunk: Hunk, language: string): ReadonlyMap<DiffLine, readonly Token[]> {
  const known = cache.get(hunk);
  if (known?.language === language) return known.tokens;
  const tokens = new Map<DiffLine, readonly Token[]>();
  for (const drop of ["add", "del"] as const) {
    const lines = hunk.lines.filter((line) => line.kind !== drop);
    const result = highlightLines(lines.map((line) => line.text), language);
    lines.forEach((line, index) => tokens.set(line, result[index]));
  }
  cache.set(hunk, { language, tokens });
  return tokens;
}
