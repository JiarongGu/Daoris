import { fold } from "../../foundation/search.ts";
import { formatShare } from "../../foundation/format.ts";

export { formatBytes as bytes } from "../../foundation/format.ts";
export { clamp } from "../../foundation/utils.ts";

/** 把查询拆成几个词，每个词都要出现，顺序不限。 */
export function terms(query: string): string[] {
  return fold(query).split(/\s+/u).filter(Boolean);
}

export function matches(query: string, ...fields: (string | undefined | false)[]): boolean {
  const wanted = terms(query);
  if (wanted.length === 0) return true;
  const text = fold(fields.filter(Boolean).join("\n"));
  return wanted.every((term) => text.includes(term));
}

export interface TextPart { text: string; hit: boolean }

/** 找出命中的片段，画高亮用。 */
export function hits(text: string, query: string): TextPart[] {
  const wanted = terms(query);
  const folded = fold(text);
  if (wanted.length === 0) return [{ text, hit: false }];
  const marks = new Uint8Array(text.length);
  for (const term of wanted) {
    for (let at = folded.indexOf(term); at >= 0; at = folded.indexOf(term, at + term.length)) marks.fill(1, at, at + term.length);
  }
  const parts: TextPart[] = [];
  let start = 0;
  for (let at = 1; at <= text.length; at++) {
    if (at < text.length && marks[at] === marks[start]) continue;
    parts.push({ text: text.slice(start, at), hit: marks[start] === 1 });
    start = at;
  }
  return parts;
}

const wide = /[\u2E80-\u9FFF\uAC00-\uD7AF\uF900-\uFAFF\uFF00-\uFFEF]/gu;

/** 没有真正的计数器时的粗估：汉字约一字一个，其余约四个字符一个。只用来给人参考。 */
export function estimateTokens(text: string): number {
  const han = text.match(wide)?.length ?? 0;
  return Math.ceil(han * 1.05 + (text.length - han) / 4);
}

/** 1234 → 1.2k，1048576 → 1M。保留的位数随大小变，免得一格一格地跳。 */
export function compactNumber(value: number): string {
  const size = Math.abs(value);
  const short = (n: number) => String(Number(n.toFixed(1)));
  if (size < 1000) return String(Math.round(value));
  if (size < 999_950) return `${short(value / 1000)}k`;
  return `${short(value / 1_000_000)}M`;
}

export const percent = (part: number, whole: number, digits: 0 | 1 = 0): string => (whole > 0 ? formatShare(part / whole, "en", { digits }) : "0%");

/** 按键分组，保持第一次出现的顺序。 */
export function groupBy<T, K>(items: readonly T[], key: (item: T) => K): [K, T[]][] {
  const groups = new Map<K, T[]>();
  for (const item of items) {
    const at = key(item);
    const group = groups.get(at);
    if (group) group.push(item); else groups.set(at, [item]);
  }
  return [...groups];
}
