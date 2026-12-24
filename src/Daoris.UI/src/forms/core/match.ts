import { fold, initialOf, joinRanges, pinyinInitials, type TextRange } from "../../foundation/search.ts";

export { initialOf };

/**
 * 选项检索：原文、词首、拼音首字母、附加关键词，最后才是跳字匹配。
 * 拼音首字母由浏览器自带的中文排序推出，不带字典；多音字以常用读音为准，
 * 读音不对的词（例如“重庆”）在选项的 keywords 里补一个就好。
 */
export interface Match {
  score: number;
  /** 标签里命中的区段，[起, 止)，用来加重显示 */
  ranges: TextRange[];
}

const boundary = /[\s\-_/.,，。、:：()（）[\]【】]/;

function inText(text: string, query: string): Match | null {
  const at = text.indexOf(query);
  if (at < 0) return null;
  const start = at === 0 ? 0 : boundary.test(text[at - 1]!) ? 1 : 2;
  return { score: 100 - start * 15 - Math.min(at, 20) * 0.4 + (text.length === query.length ? 20 : 0), ranges: [[at, at + query.length]] };
}

function skipping(text: string, query: string): Match | null {
  const ranges: TextRange[] = [];
  let from = 0;
  for (const char of query) {
    const at = text.indexOf(char, from);
    if (at < 0) return null;
    const last = ranges[ranges.length - 1];
    if (last && last[1] === at) last[1] = at + 1;
    else ranges.push([at, at + 1]);
    from = at + 1;
  }
  // 太散的命中没有意义
  if (ranges.length > Math.max(3, query.length * 0.6)) return null;
  return { score: 20 - ranges.length * 2, ranges };
}

export function matchText(label: string, query: string, keywords: readonly string[] = []): Match | null {
  const wanted = fold(query.trim());
  if (!wanted) return { score: 0, ranges: [] };
  const words = wanted.split(/\s+/);
  if (words.length > 1) {
    let score = 0;
    const ranges: TextRange[] = [];
    for (const word of words) {
      const one = matchText(label, word, keywords);
      if (!one) return null;
      score += one.score;
      ranges.push(...one.ranges);
    }
    return { score: score / words.length, ranges: joinRanges(ranges) };
  }
  const text = fold(label);
  const direct = inText(text, wanted);
  if (direct) return direct;
  if (/^[a-z]+$/.test(wanted) && /[\u4e00-\u9fff]/.test(label)) {
    const short = inText(pinyinInitials(text), wanted);
    if (short) return { score: short.score - 30, ranges: short.ranges };
  }
  for (const keyword of keywords) {
    if (fold(keyword).includes(wanted)) return { score: 40, ranges: [] };
  }
  return wanted.length > 1 ? skipping(text, wanted) : null;
}
