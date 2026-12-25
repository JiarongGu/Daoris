/**
 * 变更里选中的行。可以分开选几处；跨过没显示的行时，有全文就一起带上，没有就数出少了多少。
 * 按行记，不按画面上第几行记，所以展开、换排法、接着载入以后，选的还是那些行。纯函数，不碰界面。
 */
import type { DiffLine, DiffSide, FileChange, Hunk } from "./diff.ts";
import { formatHunk, signed } from "./patch.ts";
import type { LineRange } from "./ranges.ts";
import { gapRange, lineKey } from "./rows.ts";

export interface DiffPicks {
  /** 左右对照时只取的那一侧。两侧都要就不写。 */
  readonly side?: DiffSide;
  /** 行的 `lineKey`，以及跨过的、取不到内容的空隙 `g0`、`g1`…… */
  readonly keys: ReadonlySet<string>;
}

export const NO_PICKS: DiffPicks = { keys: new Set() };

/** `hidden` 是取不到的一段有多少行，没写行号时不知道；`old` 与 `new` 是到这里为止两侧数到第几行。 */
interface Place { key: string; line?: DiffLine; hidden?: number; old: number; new: number }

const orders = new WeakMap<FileChange, { places: readonly Place[]; at: ReadonlyMap<string, number> }>();

/** 一份文件从头到尾的每一行，有全文时收着没画出来的也在。 */
function orderOf(file: FileChange) {
  const known = orders.get(file);
  if (known) return known;
  const places: Place[] = [];
  const at = new Map<string, number>();
  let old = 0;
  let fresh = 0;
  const put = (key: string, more: Pick<Place, "line" | "hidden">) => { at.set(key, places.length); places.push({ key, ...more, old, new: fresh }); };
  const add = (line: DiffLine) => { old = line.oldLine ?? old; fresh = line.newLine ?? fresh; put(lineKey(line), { line }); };
  for (let index = 0; index <= file.hunks.length; index++) {
    const hunk = file.hunks[index];
    const gap = gapRange(file, index);
    if (file.after) {
      for (let offset = 0; offset < gap.count; offset++) add({ kind: "context", text: file.after[gap.new + offset] ?? "", oldLine: gap.old + offset + 1, newLine: gap.new + offset + 1 });
    } else if (gap.count || (index > 0 && hunk?.unnumbered)) {
      old = gap.old + gap.count;
      fresh = gap.new + gap.count;
      put(`g${index}`, { hidden: gap.count || undefined });
    }
    hunk?.lines.forEach(add);
  }
  const order = { places, at };
  orders.set(file, order);
  return order;
}

const onSide = (line: DiffLine, side: DiffSide | undefined) => !side || (side === "old" ? line.oldLine : line.newLine) !== undefined;

export const holdsPick = (picks: DiffPicks, line: DiffLine | undefined, side?: DiffSide): boolean =>
  !!line && (!side || !picks.side || picks.side === side) && picks.keys.has(lineKey(line));

/** 从一行到另一行，中间的都算，加进已选的里；`off` 是从已选的里去掉。 */
export function pickRun(file: FileChange, base: DiffPicks, from: string, to: string, { side, off }: { side?: DiffSide; off?: boolean } = {}): DiffPicks {
  const { places, at } = orderOf(file);
  const a = at.get(from);
  const b = at.get(to);
  if (a === undefined || b === undefined) return base;
  const keys = new Set(base.keys);
  for (let index = Math.min(a, b); index <= Math.max(a, b); index++) {
    const { key, line } = places[index];
    if (line && !onSide(line, side)) continue;
    if (off) keys.delete(key); else keys.add(key);
  }
  if (!keys.size) return NO_PICKS;
  return { keys, side: off ? base.side : base.keys.size && base.side !== side ? undefined : side };
}

export function pickAll(file: FileChange): DiffPicks {
  const lines = orderOf(file).places.filter((place) => place.line);
  return lines.length ? pickRun(file, NO_PICKS, lines[0].key, lines[lines.length - 1].key) : NO_PICKS;
}

export interface PickedLines {
  lines: readonly DiffLine[];
  /** 带增减号。选的不止一处，或中间有取不到的行，就各写各的 `@@`，看得出不相连。 */
  text: string;
  /** 选区跨过了取不到的行。不知道有多少时没有 `count`。 */
  missed?: { count?: number };
}

function partsOf(file: FileChange, picks: DiffPicks): { parts: Hunk[]; missed?: { count?: number } } {
  const parts: { lines: DiffLine[]; first: Place }[] = [];
  let missed: { count?: number } | undefined;
  const miss = (hidden: number | undefined) => { missed = { count: hidden === undefined || (missed && missed.count === undefined) ? undefined : (missed?.count ?? 0) + hidden }; };
  let waiting: Place[] = [];
  let apart = true;
  for (const place of orderOf(file).places) {
    const { line } = place;
    if (!picks.keys.has(place.key)) { apart ||= !line || onSide(line, picks.side); continue; }
    if (!line) { apart = true; waiting.push(place); continue; }
    // 只有后面还接着选中的行，才算中间少了。
    if (parts.length) for (const { hidden } of waiting) miss(hidden);
    waiting = [];
    if (apart) parts.push({ lines: [], first: place });
    parts[parts.length - 1].lines.push(line);
    apart = false;
  }
  const unnumbered = file.hunks.some((hunk) => hunk.unnumbered) || undefined;
  return {
    missed,
    parts: parts.map(({ lines, first }) => {
      const olds = lines.flatMap((line) => line.oldLine ?? []);
      const news = lines.flatMap((line) => line.newLine ?? []);
      return { id: first.key, lines, unnumbered, oldStart: olds[0] ?? first.old, oldCount: olds.length, newStart: news[0] ?? first.new, newCount: news.length };
    }),
  };
}

export function pickedLines(file: FileChange, picks: DiffPicks): PickedLines {
  const { parts, missed } = partsOf(file, picks);
  const lines = parts.flatMap((part) => part.lines);
  return { lines, missed, text: parts.length > 1 ? parts.map(formatHunk).join("\n") : lines.map(signed).join("\n") };
}

/** 选中的各段在所选那一侧的行号；两侧都有时按新文件。补丁没写行号时是空的。 */
export function lineRanges(file: FileChange, picks: DiffPicks): LineRange[] {
  return partsOf(file, picks).parts.flatMap(({ lines, unnumbered }) => {
    const news = picks.side === "old" ? [] : lines.flatMap((line) => line.newLine ?? []);
    const numbers = news.length ? news : lines.flatMap((line) => line.oldLine ?? []);
    return unnumbered || !numbers.length ? [] : [{ start: numbers[0], end: numbers[numbers.length - 1] }];
  });
}
