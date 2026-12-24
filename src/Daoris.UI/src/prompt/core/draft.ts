/*
  草稿的算术。位置从 0 数起：一个字符算一，一个换行算一，一枚标记也算一。
  只做计算，不碰页面，应用存草稿、拼草稿也用这一份。
*/
import { iconNames } from "../../foundation/glyphs.ts";
import { graphemes } from "../../foundation/utils.ts";
import type { DraftPoint, PromptDraft, PromptPart, PromptToken } from "../types.ts";

/** 占一位的标记在平铺文字里的样子。 */
export const MARK = "\uFFFC";

export const emptyDraft: PromptDraft = Object.freeze([]) as PromptDraft;

export const isToken = (part: PromptPart): part is PromptToken => typeof part !== "string";

/** 并起相邻的文字，去掉空段，换行统一。 */
export function tidyDraft(parts: readonly PromptPart[]): PromptDraft {
  const out: PromptPart[] = [];
  for (const part of parts) {
    if (isToken(part)) { out.push(part); continue; }
    const text = part.replace(/\r\n?/g, "\n").replaceAll(MARK, "");
    if (!text) continue;
    const last = out.length - 1;
    const before = out[last];
    if (typeof before === "string") out[last] = before + text;
    else out.push(text);
  }
  return out.length ? out : emptyDraft;
}

export function draftOf(input: string | PromptDraft | null | undefined): PromptDraft {
  if (!input) return emptyDraft;
  return tidyDraft(typeof input === "string" ? [input] : input);
}

export const partLength = (part: PromptPart): number => isToken(part) ? 1 : part.length;

export function draftLength(draft: PromptDraft): number {
  let total = 0;
  for (const part of draft) total += partLength(part);
  return total;
}

/** 交出去的文字，标记换成各自的原文。 */
export const draftText = (draft: PromptDraft): string => draft.map(part => isToken(part) ? part.text : part).join("");

/** 与位置一一对应的文字，标记占一个字符。 */
export const flatText = (draft: PromptDraft): string => draft.map(part => isToken(part) ? MARK : part).join("");

export const tokensIn = (draft: PromptDraft): PromptToken[] => draft.filter(isToken);

export const isBlank = (draft: PromptDraft): boolean => draft.every(part => !isToken(part) && !part.trim());

export function sliceDraft(draft: PromptDraft, from: number, to = Infinity): PromptDraft {
  const out: PromptPart[] = [];
  let at = 0;
  for (const part of draft) {
    const size = partLength(part), start = Math.max(from - at, 0), end = Math.min(to - at, size);
    if (start < end) out.push(isToken(part) ? part : part.slice(start, end));
    at += size;
    if (at >= to) break;
  }
  return tidyDraft(out);
}

export function replaceDraft(draft: PromptDraft, from: number, to: number, insert: string | PromptDraft): PromptDraft {
  return tidyDraft([...sliceDraft(draft, 0, from), ...draftOf(insert), ...sliceDraft(draft, to)]);
}

export function trimDraft(draft: PromptDraft): PromptDraft {
  const flat = flatText(draft);
  const from = flat.length - flat.trimStart().length;
  return sliceDraft(draft, from, Math.max(from, flat.trimEnd().length));
}

export function sameDraft(a: PromptDraft, b: PromptDraft): boolean {
  if (a === b) return true;
  if (a.length !== b.length) return false;
  return a.every((part, i) => {
    const other = b[i]!;
    if (!isToken(part) || !isToken(other)) return part === other;
    return part === other || (part.id === other.id && part.kind === other.kind && part.label === other.label && part.text === other.text && part.missing === other.missing);
  });
}

/** 逐位比对用：一枚标记占一位，不同的标记不相等。 */
const unitsOf = (draft: PromptDraft): string[] => draft.flatMap(part => isToken(part) ? [MARK + JSON.stringify([part.kind, part.id, part.label, part.text])] : part.split(""));

