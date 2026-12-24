/** 把一行行输出排成画面上的行。每一行一样高、断在哪里自己算，所以不用量就知道总高，也知道第几万行在哪里。 */
import { cells } from "./text.ts";
import type { TerminalBuffer, TerminalLine } from "./terminal.ts";

/** 输出里的一处：第几行、前面有几个字。 */
export interface TerminalPlace { line: number; at: number }
export interface TerminalSpan { from: TerminalPlace; to: TerminalPlace }
/** 画面上的一行：一行输出里排在这里的一截。`hidden` 是从这行起收着没显示的行数。 */
export interface TerminalRow { line: number; from: number; to: number; hidden?: number }

export const before = (a: TerminalPlace, b: TerminalPlace): boolean => a.line < b.line || (a.line === b.line && a.at < b.at);

const PLAIN = /^[\x20-\x7e]*$/;
// 中文里不放在行首、行尾的标点。
const CLOSING = new Set("，。、；：？！）》」』】〉”’…—％％·");
const OPENING = new Set("（《「『【〈“‘");

/** 排成 `width` 列宽时，每一截从第几个字开始。附近有空格就断在空格后面，没有就写满再断。 */
export function breaks(text: string, width: number): number[] {
  const rows = [0];
  if (PLAIN.test(text)) {
    for (let at = 0; text.length - at > width;) {
      const space = text.slice(at, at + width + 1).lastIndexOf(" ");
      at += space > width / 2 ? space + 1 : width;
      if (at < text.length) rows.push(at);
    }
    return rows;
  }
  let start = 0;
  let taken = 0;
  let chance = 0;
  for (let at = 0; at < text.length;) {
    const code = text.codePointAt(at)!;
    const wide = code === 9 ? 8 - (taken % 8) : cells(code);
    // 写满以后的空格挂在行尾外面，不另起一行。
    if (taken + wide > width && at > start && code !== 32) {
      start = chance - start > (at - start) / 2 ? chance : at;
      rows.push(start);
      at = chance = start;
      taken = 0;
      continue;
    }
    taken += wide;
    at += code > 0xffff ? 2 : 1;
    if (code === 32 || code === 9 || (wide === 2 && !CLOSING.has(text[at]) && !OPENING.has(text[at - 1]))) chance = at;
  }
  if (rows.length > 1 && rows[rows.length - 1] >= text.length) rows.pop();
  return rows;
}

const GROUP_END = /^(?:::endgroup::|##\[endgroup\])/;
/** 只说「这一组到此为止」的行，不占地方。 */
const endsGroup = (text: string): boolean => (text.charCodeAt(0) === 58 || text.charCodeAt(0) === 35) && GROUP_END.test(text);

const SINGLE = [0];
const NONE: number[] = [];

/** 整份输出排成的行，跟着输出一起长。只重排变了的行；前面的行丢掉以后，留下的行编号不变。 */
export class TerminalRows {
  private readonly buffer: TerminalBuffer;
  private version = -1;
  private first = 0;
  /** 每一行输出从画面上的第几行开始，末尾多一个是全部排完的地方。 */
  private starts = [0];
  /** 有筛选或收起时每行怎么排：1 照常，0 不出现，负数是从这行起收着几行。 */
  private shape?: Int32Array;
  private readonly set = new WeakMap<TerminalLine, { edition: number; width: number; rows: number[] }>();
  /** 一行排多少列。 */
  width = 0;

  constructor(buffer: TerminalBuffer) { this.buffer = buffer; }

  get top(): number { return this.starts[0]; }
  get end(): number { return this.starts[this.starts.length - 1]; }
  get count(): number { return this.end - this.top; }

  resize(width: number): void {
    if (width === this.width) return;
    this.width = width;
    this.version = -1;
    this.sync();
  }

  /** 换一种筛选或收起的样子。给的是现在留着的每一行，从第一行起。 */
  fold(shape: Int32Array | undefined): void {
    if (!shape && !this.shape) return;
    this.shape = shape;
    this.version = -1;
  }

  sync(): void {
    const { buffer } = this;
    if (!this.width || this.version === buffer.version) return;
    let from = this.version < 0 ? buffer.first : buffer.since(this.version);
    if (this.version < 0 || buffer.first < this.first) {
      this.starts = [0];
      this.first = from = buffer.first;
    } else if (buffer.first > this.first) {
      this.starts.splice(0, Math.min(buffer.first - this.first, this.starts.length - 1));
      this.first = buffer.first;
    }
    this.version = buffer.version;
    from = Math.min(Math.max(from, this.first), this.first + this.starts.length - 1);
    this.starts.length = from - this.first + 1;
    let row = this.end;
    for (let line = from; line < buffer.end; line++) this.starts.push(row += this.tall(line));
  }

  private tall(line: number): number {
    const shape = this.shape?.[line - this.first] ?? 1;
    return shape > 0 ? this.of(this.buffer.line(line)!).length : shape && 1;
  }

  private of(line: TerminalLine): number[] {
    const { text, edition } = line;
    if (text.length * 2 <= this.width && !text.includes("\t")) return endsGroup(text) ? NONE : SINGLE;
    const known = this.set.get(line);
    if (known?.edition === edition && known.width === this.width) return known.rows;
    const rows = endsGroup(text) ? NONE : breaks(text, this.width);
    this.set.set(line, { edition, width: this.width, rows });
    return rows;
  }

  /** 画面上的第几行落在哪一行输出的第几截。只看上次排好的，输出这时已经变了也能问。 */
  locate(number: number): { line: number; part: number } | undefined {
    if (!this.count) return undefined;
    const row = Math.max(this.top, Math.min(this.end - 1, number));
    let low = 0;
    let high = this.starts.length - 1;
    while (high - low > 1) {
      const middle = (low + high) >> 1;
      if (this.starts[middle] <= row) low = middle;
      else high = middle;
    }
    return { line: this.first + low, part: row - this.starts[low] };
  }

  /** 一行输出的第几截排在画面上的第几行。没有出现的，算在它前面。 */
  rowOf(line: number, part = 0): number {
    const index = Math.max(0, Math.min(this.starts.length - 2, line - this.first));
    return Math.min(this.starts[index] + Math.max(0, part), Math.max(this.starts[index], (this.starts[index + 1] ?? 0) - 1));
  }

  shows(line: number): boolean {
    const index = line - this.first;
    return index >= 0 && this.starts[index + 1] > this.starts[index] && (this.shape?.[index] ?? 1) > 0;
  }

  /** 画面上的第几行，或离它最近的一行。 */
  at(number: number): TerminalRow | undefined {
    const spot = this.locate(number);
    if (!spot) return undefined;
    const shape = this.shape?.[spot.line - this.first] ?? 1;
    if (shape < 0) return { line: spot.line, from: 0, to: 0, hidden: -shape };
    const line = this.buffer.line(spot.line)!;
    const rows = this.of(line);
    return { line: spot.line, from: rows[spot.part] ?? 0, to: rows[spot.part + 1] ?? line.text.length };
  }

  /** 一处文字排在画面上的第几行。 */
  find({ line, at }: TerminalPlace): number {
    const kept = this.shows(line) ? this.buffer.line(line) : undefined;
    if (!kept) return this.rowOf(line);
    const rows = this.of(kept);
    let part = rows.length - 1;
    while (part > 0 && rows[part] > at) part--;
    return this.rowOf(line, part);
  }
}
