/** 行内搜索：普通文字、区分大小写、整词、正则。 */
import { escapePattern } from "./text.ts";

export interface SearchQuery {
  text: string;
  matchCase?: boolean;
  wholeWord?: boolean;
  regex?: boolean;
}

export interface Match { readonly line: number; readonly from: number; readonly to: number }

export interface SearchResult {
  matches: readonly Match[];
  byLine: ReadonlyMap<number, readonly Match[]>;
  /** 到上限就停，画面上写成「5000+」。 */
  capped: boolean;
  /** 正则写错时的原话。 */
  problem?: string;
}

const NOTHING: SearchResult = { matches: [], byLine: new Map(), capped: false };

export function compileSearch(query: SearchQuery): { pattern: RegExp | null; problem?: string } {
  if (!query.text) return { pattern: null };
  let source = query.regex ? query.text : escapePattern(query.text);
  if (query.wholeWord) source = `(?<![\\w$])(?:${source})(?![\\w$])`;
  try {
    return { pattern: new RegExp(source, query.matchCase ? "gu" : "giu") };
  } catch (error) {
    // u 标志较严，例如多余的反斜杠；退一步再试。
    try { return { pattern: new RegExp(source, query.matchCase ? "g" : "gi") }; } catch { /* 两次都不成，报第一次的原话 */ }
    return { pattern: null, problem: error instanceof Error ? error.message : String(error) };
  }
}

export function searchLines(
  count: number, textAt: (line: number) => string, query: SearchQuery, limit = 5000,
): SearchResult {
  const { pattern, problem } = compileSearch(query);
  if (!pattern) return problem ? { ...NOTHING, problem } : NOTHING;
  const matches: Match[] = [];
  const byLine = new Map<number, Match[]>();
  for (let line = 0; line < count; line++) {
    const text = textAt(line);
    pattern.lastIndex = 0;
    let found: RegExpExecArray | null;
    let here: Match[] | undefined;
    while ((found = pattern.exec(text))) {
      if (found[0].length === 0) { pattern.lastIndex++; continue; }
      const match = { line, from: found.index, to: found.index + found[0].length };
      matches.push(match);
      if (!here) byLine.set(line, here = []);
      here.push(match);
      if (matches.length >= limit) return { matches, byLine, capped: true };
    }
  }
  return { matches, byLine, capped: false };
}

/** 从某行某列往后（或往前）最近的一处，到头就绕回。 */
export function nearestMatch(matches: readonly Match[], line: number, column = 0): number {
  if (!matches.length) return -1;
  let low = 0;
  let high = matches.length;
  while (low < high) {
    const middle = (low + high) >> 1;
    const match = matches[middle];
    if (match.line < line || (match.line === line && match.from < column)) low = middle + 1;
    else high = middle;
  }
  return low === matches.length ? 0 : low;
}
