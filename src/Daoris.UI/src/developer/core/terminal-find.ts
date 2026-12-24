/** 在输出里查找，结果跟着输出一起长：新来的行只读一遍，不从头再找。 */
import { compileSearch, type Match, type SearchQuery } from "./search.ts";
import type { TerminalBuffer } from "./terminal.ts";

export class TerminalFinder {
  static readonly most = 20_000;
  private readonly buffer: TerminalBuffer;
  private version = -1;
  private pattern: RegExp | null = null;
  query: SearchQuery = { text: "" };
  matches: Match[] = [];
  /** 表达式写错时的原话，边打边错也算。 */
  problem?: string;

  constructor(buffer: TerminalBuffer) { this.buffer = buffer; }

  /** 记到这么多处就不再往下找，后面可能还有。 */
  get capped(): boolean { return this.matches.length >= TerminalFinder.most; }

  ask(query: SearchQuery): void {
    this.query = query;
    this.matches = [];
    this.version = -1;
    ({ pattern: this.pattern, problem: this.problem } = { problem: undefined, ...compileSearch(query) });
    this.sync();
  }

  sync(): void {
    const { buffer, pattern } = this;
    if (this.version === buffer.version) return;
    const from = this.version < 0 ? buffer.first : buffer.since(this.version);
    this.version = buffer.version;
    if (!pattern) return;
    const start = this.from(buffer.first);
    const stop = this.from(from);
    if (start > 0 || stop < this.matches.length) this.matches = this.matches.slice(start, stop);
    const known = this.matches.length;
    const fresh: Match[] = [];
    for (let line = from; line < buffer.end && known + fresh.length < TerminalFinder.most; line++) {
      for (const found of buffer.line(line)!.text.matchAll(pattern)) {
        if (found[0]) fresh.push({ line, from: found.index, to: found.index + found[0].length });
        if (known + fresh.length >= TerminalFinder.most) break;
      }
    }
    if (fresh.length) this.matches = this.matches.concat(fresh);
  }

  /** 从一处往后数，最近的是第几个。 */
  from(line: number, at = 0): number {
    let low = 0;
    let high = this.matches.length;
    while (low < high) {
      const middle = (low + high) >> 1;
      const match = this.matches[middle];
      if (match.line < line || (match.line === line && match.from < at)) low = middle + 1;
      else high = middle;
    }
    return low;
  }
}