/** 两份内容从头、从尾各有多少位相同，至多数到 before 和 after。一个字由两个码元组成时不从中间切开。 */
function sharedEnds(a: readonly string[], b: readonly string[], before = a.length, after = a.length): { head: number; tail: number } {
  const most = Math.min(a.length, b.length);
  let head = 0, tail = 0;
  while (head < Math.min(most, before) && a[head] === b[head]) head += 1;
  if (head > 0 && /^[\uD800-\uDBFF]$/.test(a[head - 1]!)) head -= 1;
  while (tail < Math.min(most - head, after) && a[a.length - 1 - tail] === b[b.length - 1 - tail]) tail += 1;
  if (tail > 0 && /^[\uDC00-\uDFFF]$/.test(a[a.length - tail]!)) tail -= 1;
  return { head, tail };
}

/** before 里的一个位置，到了 after 里在哪。正好落在改动处的算在改动之后；stays 时算在之前，用在一段的末尾，免得把后面添的也算进来。 */
export function movePosition(before: PromptDraft, after: PromptDraft, position: number, stays = false): number {
  const from = unitsOf(before), to = unitsOf(after), { head, tail } = sharedEnds(from, to);
  if (stays && position <= head) return position;
  return position >= from.length - tail ? position + to.length - from.length : position <= head ? position : to.length - tail;
}

/**
 * 把 base 改成 next 的那一笔，改在 now 上。
 * 写的人看着 base 落笔，内容却可能已经被外面换成了 now，比如上一句刚发出去。这时只搬那一笔，不把 base 带回来。
 * 选中一段改写时，新字可能和旧字开头一样，所以要知道落笔时选中的是哪里。
 */
export function rebaseDraft({ draft: base, start: from, end: to }: DraftPoint, next: PromptDraft, now: PromptDraft): PromptDraft {
  if (sameDraft(base, now)) return next;
  const { head, tail } = sharedEnds(unitsOf(base), unitsOf(next), from, to === undefined ? undefined : draftLength(base) - to);
  const last = draftLength(base) - tail, start = movePosition(base, now, head), end = head === last ? start : Math.max(start, movePosition(base, now, last, true));
  return replaceDraft(now, start, end, sliceDraft(next, head, draftLength(next) - tail));
}

/** 从剪贴板或存储里读回来的东西不一定可信，形状不对就不要。 */
export function parseDraft(json: string): PromptDraft | undefined {
  let value: unknown;
  try { value = JSON.parse(json); } catch { return undefined; }
  if (!Array.isArray(value)) return undefined;
  const parts: PromptPart[] = [];
  for (const part of value as unknown[]) {
    if (typeof part === "string") { parts.push(part); continue; }
    if (typeof part !== "object" || part === null) return undefined;
    const { id, kind, label, text, detail, icon, missing, args } = part as Record<string, unknown>;
    if (typeof id !== "string" || typeof kind !== "string" || typeof label !== "string" || typeof text !== "string") return undefined;
    const said = (name: string, item: unknown) => typeof item === "string" ? { [name]: item } : {};
    parts.push({ id, kind, label, text, ...said("detail", detail), ...((iconNames as readonly unknown[]).includes(icon) ? { icon } : {}), ...said("missing", missing), ...said("args", args) } as PromptToken);
  }
  return tidyDraft(parts);
}

/** 往前或往后一个看得见的字有多长：表情、带声调的字母都是整个。 */
export function stepLength(flat: string, at: number, back: boolean): number {
  if (back ? at <= 0 : at >= flat.length) return 0;
  // 一个字符簇不会太长，只切附近的一小段。
  const piece = back ? flat.slice(Math.max(0, at - 32), at) : flat.slice(at, at + 32);
  if (!graphemes) return 1;
  let size = 1;
  for (const { segment } of graphemes.segment(piece)) {
    size = segment.length;
    if (!back) break;
  }
  return size;
}
