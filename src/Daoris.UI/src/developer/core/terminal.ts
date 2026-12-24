/**
 * 程序写出来的东西，按终端显示的样子一行行留着：颜色、回车覆盖、擦除、光标上下走（进度条靠它）。
 * 每一行的编号一直不变，前面的行丢掉以后，选区、查找结果和正在看的位置都还对得上。
 * 不是整屏终端：全屏程序画的界面，这里只留下文字。
 */
import { linked, restyle, type AnsiStyle } from "./ansi.ts";

/** `out` 标准输出，`error` 标准错误，`input` 人或程序敲进去的，`system` 外壳自己说的。 */
export type TerminalStream = "out" | "error" | "input" | "system";

/** 从上一段结束的地方到 `end`，画成一个样子。 */
export interface TerminalRun { end: number; style?: AnsiStyle }

/** 一行现在的样子，算上程序后来改写的。每改一次 `edition` 就往前走。 */
export class TerminalLine {
  text = "";
  runs?: TerminalRun[];
  edition = 0;
  stream: TerminalStream = "out";
  time?: number;
  /** 前后两行之间有一段输出，还没读到就没了。 */
  readonly gap: boolean;

  constructor(gap = false) { this.gap = gap; }

  private paint(from: number, to: number, style: AnsiStyle | undefined, before: number): void {
    this.edition++;
    // 绝大多数是接在行尾的，不必重排前面的。
    if (from === before) {
      const last = this.runs?.[this.runs.length - 1];
      if (last && last.style === style) last.end = to;
      else if (last || style) (this.runs ??= before ? [{ end: before }] : []).push({ end: to, style });
      return;
    }
    const next: TerminalRun[] = [];
    const add = (end: number, own?: AnsiStyle) => {
      const prior = next[next.length - 1];
      if (end <= (prior?.end ?? 0)) return;
      if (prior && prior.style === own) prior.end = end;
      else next.push({ end, style: own });
    };
    const runs = this.runs ?? (before ? [{ end: before }] : []);
    for (const run of runs) add(Math.min(run.end, from), run.style);
    add(from);
    add(to, style);
    for (const run of runs) add(Math.min(run.end, this.text.length), run.style);
    this.runs = next.length > 1 || next[0]?.style ? next : undefined;
  }

  write(at: number, piece: string, style?: AnsiStyle): void {
    const before = this.text.length;
    if (at > before) this.text += " ".repeat(at - before);
    this.text = at >= before ? this.text + piece : this.text.slice(0, at) + piece + this.text.slice(at + piece.length);
    this.paint(at, at + piece.length, style, before);
  }

  cut(at: number): void {
    if (at >= this.text.length) return;
    this.text = this.text.slice(0, at);
    this.edition++;
    const runs = this.runs?.filter((_, index, all) => (all[index - 1]?.end ?? 0) < at).map((run) => ({ ...run, end: Math.min(run.end, at) }));
    this.runs = runs?.some((run) => run.style) ? runs : undefined;
  }

  remove(at: number, count: number): void {
    if (at >= this.text.length) return;
    const rest = this.text.slice(at + count);
    const runs = this.runs ?? [{ end: this.text.length }];
    this.cut(at);
    let start = at + count;
    for (const run of runs) {
      if (run.end <= start) continue;
      this.write(this.text.length, rest.slice(start - at - count, run.end - at - count), run.style);
      start = run.end;
    }
  }
}

export interface TerminalBufferOptions {
  /** 最多留几行，默认 20 万；传 Infinity 不设限。 */
  limit?: number;
  /** 最多留多少个字符，默认一千六百万。 */
  characters?: number;
  /** 攒多少毫秒读一次、通知一次，默认 32；0 是写一次就通知一次。 */
  interval?: number;
}

/** 不写 `time` 就记下现在；明确给 `undefined` 则这几行没有时间。 */
export interface WriteOptions { stream?: TerminalStream; time?: number | undefined }

interface Piece { text: string; stream: TerminalStream; time?: number; gap?: boolean }

