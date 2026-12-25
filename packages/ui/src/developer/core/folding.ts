/** 折叠范围：按缩进、连续注释与 region 标记推出，不依赖具体语言。只有 Markdown 例外，它按标题分段。 */
import { indentOf } from "./text.ts";

export interface FoldRange {
  /** 留在画面上的那一行，从 0 起。 */
  start: number;
  /** 收起的最后一行，含。 */
  end: number;
  kind: "block" | "comment" | "region";
  /** 外层范围在数组里的位置；没有外层为 -1。 */
  parent: number;
}

export interface FoldMap {
  ranges: readonly FoldRange[];
  /** 以某行开头的范围。 */
  byStart: ReadonlyMap<number, FoldRange>;
  /** 每一行所在的最内层范围；不含范围自己的首行。 */
  owner: Int32Array;
}

const REGION_START = /^\s*(?:\/\/|#|--|\/\*|<!--)?\s*#?region\b/;
const REGION_END = /^\s*(?:\/\/|#|--|\/\*|<!--)?\s*#?endregion\b/;
const COMMENT_LINE = /^\s*(?:\/\/|#(?![\w[!])|--\s)/;

const HEADING = /^(#{1,6})\s/;
const FENCE = /^\s*(```|~~~)/;

/** 每个标题管到下一个同级或更高的标题。代码块里的井号不算。 */
function sections(lines: readonly string[], add: (start: number, end: number, kind: FoldRange["kind"]) => void) {
  const open: { line: number; level: number }[] = [];
  let fence = "";
  const close = (level: number, at: number) => { while (open.length && open[open.length - 1].level >= level) add(open.pop()!.line, at - 1, "block"); };
  lines.forEach((line, at) => {
    const edge = FENCE.exec(line)?.[1];
    if (edge) fence = fence === edge ? "" : fence || edge;
    const level = fence ? 0 : HEADING.exec(line)?.[1].length ?? 0;
    if (!level) return;
    close(level, at);
    open.push({ line: at, level });
  });
  close(0, lines.length);
}

export function foldRanges(lines: readonly string[], tab = 4, language = "text"): FoldMap {
  const found = new Map<number, FoldRange>();
  const add = (start: number, end: number, kind: FoldRange["kind"]) => {
    while (end > start && lines[end].trim() === "") end--;
    if (end <= start) return;
    const known = found.get(start);
    if (!known || known.end < end) found.set(start, { start, end, kind, parent: -1 });
  };

  if (language === "markdown") {
    sections(lines, add);
    return folded(found, lines.length);
  }

  // 从下往上：遇到缩进更浅的一行，它下面更深的那些就是它的内容。
  const open: { indent: number; end: number }[] = [{ indent: -1, end: lines.length }];
  for (let line = lines.length - 1; line >= 0; line--) {
    const indent = indentOf(lines[line], tab);
    if (indent < 0) continue;
    let top = open[open.length - 1];
    if (top.indent > indent) {
      do { open.pop(); top = open[open.length - 1]; } while (top.indent > indent);
      add(line, top.end - 1, "block");
    }
    if (top.indent === indent) top.end = line;
    else open.push({ indent, end: line });
  }

  const regions: number[] = [];
  let comment = -1;
  for (let line = 0; line <= lines.length; line++) {
    const text = line < lines.length ? lines[line] : "";
    if (REGION_END.test(text)) {
      const start = regions.pop();
      if (start !== undefined) add(start, line, "region");
    } else if (REGION_START.test(text)) regions.push(line);
    if (line < lines.length && COMMENT_LINE.test(text)) {
      if (comment < 0) comment = line;
    } else {
      if (comment >= 0 && line - comment >= 3) add(comment, line - 1, "comment");
      comment = -1;
    }
  }

  return folded(found, lines.length);
}

function folded(found: Map<number, FoldRange>, count: number): FoldMap {
  const ranges = [...found.values()].sort((a, b) => a.start - b.start || b.end - a.end);
  const owner = new Int32Array(count).fill(-1);
  const stack: number[] = [];
  let next = 0;
  for (let line = 0; line < count; line++) {
    while (stack.length && ranges[stack[stack.length - 1]].end < line) stack.pop();
    owner[line] = stack.length ? stack[stack.length - 1] : -1;
    if (next < ranges.length && ranges[next].start === line) {
      const range = ranges[next];
      const outer = stack.length ? ranges[stack[stack.length - 1]] : undefined;
      range.parent = owner[line];
      // region 与缩进范围可能交叉；内层不越过外层。
      if (outer && range.end > outer.end) range.end = outer.end;
      if (range.end > range.start) stack.push(next);
      next++;
    }
  }
  const byStart = new Map<number, FoldRange>();
  for (const range of ranges) if (range.end > range.start) byStart.set(range.start, range);
  return { ranges, byStart, owner };
}

/** 某行外面套着的范围首行，由外到内。 */
export function enclosing(map: FoldMap, line: number): number[] {
  const starts: number[] = [];
  let at = map.owner[line] ?? -1;
  while (at >= 0) {
    starts.push(map.ranges[at].start);
    at = map.ranges[at].parent;
  }
  return starts.reverse();
}

/** 收起若干范围后还看得见的行。 */
export function visibleLines(count: number, map: FoldMap, folded: ReadonlySet<number>): Int32Array {
  const result = new Int32Array(count);
  let size = 0;
  for (let line = 0; line < count; line++) {
    result[size++] = line;
    if (folded.has(line)) {
      const range = map.byStart.get(line);
      if (range) line = range.end;
    }
  }
  return result.subarray(0, size);
}
