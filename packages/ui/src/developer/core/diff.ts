/**
 * 变更的模型与比对。
 * 行比对与行内比对用同一套序列比对，单位分别是行和词。
 */
import { alignSequences } from "../../foundation/sequence.ts";
import { splitLines } from "./text.ts";

export { alignSequences };

export type ChangeStatus = "added" | "deleted" | "modified" | "renamed" | "copied" | "mode";
export type DiffSide = "old" | "new";

export interface DiffLine {
  readonly kind: "context" | "add" | "del";
  readonly text: string;
  /** 从 1 起；新增的行没有旧行号，删除的行没有新行号。 */
  readonly oldLine?: number;
  readonly newLine?: number;
  /** 文件末尾没有换行。 */
  readonly noNewline?: boolean;
}

export interface Hunk {
  readonly id: string;
  readonly oldStart: number;
  readonly oldCount: number;
  readonly newStart: number;
  readonly newCount: number;
  /** `@@` 后面的那段，一般是所在的函数。 */
  readonly heading?: string;
  /** 补丁没写行号。各行的编号只用来认行，不给人看。 */
  readonly unnumbered?: boolean;
  readonly lines: readonly DiffLine[];
}

export interface FileChange {
  readonly id: string;
  readonly path: string;
  readonly oldPath?: string;
  readonly status: ChangeStatus;
  readonly hunks: readonly Hunk[];
  readonly additions: number;
  readonly deletions: number;
  readonly binary?: boolean;
  readonly oldMode?: string;
  readonly newMode?: string;
  /** 改名时的相似度，0 到 100。 */
  readonly similarity?: number;
  /** 全文。有了它，变更块之间没显示的行可以展开。 */
  readonly before?: readonly string[];
  readonly after?: readonly string[];
}

/* ---------- 文件变更 ---------- */

export interface DiffOptions {
  path: string;
  oldPath?: string;
  /** 每一处变更前后各留几行，默认 3。 */
  context?: number;
  /** 比对时忽略行首行尾空白与连续空白的差别。 */
  ignoreWhitespace?: boolean;
}

/** 比较两份文本。`before` 为 null 是新文件，`after` 为 null 是删除。 */
export function diffText(before: string | null, after: string | null, options: DiffOptions): FileChange {
  const left = before === null || before === "" ? [] : splitLines(before);
  const right = after === null || after === "" ? [] : splitLines(after);
  const plain = (line: string) => line.trim().replace(/\s+/g, " ");
  const match = options.ignoreWhitespace
    ? alignSequences(left.map(plain), right.map(plain))
    : alignSequences(left, right);

  const all: DiffLine[] = [];
  let at = 0;
  for (let index = 0; index < left.length; index++) {
    const pair = match[index];
    if (pair < 0) {
      all.push({ kind: "del", text: left[index], oldLine: index + 1 });
      continue;
    }
    // 同一处的删除排在新增前面：先放完这一段的删除，再补新增。
    while (at < pair) { all.push({ kind: "add", text: right[at], newLine: at + 1 }); at++; }
    all.push({ kind: "context", text: right[at], oldLine: index + 1, newLine: at + 1 });
    at++;
  }
  while (at < right.length) { all.push({ kind: "add", text: right[at], newLine: at + 1 }); at++; }

  const hunks = groupHunks(all, options.context ?? 3, right);
  const renamed = options.oldPath !== undefined && options.oldPath !== options.path;
  return {
    id: options.path,
    path: options.path,
    oldPath: renamed ? options.oldPath : undefined,
    status: before === null ? "added" : after === null ? "deleted" : renamed ? "renamed" : "modified",
    hunks,
    ...countLines(hunks),
    before: left,
    after: right,
  };
}

export function countLines(hunks: readonly Hunk[]): { additions: number; deletions: number } {
  let additions = 0;
  let deletions = 0;
  for (const hunk of hunks) for (const line of hunk.lines) {
    if (line.kind === "add") additions++;
    else if (line.kind === "del") deletions++;
  }
  return { additions, deletions };
}