const CONTROL = /[\x00-\x08\x0a-\x1f\x7f]/g;
const SEQUENCE = /\x1b(?:\[([0-?]*)[ -/]*([@-~])|\]([^\x07\x1b]*)(?:\x07|\x1b\\)|[PX^_][^\x1b]*\x1b\\|[ -/]*([0-OQ-WYZ\\`-~]))/y;
// 一次读到的可能停在序列中间，剩下的等下一次。
const UNFINISHED = /\x1b(?:[ -/]*|\[[0-?]*[ -/]*|[\]PX^_][^\x07\x1b]*\x1b?)$/y;
const LONGEST = 65536;

/** 不断写入的终端内容。交给 `TerminalView` 的 `buffer`，或用 `useTerminalBuffer` 跟着它。 */
export class TerminalBuffer {
  private readonly limit: number;
  private readonly characters: number;
  private readonly interval: number;
  private queue: Piece[] = [];
  private timer: ReturnType<typeof setTimeout> | undefined;
  private kept: TerminalLine[] = [new TerminalLine()];
  private size = 0;
  private row = 0;
  private column = 0;
  /** 清屏以后从哪一行重新写起。清掉的留在上面，还能读。 */
  private screen = 0;
  private saved?: [row: number, column: number];
  // 两路输出各有各的笔和没收全的序列，交错着来也不串。
  private pens: Partial<Record<TerminalStream, AnsiStyle>> = {};
  private held: Partial<Record<TerminalStream, string>> = {};
  private now: Piece = { text: "", stream: "out" };
  private source = { text: "", start: 0 };
  private readonly listeners = new Set<() => void>();
  /** 最近几百次改动各自碰到的第一行。 */
  private touched: number[] = [];
  private lowest = 0;

  /** 还留着的第一行的编号，也就是前面丢掉了几行。 */
  first = 0;
  /** 每通知一次就往前走。 */
  version = 0;
  /** 换成另一段文字的次数。 */
  restarts = 0;
  /** 上一次重来是在前面补了更早的几行；完全换了内容就没有。 */
  shifted?: number;
  /** 来源在交过来之前就已经丢掉了开头，丢了几行说不清。 */
  cut = false;
  /** 有没有哪一行带着时间、哪一行来自标准错误。没有的不必让人选。 */
  timed = false;
  split = false;

  constructor(options: TerminalBufferOptions = {}) {
    this.limit = Math.max(1, options.limit ?? 200_000);
    this.characters = options.characters ?? 16_000_000;
    this.interval = options.interval ?? 32;
  }

  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };

  /** 最后一行的下一个编号。刚换行、还什么都没写的那一行不算。 */
  get end(): number {
    const last = this.kept[this.kept.length - 1];
    return this.first + this.kept.length - (last.text || last.gap ? 0 : 1);
  }
  get count(): number { return this.end - this.first; }
  get empty(): boolean { return this.count === 0; }

  line(number: number): TerminalLine | undefined { return this.kept[number - this.first]; }

  /** 最后一行有字的。 */
  get last(): string | undefined { return this.kept.findLast(({ text }) => text.trim())?.text.trim(); }

  /** 去掉样式的文字，全部或其中几行。没留下的那一段不算一行。 */
  text(from = this.first, to = this.end): string {
    return this.kept.slice(Math.max(0, from - this.first), Math.max(0, to - this.first)).filter(({ gap }) => !gap).map(({ text }) => text).join("\n");
  }

  /** 从 `version` 那时起，第一个可能变了的行。 */
  since(version: number): number {
    const missed = this.version - version;
    if (missed <= 0) return this.end;
    if (missed > this.touched.length) return this.first;
    return Math.max(this.first, Math.min(...this.touched.slice(-missed)));
  }

  /** 写入一段，可以在任何字符处断开，包括控制序列中间。 */
  write(text: string, options: WriteOptions = {}): void {
    this.queue.push({ text, stream: options.stream ?? "out", time: "time" in options ? options.time : Date.now() });
    if (this.interval <= 0) this.flush();
    else this.timer ??= setTimeout(() => this.flush(), this.interval);
  }

  writeLine(text: string, options?: WriteOptions): void {
    this.write(`${text}\n`, options);
  }

  /** 立刻读完攒着的，不等下一拍。 */
  flush(): void {
    clearTimeout(this.timer);
    this.timer = undefined;
    if (this.queue.length) this.changed(this.drain());
  }

  /** 读完攒着的，返回碰到的第一行。 */
  private drain(): number {
    const { queue } = this;
    this.queue = [];
    this.lowest = this.first + this.kept.length - 1;
    for (const piece of queue) this.read(piece);
    const { lowest } = this;
    this.trim();
    return lowest;
  }

  /**
   * 交来源现在留着的全部文字，`start` 是它前面已经放掉了多少个字符。只读多出来的那一截。
   * 放掉了开头的接着写；中间断了一段就标出来；前面补了更早的，已有的行往后挪；说的是另一回事就重来。
   */
  feed(text: string, start = 0): void {
    const { text: seen, start: from } = this.source;
    if (text === seen && start === from) return;
    const end = from + seen.length;
    this.source = { text, start };
    const put = (piece: string, gap = false) => this.queue.push({ text: piece, stream: "out", gap });
    if (start > end) {
      this.held = {};
      this.cut ||= !seen;
      put(text, !!seen);
    } else if (start >= from && text.startsWith(seen.slice(start - from))) put(text.slice(end - start));
    else {
      const before = seen && start <= from && text.endsWith(seen) ? this.end : undefined;
      this.reset();
      this.cut = start > 0;
      put(text);
      this.drain();
      if (before !== undefined) this.shifted = this.end - before;
      this.changed(this.first);
      return;
    }
    this.flush();
  }

  clear(): void {
    this.source = { text: "", start: 0 };
    this.reset();
    this.changed(0);
  }

  private reset(): void {
    this.queue = [];
    this.kept = [new TerminalLine()];
    this.first = this.size = this.row = this.column = this.screen = 0;
    this.saved = this.shifted = undefined;
    this.pens = {};
    this.held = {};
    this.cut = this.timed = this.split = false;
    this.restarts++;
  }

  private changed(from: number): void {
    this.version++;
    this.touched.push(from);
    if (this.touched.length > 512) this.touched.splice(0, 256);
    for (const listener of [...this.listeners]) listener();
  }

  /* ---------- 读一段 ---------- */

  private read(piece: Piece): void {
    this.now = piece;
    const { stream } = piece;
    if (piece.gap) {
      if (this.kept[this.kept.length - 1].text) this.kept.push(new TerminalLine(true), new TerminalLine());
      else this.kept.splice(-1, 1, new TerminalLine(true), new TerminalLine());
      this.row = this.screen = this.kept.length - 1;
      this.column = 0;
    }
    // 两路输出交错时各占各的行，不拼在一起。
    const at = this.kept[this.row];
    if (at.text && at.stream !== stream) this.down();
    const text = (this.held[stream] ?? "") + piece.text;
    delete this.held[stream];
    for (let from = 0; from < text.length;) {
      CONTROL.lastIndex = from;
      const next = CONTROL.exec(text)?.index ?? text.length;
      if (next > from) this.put(text.slice(from, next));
      if (next === text.length) break;
      from = next + 1;
      const code = text.charCodeAt(next);
      if (code === 10) { this.stamp(); this.down(); }
      else if (code === 13) this.column = 0;
      else if (code === 8) this.column = Math.max(0, this.column - 1);
      else if (code === 27) {
        SEQUENCE.lastIndex = UNFINISHED.lastIndex = next;
        const found = SEQUENCE.exec(text);
        if (found) {
          from = SEQUENCE.lastIndex;
          this.follow(found);
        } else if (text.length - next < LONGEST && UNFINISHED.test(text)) {
          this.held[stream] = text.slice(next);
          break;
        }
      }
    }
  }

  /** 光标所在的行。拿它就是要改它，所以记下最前面碰到哪一行。 */
  private get current(): TerminalLine {
    this.lowest = Math.min(this.lowest, this.first + this.row);
    return this.kept[this.row];
  }

  private stamp(): TerminalLine {
    const line = this.current;
    if (line.text) return line;
    line.stream = this.now.stream;
    line.time = this.now.time;
    this.timed ||= line.time !== undefined;
    this.split ||= line.stream === "error";
    return line;
  }

  private put(piece: string): void {
    const line = this.stamp();
    const before = line.text.length;
    line.write(this.column, piece, this.pens[this.now.stream]);
    this.size += line.text.length - before;
    this.column += piece.length;
  }

  private down(count = 1): void {
    this.row += count;
    this.column = 0;
    while (this.row >= this.kept.length) this.kept.push(new TerminalLine());
  }

  private erase(from: number, to = Infinity): void {
    const line = this.current;
    const before = line.text.length;
    if (to >= before) line.cut(from);
    else if (to > from) line.write(from, " ".repeat(to - from));
    this.size += line.text.length - before;
  }

  private follow([, parameters = "", final, command, escape]: RegExpExecArray): void {
    const { stream } = this.now;
    if (command !== undefined) {
      const link = /^8;[^;]*;(.*)$/s.exec(command);
      if (link) this.pens[stream] = linked(this.pens[stream], link[1]);
      return;
    }
    if (escape === "7") this.save();
    else if (escape === "8") this.restore();
    else if (escape === "M") this.row = Math.max(this.screen, this.row - 1);
    else if (escape === "E" || escape === "D") this.down();
    else if (escape === "c") this.fresh();
    // 终端自己的开关（光标的样子、鼠标）和文字无关。
    if (final === undefined || /^[<=>?]/.test(parameters)) return;
    if (final === "m") { this.pens[stream] = restyle(this.pens[stream], parameters); return; }
    const [one = 0, two = 0] = parameters.split(";").map(Number);
    const count = Math.min(one || 1, 10_000);
    switch (final) {
      case "A": this.row = Math.max(this.screen, this.row - count); break;
      case "F": this.row = Math.max(this.screen, this.row - count); this.column = 0; break;
      case "B": case "e": { const { column } = this; this.down(Math.min(count, 500)); this.column = column; break; }
      case "E": this.down(Math.min(count, 500)); break;
      case "C": case "a": this.column += Math.min(count, 1000); break;
      case "D": this.column = Math.max(0, this.column - count); break;
      case "G": case "`": this.column = Math.min(count, 2000) - 1; break;
      case "H": case "f": this.move((one || 1) - 1, (two || 1) - 1); break;
      case "d": this.move((one || 1) - 1, this.column); break;
      case "K": this.erase(one === 0 ? this.column : 0, one === 1 ? this.column : Infinity); break;
      case "J":
        if (one > 1) this.fresh();
        else if (one === 0) {
          this.erase(this.column);
          for (let row = this.row + 1; row < this.kept.length; row++) this.size -= this.kept[row].text.length;
          this.kept.length = this.row + 1;
        }
        break;
      case "P": {
        const line = this.current;
        const before = line.text.length;
        line.remove(this.column, count);
        this.size += line.text.length - before;
        break;
      }
      case "X": this.erase(this.column, this.column + count); break;
      case "s": this.save(); break;
      case "u": this.restore(); break;
    }
  }

  private move(row: number, column: number): void {
    const target = this.screen + Math.min(row, 500);
    if (target >= this.kept.length) this.down(target - this.row);
    this.row = target;
    this.column = Math.min(column, 2000);
  }

  private save(): void { this.saved = [this.row - this.screen, this.column]; }
  private restore(): void { if (this.saved) this.move(...this.saved); }

  /** 清屏以后，从清掉的下面写起。 */
  private fresh(): void {
    this.row = this.kept.length - 1;
    if (this.kept[this.row].text) this.down();
    this.screen = this.row;
    this.column = 0;
  }

  /** 从最前面丢，一次丢一成，长输出不必每写一次都挪一遍。 */
  private trim(): void {
    if (this.kept.length <= this.limit && this.size <= this.characters) return;
    let count = Math.max(0, this.kept.length - Math.max(1, Math.floor(this.limit * 0.9)));
    let { size } = this;
    for (let row = 0; row < count; row++) size -= this.kept[row].text.length;
    while (size > this.characters * 0.9 && count < this.kept.length - 1) size -= this.kept[count++].text.length;
    count = Math.min(count, this.row, this.kept.length - 1);
    if (!count) return;
    for (let row = 0; row < count; row++) this.size -= this.kept[row].text.length;
    this.kept.splice(0, count);
    this.first += count;
    this.row -= count;
    this.screen = Math.max(0, this.screen - count);
  }
}

/** 按终端的读法读完一段已经结束的输出，只留文字。 */
export function stripAnsi(text: string): string {
  const buffer = new TerminalBuffer({ limit: Infinity, characters: Infinity, interval: 0 });
  buffer.write(text, { time: undefined });
  return buffer.text();
}
