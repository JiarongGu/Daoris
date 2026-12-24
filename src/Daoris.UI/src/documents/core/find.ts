/* 在全文里找字。大小写、全角半角默认视为相同，位置与原文逐字对应。 */

import { fold } from "../../foundation/search.ts";
import { spansOf } from "./anchor.ts";
import type { TextIndex, TextSpan } from "./anchor.ts";

export { fold };

export interface FindOptions {
  /** 区分大小写和全角半角。 */
  exact?: boolean;
  /** 只找完整的词。只对西文有意义，汉字前后不设边界。 */
  wholeWord?: boolean;
}

export interface FindMatch {
  spans: TextSpan[];
  from: number;
  to: number;
  /** 结果列表里显示的前后文。 */
  before: string;
  text: string;
  after: string;
}

const foldedText = new WeakMap<TextIndex, string>();

export function findText(index: TextIndex, query: string, options: FindOptions = {}, most = 2000): FindMatch[] {
  const wanted = options.exact ? query : fold(query);
  if (!wanted.trim()) return [];
  let text = index.text;
  if (!options.exact) {
    text = foldedText.get(index) ?? fold(index.text);
    foldedText.set(index, text);
  }
  const matches: FindMatch[] = [];
  for (let at = text.indexOf(wanted); at >= 0 && matches.length < most; at = text.indexOf(wanted, at + wanted.length)) {
    const end = at + wanted.length;
    if (options.wholeWord && (joined(text, at) || joined(text, end))) continue;
    const spans = spansOf(index, at, end);
    if (spans.length === 0) continue;
    const start = index.text.lastIndexOf("\n", at - 1) + 1;
    const stop = index.text.indexOf("\n", end);
    const from = Math.max(start, at - 18);
    const to = Math.min(stop < 0 ? index.text.length : stop, end + 48);
    matches.push({
      spans, from: at, to: end,
      before: (from > start ? "…" : "") + index.text.slice(from, at),
      text: index.text.slice(at, end),
      after: index.text.slice(end, to) + (to < (stop < 0 ? index.text.length : stop) ? "…" : ""),
    });
  }
  return matches;
}

const letter = /[\p{L}\p{N}_]/u;
const han = /[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}]/u;
const joined = (text: string, at: number): boolean => {
  const left = text[at - 1] ?? "";
  const right = text[at] ?? "";
  return letter.test(left) && letter.test(right) && !han.test(left) && !han.test(right);
};
