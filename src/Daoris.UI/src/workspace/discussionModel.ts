import type { Person, TimeInput } from "./types.ts";

export interface Comment {
  id: string;
  author: Person;
  text: string;
  at: TimeInput;
  editedAt?: TimeInput;
  state?: "sending" | "failed";
}

export interface Discussion {
  id: string;
  comments: readonly Comment[];
  resolved?: { by?: Person; at?: TimeInput };
}

/** 写好待发的一段话。mentions 只含正文里仍然保留着的人。 */
export interface CommentDraft {
  text: string;
  mentions: string[];
}

export interface TextBlock {
  id: string;
  text: string;
  kind?: "heading" | "paragraph" | "quote" | "item";
}

/** 批注钉在哪里。start、end 是段内字符下标；quote 是当时的原文，用来在文字改动后找回位置。 */
export interface TextAnchor {
  blockId: string;
  start: number;
  end: number;
  quote: string;
}

export interface Annotation extends Discussion {
  anchor: TextAnchor;
}

export interface ResolvedRange {
  blockId: string;
  start: number;
  end: number;
}

/** 找回批注的位置：先信原下标，再在本段找最近的同样文字，再找别段；都没有就是原文已改，返回 null。 */
export function resolveAnchor(blocks: readonly TextBlock[], anchor: TextAnchor): ResolvedRange | null {
  const { blockId, start, end, quote } = anchor;
  const home = blocks.find((block) => block.id === blockId);
  if (home && end > start && home.text.slice(start, end) === quote) return { blockId, start, end };
  if (!quote) return null;
  for (const block of home ? [home, ...blocks.filter((item) => item !== home)] : blocks) {
    let best = -1;
    for (let at = block.text.indexOf(quote); at >= 0; at = block.text.indexOf(quote, at + 1)) {
      if (best < 0 || Math.abs(at - start) < Math.abs(best - start)) best = at;
    }
    if (best >= 0) return { blockId: block.id, start: best, end: best + quote.length };
  }
  return null;
}

export interface TextSegment {
  start: number;
  end: number;
  /** 覆盖这一小段的批注，从外到内。 */
  ids: string[];
}

/** 把一段文字按批注边界切开，允许批注重叠和嵌套。 */
export function segmentText(length: number, ranges: ReadonlyArray<{ id: string; start: number; end: number }>): TextSegment[] {
  const cuts = new Set([0, length]);
  for (const range of ranges) {
    cuts.add(Math.max(0, Math.min(range.start, length)));
    cuts.add(Math.max(0, Math.min(range.end, length)));
  }
  const points = [...cuts].sort((a, b) => a - b);
  const wide = [...ranges].sort((a, b) => b.end - b.start - (a.end - a.start));
  const segments: TextSegment[] = [];
  for (let i = 0; i + 1 < points.length; i += 1) {
    const start = points[i] ?? 0;
    const end = points[i + 1] ?? 0;
    segments.push({ start, end, ids: wide.filter((range) => range.start <= start && range.end >= end).map((range) => range.id) });
  }
  return segments;
}

export interface NoteBox {
  id: string;
  /** 希望与正文哪一行对齐。 */
  desired: number;
  height: number;
}

/**
 * 排边注：每条尽量对齐自己的原文，互不重叠。
 * 选中的那条一定对齐，前面的向上让，后面的向下让；上方放不下时整体往下推。
 */
export function layoutNotes(notes: readonly NoteBox[], activeId: string | null, gap: number): Map<string, number> {
  const tops = new Map<string, number>();
  const pivot = Math.max(0, notes.findIndex((note) => note.id === activeId));
  let ceiling = Infinity;
  for (let i = pivot; i >= 0; i -= 1) {
    const note = notes[i];
    if (!note) continue;
    const top = Math.min(note.desired, ceiling - gap - note.height);
    tops.set(note.id, top);
    ceiling = top;
  }
  let floor = 0;
  for (const note of notes) {
    const top = Math.max(tops.get(note.id) ?? note.desired, floor);
    tops.set(note.id, top);
    floor = top + note.height + gap;
  }
  return tops;
}
