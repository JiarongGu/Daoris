/** 合并冲突：从带标记的文本读出各段，再按选择拼回去。 */
import { splitLines } from "./text.ts";

export interface ConflictSide { label: string; lines: readonly string[] }

export type ConflictPart =
  | { kind: "text"; id: string; line: number; lines: readonly string[] }
  | { kind: "conflict"; id: string; line: number; ours: ConflictSide; base?: ConflictSide; theirs: ConflictSide };

export type ConflictChoice = "ours" | "theirs" | "both" | "both-reversed" | "none" | { lines: readonly string[] };

/** 标记不成对时，把没收尾的那段当普通文字留下，不丢一行。 */
export function parseConflicts(value: string): ConflictPart[] {
  const lines = splitLines(value);
  const parts: ConflictPart[] = [];
  let text: string[] = [];
  let textLine = 1;
  let count = 0;
  const flush = () => {
    if (text.length) parts.push({ kind: "text", id: `text-${parts.length}`, line: textLine, lines: text });
    text = [];
  };
  let index = 0;
  while (index < lines.length) {
    const read = /^<{7}(?: (.*))?$/.test(lines[index]) ? readConflict(lines, index) : null;
    if (!read) {
      if (!text.length) textLine = index + 1;
      text.push(lines[index++]);
      continue;
    }
    flush();
    parts.push({ kind: "conflict", id: `conflict-${++count}`, line: index + 1, ours: read.ours, base: read.base, theirs: read.theirs });
    index = read.next;
  }
  flush();
  return parts;
}

function readConflict(lines: readonly string[], from: number) {
  const ours: string[] = [];
  const base: string[] = [];
  const theirs: string[] = [];
  let baseLabel: string | undefined;
  let into = ours;
  for (let index = from + 1; index < lines.length; index++) {
    const line = lines[index];
    if (/^<{7}(?: |$)/.test(line)) return null;
    if (into === ours && /^\|{7}(?: |$)/.test(line)) { baseLabel = line.slice(8); into = base; continue; }
    if (into !== theirs && /^={7}$/.test(line)) { into = theirs; continue; }
    if (into === theirs && /^>{7}(?: |$)/.test(line)) {
      return {
        ours: { label: lines[from].slice(8), lines: ours },
        base: baseLabel === undefined ? undefined : { label: baseLabel, lines: base },
        theirs: { label: line.slice(8), lines: theirs },
        next: index + 1,
      };
    }
    into.push(line);
  }
  return null;
}

export function chosenLines(part: Extract<ConflictPart, { kind: "conflict" }>, choice: ConflictChoice): readonly string[] {
  if (typeof choice === "object") return choice.lines;
  switch (choice) {
    case "ours": return part.ours.lines;
    case "theirs": return part.theirs.lines;
    case "both": return [...part.ours.lines, ...part.theirs.lines];
    case "both-reversed": return [...part.theirs.lines, ...part.ours.lines];
    case "none": return [];
  }
}

/** 拼出结果。还没选的冲突原样带着标记留下，`remaining` 说还剩几处。 */
export function resolveConflicts(
  parts: readonly ConflictPart[], choices: Readonly<Record<string, ConflictChoice | undefined>>,
): { text: string; remaining: number } {
  const lines: string[] = [];
  let remaining = 0;
  for (const part of parts) {
    if (part.kind === "text") { lines.push(...part.lines); continue; }
    const choice = choices[part.id];
    if (choice !== undefined) { lines.push(...chosenLines(part, choice)); continue; }
    remaining++;
    const mark = (sign: string, label: string) => label ? `${sign} ${label}` : sign;
    lines.push(mark("<<<<<<<", part.ours.label), ...part.ours.lines);
    if (part.base) lines.push(mark("|||||||", part.base.label), ...part.base.lines);
    lines.push("=======", ...part.theirs.lines, mark(">>>>>>>", part.theirs.label));
  }
  return { text: lines.length ? `${lines.join("\n")}\n` : "", remaining };
}
