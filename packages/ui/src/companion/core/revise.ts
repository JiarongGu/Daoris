import { compareText } from "../base.ts";

/** 一处改动。before 为空是加上的，after 为空是删掉的。 */
export interface ChangeHunk {
  /** 从 1 数起，和界面上说的“第几处”一致。 */
  id: number;
  before: string;
  after: string;
}

export type RevisionPart = { kind: "same"; text: string } | { kind: "change"; hunk: ChangeHunk };

/** 把两段文字拆成没变的部分和一处处改动，按原来的先后。 */
export function revisionParts(before: string, after: string): RevisionPart[] {
  const parts: RevisionPart[] = [];
  let open: ChangeHunk | undefined;
  let count = 0;
  for (const part of compareText(before, after)) {
    if (part.type === "same") {
      open = undefined;
      parts.push({ kind: "same", text: part.text });
      continue;
    }
    if (!open) {
      open = { id: ++count, before: "", after: "" };
      parts.push({ kind: "change", hunk: open });
    }
    if (part.type === "removed") open.before += part.text; else open.after += part.text;
  }
  return parts;
}

export const hunksOf = (parts: readonly RevisionPart[]): ChangeHunk[] =>
  parts.flatMap((part) => (part.kind === "change" ? [part.hunk] : []));

/** 按取舍拼出全文。kept 里的几处保留原文，其余用新的。 */
export const mergeRevision = (parts: readonly RevisionPart[], kept: ReadonlySet<number>): string =>
  parts.map((part) => (part.kind === "same" ? part.text : kept.has(part.hunk.id) ? part.hunk.before : part.hunk.after)).join("");

/** 并排时一段对一段。两边段数不同就不硬凑，整篇放成一对。 */
export function pairParagraphs(before: string, after: string): [string, string][] {
  const split = (text: string) => text.split(/\n+/u).map((line) => line.trim()).filter(Boolean);
  const [left, right] = [split(before), split(after)];
  return left.length === right.length && left.length > 0 ? left.map((line, at) => [line, right[at]!]) : [[before.trim(), after.trim()]];
}
