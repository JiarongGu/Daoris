import { alignSequences } from "../../foundation/sequence.ts";

export type DiffKind = "same" | "added" | "removed";
export interface DiffPart { kind: DiffKind; text: string }

/* 汉字一字一格，西文与数字整词一格，空白与标点各自一格。 */
const cell = /\p{Script=Han}|[\p{L}\p{N}_]+|\s+|[^\s]/gu;

function push(parts: DiffPart[], kind: DiffKind, text: string) {
  if (!text) return;
  const last = parts.at(-1);
  if (last?.kind === kind) last.text += text; else parts.push({ kind, text });
}

/** 逐词比较两段文字。差得太多时中间一整段按替换处理，不会卡住界面。 */
export function diffText(before: string, after: string): DiffPart[] {
  const old = before.match(cell) ?? [];
  const fresh = after.match(cell) ?? [];
  const match = alignSequences(old, fresh, false);
  const parts: DiffPart[] = [];
  let next = 0;
  old.forEach((text, at) => {
    const pair = match[at]!;
    if (pair < 0) { push(parts, "removed", text); return; }
    push(parts, "added", fresh.slice(next, pair).join(""));
    push(parts, "same", text);
    next = pair + 1;
  });
  push(parts, "added", fresh.slice(next).join(""));
  return tidy(parts);
}

/* 两处改动之间只隔一两个字时并成一处，读起来是一句话而不是碎片。同一处先删后增。 */
function tidy(parts: DiffPart[]): DiffPart[] {
  const result: DiffPart[] = [];
  let removed = "";
  let added = "";
  const flush = () => { push(result, "removed", removed); push(result, "added", added); removed = ""; added = ""; };
  parts.forEach((part, at) => {
    if (part.kind === "removed") removed += part.text;
    else if (part.kind === "added") added += part.text;
    else {
      const bridge = (removed || added) && at < parts.length - 1 && part.text.trim().length <= 1 && !part.text.includes("\n");
      if (bridge) { removed += part.text; added += part.text; return; }
      flush();
      push(result, "same", part.text);
    }
  });
  flush();
  return result;
}

export function diffSize(parts: DiffPart[]): { added: number; removed: number } {
  let added = 0;
  let removed = 0;
  for (const part of parts) {
    if (part.kind === "added") added += part.text.trim().length;
    else if (part.kind === "removed") removed += part.text.trim().length;
  }
  return { added, removed };
}