const HEADING = /^(?:[A-Za-z_$]|\.[\w-]).*[^;,]\s*$/;

function headingBefore(lines: readonly string[], line: number): string | undefined {
  for (let index = Math.min(line, lines.length) - 1; index >= 0 && index > line - 400; index--) {
    if (HEADING.test(lines[index]) && !/^(?:import|using|from|package|#include)\b/.test(lines[index])) {
      return lines[index].trim().replace(/\s*\{$/, "");
    }
  }
  return undefined;
}

function hunkOf(lines: readonly DiffLine[], oldBefore: number, newBefore: number, heading?: string): Hunk {
  let oldCount = 0;
  let newCount = 0;
  for (const line of lines) {
    if (line.kind !== "add") oldCount++;
    if (line.kind !== "del") newCount++;
  }
  // 一侧为空时，行号按惯例指向它前面那一行。
  const oldStart = oldCount ? oldBefore + 1 : oldBefore;
  const newStart = newCount ? newBefore + 1 : newBefore;
  return { id: `${oldStart},${oldCount}:${newStart},${newCount}`, oldStart, oldCount, newStart, newCount, heading, lines };
}

function groupHunks(all: readonly DiffLine[], context: number, after: readonly string[]): Hunk[] {
  const hunks: Hunk[] = [];
  let oldAt = 0;
  let newAt = 0;
  let index = 0;
  while (index < all.length) {
    if (all[index].kind === "context") { oldAt++; newAt++; index++; continue; }
    const start = Math.max(0, index - context);
    const lead = index - start;
    let end = index;
    let quiet = 0;
    while (end < all.length && quiet <= context * 2) {
      quiet = all[end].kind === "context" ? quiet + 1 : 0;
      end++;
    }
    end -= Math.max(0, quiet - context);
    // 前导行可能已属于上一块；上面的循环保证两块之间至少隔开一行。
    const lines = all.slice(start, end);
    hunks.push(hunkOf(lines, oldAt - lead, newAt - lead, headingBefore(after, newAt - lead)));
    for (; index < end; index++) {
      if (all[index].kind !== "add") oldAt++;
      if (all[index].kind !== "del") newAt++;
    }
  }
  return hunks;
}

/** 一共有几处连续的改动。 */
export function countChanges(file: FileChange): number {
  return file.hunks.reduce((sum, { lines }) => sum + lines.filter((line, at) => line.kind !== "context" && (lines[at - 1]?.kind ?? "context") === "context").length, 0);
}

/** 把一个变更块按其中的空隙拆小，便于分别取舍；拆不动时原样返回。 */
export function splitHunk(hunk: Hunk): Hunk[] {
  const runs: { from: number; to: number }[] = [];
  hunk.lines.forEach((line, index) => {
    if (line.kind === "context") return;
    const last = runs[runs.length - 1];
    if (last && last.to === index) last.to = index + 1;
    else runs.push({ from: index, to: index + 1 });
  });
  if (runs.length < 2) return [hunk];
  const result: Hunk[] = [];
  let oldAt = hunk.oldCount ? hunk.oldStart - 1 : hunk.oldStart;
  let newAt = hunk.newCount ? hunk.newStart - 1 : hunk.newStart;
  let from = 0;
  runs.forEach((run, index) => {
    // 中间的上下文归后一块，两块因此首尾相接、互不重叠。
    const to = index === runs.length - 1 ? hunk.lines.length : run.to;
    const lines = hunk.lines.slice(from, to);
    const part = hunkOf(lines, oldAt, newAt, hunk.heading);
    result.push(part);
    oldAt += part.oldCount;
    newAt += part.newCount;
    from = to;
  });
  return result;
}

export type HunkDecision = "accepted" | "rejected";

/** 按每一块的取舍拼出结果；没有取舍的块按 `otherwise` 处理。 */
export function applyDecisions(
  file: FileChange, decisions: Readonly<Record<string, HunkDecision | undefined>>, otherwise: HunkDecision = "accepted",
): string[] {
  const before = file.before ?? [];
  const result: string[] = [];
  let at = 0;
  for (const hunk of file.hunks) {
    const start = hunk.oldCount ? hunk.oldStart - 1 : hunk.oldStart;
    while (at < start) result.push(before[at++]);
    const drop = (decisions[hunk.id] ?? otherwise) === "accepted" ? "del" : "add";
    for (const line of hunk.lines) if (line.kind !== drop) result.push(line.text);
    at = start + hunk.oldCount;
  }
  while (at < before.length) result.push(before[at++]);
  return result;
}

/** 同一个文件先后改了两次，合起来差多少。不知道第一次之后的全文，或者第二次对不上它，就没有。 */
export function netChange(first: FileChange, then: FileChange): FileChange | undefined {
  const { before = [], after: between } = first;
  if (!between || then.status === "deleted") return undefined;
  const fits = then.hunks.every(({ oldStart, unnumbered, lines }) => !unnumbered && lines.filter(({ kind }) => kind !== "add").every(({ text }, at) => between[oldStart - 1 + at] === text));
  const after = then.after ?? (fits ? applyDecisions({ ...then, before: between }, {}) : undefined);
  return after && diffText(first.status === "added" ? null : before.join("\n"), after.join("\n"), { path: first.path });
}

/* ---------- 行内比对 ---------- */

export interface Span { readonly from: number; readonly to: number }

const WORD = /[\u3400-\u9fff\uf900-\ufaff]|[A-Za-z0-9_$\u00a1-\u02af]+|\s+|[^]/gu;

function pieces(text: string): string[] {
  return text.match(WORD) ?? [];
}

function changedSpans(parts: readonly string[], kept: (index: number) => boolean): Span[] {
  const spans: { from: number; to: number }[] = [];
  let at = 0;
  let blank = false;
  parts.forEach((part, index) => {
    const from = at;
    at += part.length;
    if (kept(index)) {
      // 两处改动只隔着空白时连成一处，少些碎块。
      blank = part.trim() === "";
      return;
    }
    const last = spans[spans.length - 1];
    if (last && (last.to === from || (blank && parts[index - 1] !== undefined && last.to === from - parts[index - 1].length))) {
      last.to = at;
    } else spans.push({ from, to: at });
    blank = false;
  });
  return spans;
}

/** 两行里各自变了的部分。改得面目全非时返回 null，整行底色就够了。 */
export function diffWords(before: string, after: string): { old: Span[]; new: Span[] } | null {
  if (before.length > 1500 || after.length > 1500) return null;
  const a = pieces(before);
  const b = pieces(after);
  const match = alignSequences(a, b);
  const taken = new Set<number>();
  let same = 0;
  for (let index = 0; index < a.length; index++) {
    if (match[index] < 0) continue;
    taken.add(match[index]);
    if (a[index].trim()) same += a[index].length;
  }
  const solid = Math.max(before.replace(/\s/g, "").length, after.replace(/\s/g, "").length);
  if (solid > 0 && same / solid < 0.3) return null;
  return { old: changedSpans(a, (index) => match[index] >= 0), new: changedSpans(b, (index) => taken.has(index)) };
}

/* ---------- 删除行与新增行配对 ---------- */

function likeness(a: ReadonlyMap<string, number>, b: ReadonlyMap<string, number>, total: number): number {
  let shared = 0;
  for (const [part, count] of a) shared += Math.min(count, b.get(part) ?? 0) * part.length;
  return total ? (2 * shared) / total : 1;
}

function bag(text: string): { parts: Map<string, number>; size: number } {
  const parts = new Map<string, number>();
  let size = 0;
  for (const part of pieces(text)) {
    if (!part.trim()) continue;
    parts.set(part, (parts.get(part) ?? 0) + 1);
    size += part.length;
  }
  return { parts, size };
}

export interface LinePair { del?: DiffLine; add?: DiffLine; /** 两行确实是同一行改来的。 */ alike: boolean }

/** 一段连续的删除与新增排成左右两列：先把像的对上，其余依次并排。 */
export function pairLines(dels: readonly DiffLine[], adds: readonly DiffLine[]): LinePair[] {
  const rows: LinePair[] = [];
  const fill = (dFrom: number, dTo: number, aFrom: number, aTo: number, alike: boolean) => {
    for (let step = 0; step < Math.max(dTo - dFrom, aTo - aFrom); step++) {
      const del = dFrom + step < dTo ? dels[dFrom + step] : undefined;
      const add = aFrom + step < aTo ? adds[aFrom + step] : undefined;
      rows.push({ del, add, alike: alike && !!del && !!add });
    }
  };
  const n = dels.length;
  const m = adds.length;
  if (!n || !m || n * m > 1600) {
    fill(0, n, 0, m, n * m > 1600);
    return rows;
  }
  const left = dels.map((line) => bag(line.text));
  const right = adds.map((line) => bag(line.text));
  const score = new Float64Array(n * m);
  const best = new Float64Array((n + 1) * (m + 1));
  const width = m + 1;
  for (let i = n - 1; i >= 0; i--) for (let j = m - 1; j >= 0; j--) {
    const value = likeness(left[i].parts, right[j].parts, left[i].size + right[j].size);
    score[i * m + j] = value;
    best[i * width + j] = Math.max(
      best[(i + 1) * width + j], best[i * width + j + 1],
      value >= 0.4 ? value + best[(i + 1) * width + j + 1] : 0,
    );
  }
  let i = 0;
  let j = 0;
  let dAt = 0;
  let aAt = 0;
  while (i < n && j < m) {
    const value = score[i * m + j];
    if (value >= 0.4 && best[i * width + j] === value + best[(i + 1) * width + j + 1]) {
      fill(dAt, i, aAt, j, false);
      rows.push({ del: dels[i], add: adds[j], alike: true });
      dAt = ++i;
      aAt = ++j;
    } else if (best[(i + 1) * width + j] >= best[i * width + j + 1]) i++;
    else j++;
  }
  fill(dAt, n, aAt, m, false);
  return rows;
}

/** 一个变更块的行，排成左右对照。上下文行两边相同。 */
export function pairHunk(hunk: Hunk): (LinePair & { context?: DiffLine })[] {
  const rows: (LinePair & { context?: DiffLine })[] = [];
  let index = 0;
  while (index < hunk.lines.length) {
    const line = hunk.lines[index];
    if (line.kind === "context") {
      rows.push({ context: line, alike: false });
      index++;
      continue;
    }
    const dels: DiffLine[] = [];
    const adds: DiffLine[] = [];
    while (index < hunk.lines.length && hunk.lines[index].kind !== "context") {
      const here = hunk.lines[index++];
      (here.kind === "del" ? dels : adds).push(here);
    }
    rows.push(...pairLines(dels, adds));
  }
  return rows;
}

const wordCache = new WeakMap<Hunk, Map<DiffLine, readonly Span[]>>();

/** 一个变更块里每行变了的词。整块一次算好，留在缓存里。 */
export function wordSpans(hunk: Hunk): ReadonlyMap<DiffLine, readonly Span[]> {
  let spans = wordCache.get(hunk);
  if (spans) return spans;
  spans = new Map();
  for (const row of pairHunk(hunk)) {
    if (!row.alike || !row.del || !row.add) continue;
    const words = diffWords(row.del.text, row.add.text);
    if (!words) continue;
    if (words.old.length) spans.set(row.del, words.old);
    if (words.new.length) spans.set(row.add, words.new);
  }
  wordCache.set(hunk, spans);
  return spans;
}
