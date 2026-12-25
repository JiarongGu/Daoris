/** Finding by a few typed letters: plain text first, then the first letters of the pinyin, then letters in order. */

import { findByPrefix, fold, joinRanges, pinyinInitials } from "../../foundation/search.ts";

export { fold, pinyinInitials as initials };

export interface Found { score: number; ranges: [number, number][] }

const edge = (text: string, at: number) => at === 0 || /[\s/\\\-_.:·（(【「]/.test(text[at - 1]!);

function word(query: string, text: string): Found | null {
  const folded = fold(text);
  let at = folded.indexOf(query);
  if (at >= 0) {
    // The start of a word says more than its middle.
    for (let next = at; next >= 0; next = folded.indexOf(query, next + 1)) if (edge(folded, next)) { at = next; break; }
    return { score: 100 - Math.min(at, 30) + (edge(folded, at) ? 30 : 0) + (at === 0 && query.length === folded.length ? 40 : 0), ranges: [[at, at + query.length]] };
  }
  if (!/^[a-z0-9]+$/.test(query)) return null;
  const heads = pinyinInitials(text);
  if (heads !== folded) {
    const start = heads.indexOf(query);
    if (start >= 0) return { score: 80 - Math.min(start, 30) + (start === 0 ? 20 : 0), ranges: [[start, start + query.length]] };
  }
  // Letters in order, each at the head of a word or right after the one before. Loose letters anywhere find too much.
  const ranges: [number, number][] = [];
  let from = 0, gaps = 0;
  for (const letter of query) {
    const last = ranges.at(-1);
    let next = -1;
    if (last && folded[last[1]] === letter) next = last[1];
    else for (let i = from; i < folded.length; i++) if (folded[i] === letter && edge(folded, i)) { next = i; break; }
    if (next < 0) return null;
    if (last && last[1] === next) last[1]++; else { ranges.push([next, next + 1]); gaps++; }
    from = next + 1;
  }
  return { score: 50 - gaps * 6, ranges };
}

/** Every word typed must be found. The places are for marking them in the text. */
export function find(query: string, text: string): Found | null {
  const words = fold(query).split(/\s+/).filter(Boolean);
  if (!words.length) return { score: 0, ranges: [] };
  let score = 0;
  const ranges: [number, number][] = [];
  for (const part of words) {
    const found = word(part, text);
    if (!found) return null;
    score += found.score;
    ranges.push(...found.ranges);
  }
  return { score: score / words.length - Math.min(text.length, 60) / 20, ranges: joinRanges(ranges) };
}

/** The next label that starts with what was typed, after `from` and around. One letter pressed again goes on to the next. */
export function startsWith(typed: string, labels: readonly (string | null)[], from: number): number {
  return findByPrefix(labels, from, typed, label => label);
}
