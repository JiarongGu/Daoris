/**
 * 读一份输出读到了哪里：看着哪一段、跟不跟着新来的、在找什么、选了什么、收起了哪几组。
 * 它不握着任何元素，离开这一页再回来，还是离开时的样子。
 */
import { severityOf } from "./paths.ts";
import type { Match, SearchQuery } from "./search.ts";
import { TerminalFinder } from "./terminal-find.ts";
import { before, TerminalRows, type TerminalPlace, type TerminalRow, type TerminalSpan } from "./terminal-rows.ts";
import { TerminalBuffer } from "./terminal.ts";

/** 画输出的那块地方：它自己的大小，和一行、一列的大小，都是像素。`wide` 是一个汉字实际多宽，`edge` 是上下的留白。 */
export interface TerminalRoom { width: number; height: number; row: number; column: number; wide: number; edge: number }

/** `problems` 只留错误与警告，`error-stream` 只留标准错误。 */
export type TerminalFilter = "all" | "problems" | "error-stream";

/** 日志里自己分的一组，从标题那一行到 `end` 之前。还没说到此为止的，`end` 是无穷。 */
export interface TerminalGroup { line: number; title: string; end: number }

export interface TerminalMark { from: number; to: number; kind: "found" | "current" | "selected" }

export interface TerminalReadingOptions {
  /** 一开始就跟着最新一行，默认跟。 */
  follow?: boolean;
  /** 长行折下来，默认折。 */
  wrap?: boolean;
}

const WORD = /[\p{L}\p{N}_$@%+~#./\\:-]/u;
const GROUP = /^(?:::group::|##\[group\])(.*)$/;
/** 不折行时一行也只排这么宽：再长，一屏就画不动了。 */
const LONGEST = 2000;
/** 画面上下多画几行，滚得快时已经在那里；每次挪这么多行，小步滚动不必重画。 */
const MARGIN = 16;
const STRIDE = 8;
/** 只看匹配的行时，前后各留两行，孤零零一句看不出来由。 */
const NEAR = 2;

export class TerminalReading {
  readonly buffer: TerminalBuffer;
  readonly rows: TerminalRows;
  readonly finder: TerminalFinder;
  private readonly listeners = new Set<() => void>();
  private release?: () => void;
  private revision = 0;
  private version = -1;
  private restarts: number;
  /** 停下来看时输出写到了哪里。一直跟着的人没有新行可数。 */
  private marked?: number;
  private fits = 0;
  private drawn: [number, number] = [0, 0];
  private wanted?: TerminalPlace;
  private closed = new Set<number>();
  private opened = new Set<number>();

  room: TerminalRoom = { width: 0, height: 0, row: 0, column: 0, wide: 0, edge: 0 };
  /** 滚到了哪里，像素。 */
  top = 0;
  /** 画面被放到了哪里。它自己引起的滚动事件不当成人滚的。 */
  placed = -1;
  following: boolean;
  wrap: boolean;
  expanded = false;
  finding = false;
  /** 每次要求查找都加一，查找条据此重新聚焦。 */
  asked = 0;
  current?: Match;
  selection?: { anchor: TerminalPlace; focus: TerminalPlace };
  /** 刚跳到的那一行。 */
  aimed?: number;
  filter: TerminalFilter = "all";
  onlyMatches = false;
  groups: TerminalGroup[] = [];
  /** 说出了错的行。 */
  problems: number[] = [];

  constructor(buffer = new TerminalBuffer({ interval: 0 }), { follow = true, wrap = true }: TerminalReadingOptions = {}) {
    this.buffer = buffer;
    this.rows = new TerminalRows(buffer);
    this.finder = new TerminalFinder(buffer);
    this.following = follow;
    this.wrap = wrap;
    this.restarts = buffer.restarts;
    // 还没量过大小以前先按最宽排，头一次画就有字。
    this.rows.resize(LONGEST);
    this.sync();
  }

  /** 有人看着时才跟着输出走，没人看就不占着它。 */
  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    this.release ??= this.buffer.subscribe(this.sync);
    this.sync();
    return () => {
      this.listeners.delete(listener);
      if (this.listeners.size) return;
      this.release?.();
      this.release = undefined;
    };
  };
  readonly snapshot = (): number => this.revision;

  private paint(): void {
    this.drawn = this.visible;
    this.revision++;
    for (const listener of [...this.listeners]) listener();
  }

  /** 交来现在的全部文字，见 `TerminalBuffer.feed`。 */
  feed(text: string, start?: number): void {
    this.buffer.feed(text, start);
    this.sync();
  }

  /** 赶上输出现在的样子。 */
  readonly sync = (): void => {
    const { buffer, rows } = this;
    if (this.version === buffer.version) return;
    const { row } = this.room;
    const number = this.crownNumber;
    let held = this.following ? undefined : rows.locate(number);
    const slip = this.top - (number - rows.top) * row;
    let from = this.version < 0 ? buffer.first : buffer.since(this.version);
    if (this.restarts !== buffer.restarts) {
      const { shifted } = buffer;
      this.restarts = buffer.restarts;
      from = buffer.first;
      this.moved(shifted);
      if (shifted === undefined) { this.top = 0; held = undefined; } else if (held) held = { ...held, line: held.line + shifted };
    }
    this.version = buffer.version;
    this.scan(from);
    this.finder.sync();
    this.arrange();
    rows.sync();
    const { selection, current } = this;
    const out = (line: number) => line < buffer.first || line >= buffer.end;
    if (selection && (out(selection.anchor.line) || out(selection.focus.line))) this.selection = undefined;
    if (current && out(current.line)) this.current = undefined;
    if (this.marked !== undefined) this.marked = Math.min(this.marked, buffer.end);
    // 眼前的内容不动，不管前面丢了几行、补了几行。
    if (held) this.top = Math.max(0, (rows.rowOf(Math.max(held.line, buffer.first), held.part) - rows.top) * row + slip);
    this.settle();
    this.paint();
  };

  /** 换了内容，记着的位置全部作废；只是前面补了几行，就跟着挪。 */
  private moved(by: number | undefined): void {
    this.problems = [];
    this.groups = [];
    this.opened.clear();
    if (by === undefined) {
      this.selection = this.current = this.marked = this.aimed = undefined;
      this.closed.clear();
      return;
    }
    const later = (place: TerminalPlace): TerminalPlace => ({ line: place.line + by, at: place.at });
    if (this.selection) this.selection = { anchor: later(this.selection.anchor), focus: later(this.selection.focus) };
    if (this.current) this.current = { ...this.current, line: this.current.line + by };
    if (this.marked !== undefined) this.marked += by;
    if (this.aimed !== undefined) this.aimed += by;
    this.closed = new Set([...this.closed].map((line) => line + by));
  }

  /** 从变了的那一行起，重认哪几行说了错、哪几行是一组。 */
  private scan(from: number): void {
    const { buffer } = this;
    const kept = (line: number) => line >= buffer.first && line < from;
    if (this.problems.length && !(kept(this.problems[0]) && kept(this.problems[this.problems.length - 1]))) this.problems = this.problems.filter(kept);
    if (this.groups.some(({ line }) => !kept(line))) this.groups = this.groups.filter(({ line }) => kept(line));
    const last = this.groups[this.groups.length - 1];
    if (last && last.end > from) last.end = Infinity;
    const problems: number[] = [];
    for (let line = from; line < buffer.end; line++) {
      const { text, stream } = buffer.line(line)!;
      if ((stream === "out" || stream === "error") && severityOf(text) === "error") problems.push(line);
      // 绝大多数行的第一个字符就排除了，不必跑正则。
      const mark = text.charCodeAt(0);
      if (mark !== 58 && mark !== 35) continue;
      const start = GROUP.exec(text);
      const open = this.groups[this.groups.length - 1];
      if (start) {
        if (open?.end === Infinity) open.end = line;
        this.groups.push({ line, title: start[1].trim(), end: Infinity });
      } else if (open?.end === Infinity && /^(?:::endgroup::|##\[endgroup\])/.test(text)) open.end = line + 1;
    }
    if (problems.length) this.problems = this.problems.concat(problems);
  }

  /* ---------- 筛选与收起 ---------- */

  get filtering(): boolean { return this.filter !== "all" || (this.finding && this.onlyMatches && !!this.finder.query.text && !this.finder.problem); }

  private arrange(): void {
    const { buffer, filter, finder } = this;
    const { first, end } = buffer;
    if (!this.filtering) {
      const groups = this.groups.filter(({ line }) => this.closed.has(line));
      if (!groups.length) return this.rows.fold(undefined);
      const shape = new Int32Array(end - first).fill(1);
      for (const group of groups) shape.fill(0, group.line + 1 - first, Math.min(group.end, end) - first);
      return this.rows.fold(shape);
    }
    const found = this.finding && this.onlyMatches && finder.query.text && !finder.problem ? new Set(finder.matches.map(({ line }) => line)) : undefined;
    const shape = new Int32Array(end - first);
    for (let line = first; line < end; line++) {
      const { text, stream } = buffer.line(line)!;
      const wanted = (!found || found.has(line)) && (filter === "all" || (filter === "problems" ? stream !== "input" && stream !== "system" && !!severityOf(text) : stream === "error"));
      if (wanted) shape.fill(1, Math.max(0, line - first - NEAR), line - first + NEAR + 1);
    }
    for (let index = 0; index < shape.length;) {
      if (shape[index]) { index++; continue; }
      const from = index;
      while (index < shape.length && !shape[index]) index++;
      if (this.opened.has(from + first)) shape.fill(1, from, index);
      else shape[from] = from - index;
    }
    this.rows.fold(shape);
  }

  /** 换一种排法，最上面那一行留在原处。 */
  private again(change: () => void): void {
    const { rows } = this;
    const { row } = this.room;
    const number = this.crownNumber;
    const crown = row ? rows.at(number) : undefined;
    const slip = this.top - (number - rows.top) * row;
    change();
    this.arrange();
    rows.sync();
    if (crown && !this.following) this.top = Math.max(0, (rows.find({ line: crown.line, at: crown.from }) - rows.top) * this.room.row + slip);
    this.settle();
  }

  show(filter: TerminalFilter): void {
    this.again(() => { this.filter = filter; this.opened.clear(); });
    this.paint();
  }
  showMatches(only: boolean): void {
    this.again(() => { this.onlyMatches = only; this.opened.clear(); });
    if (this.current) this.reveal({ line: this.current.line, at: this.current.from });
    this.paint();
  }
  /** 把收着的几行放出来。 */
  open(line: number): void {
    this.again(() => this.opened.add(line));
    this.paint();
  }
  isClosed(line: number): boolean { return this.closed.has(line); }
  turn(line: number): void {
    this.again(() => { if (!this.closed.delete(line)) this.closed.add(line); });
    this.paint();
  }
  /** 要看的一行若是收着，就放出来。 */
  private uncover(line: number): void {
    if (this.rows.shows(line)) return;
    this.again(() => {
      for (const group of this.groups) if (line > group.line && line < group.end) this.closed.delete(group.line);
      if (this.filtering) { this.filter = "all"; this.onlyMatches = false; }
    });
  }

  /* ---------- 位置 ---------- */

  /** 最上面能看到的那一行，排在第几。 */
  private get crownNumber(): number {
    const { row, edge } = this.room;
    return this.rows.top + (row ? Math.max(0, Math.floor((this.top - edge) / row)) : 0);
  }

  /** 最多能滚到哪里。 */
  get foot(): number {
    const { row, height, edge } = this.room;
    return Math.max(0, this.rows.count * row + edge * 2 - height);
  }
  private settle(): void { this.top = this.following ? this.foot : Math.min(this.top, this.foot); }

  /** 停下来看以后又来了多少行。 */
  get unread(): number { return this.following || this.marked === undefined ? 0 : Math.max(0, this.buffer.end - this.marked); }

  measure(room: TerminalRoom, columns: number): void {
    const { room: old, rows } = this;
    this.fits = columns;
    const width = this.wrap ? Math.max(8, columns) : LONGEST;
    if (width === rows.width && (Object.keys(room) as (keyof TerminalRoom)[]).every((name) => room[name] === old[name])) return;
    const crown = old.row ? rows.at(this.crownNumber) : undefined;
    const slip = this.top - (this.crownNumber - rows.top) * old.row;
    this.room = room;
    if (width !== rows.width) rows.resize(width);
    // 换了宽度或字号，最上面还是那几个字。
    if (crown) this.top = (rows.find({ line: crown.line, at: crown.from }) - rows.top) * room.row + slip;
    this.settle();
    if (this.wanted) this.reveal(this.wanted);
    this.paint();
  }

  /** 要画的行，按编号。 */
  get visible(): [from: number, to: number] {
    const { row, height } = this.room;
    const { top, end } = this.rows;
    if (!row) return [top, Math.min(end, top + 60)];
    const first = this.crownNumber - top;
    const last = first + Math.ceil(height / row) + 1;
    return [top + Math.max(0, Math.floor((first - MARGIN) / STRIDE) * STRIDE), Math.min(end, top + Math.ceil((last + MARGIN) / STRIDE) * STRIDE)];
  }

  /** 人滚了一下。滚到底就又跟着走，停在别处，输出就在眼前不动。 */
  scrolled(top: number): void {
    if (Math.abs(top - this.placed) < 1) return;
    this.placed = this.top = top;
    const was = this.following;
    this.follow(this.foot - top < Math.max(4, this.room.row / 2), true);
    const [from, to] = this.visible;
    if (was !== this.following || from !== this.drawn[0] || to !== this.drawn[1]) this.paint();
  }

  follow(on: boolean, quiet = false): void {
    if (this.following && !on) this.marked = this.buffer.end;
    this.following = on;
    if (quiet) return;
    if (on) this.aimed = undefined;
    this.settle();
    this.paint();
  }

  setWrap(wrap: boolean): void {
    this.wrap = wrap;
    this.measure(this.room, this.fits);
    this.paint();
  }
  expand(expanded: boolean): void {
    this.expanded = expanded;
    this.paint();
  }

  /** 把一处放进画面，离顶三分之一；已经好好地在里面就不动。 */
  private reveal(place: TerminalPlace): void {
    const { row, height } = this.room;
    this.wanted = row ? undefined : place;
    this.uncover(place.line);
    if (!row) { this.follow(false, true); return; }
    const at = (this.rows.find(place) - this.rows.top) * row;
    if (at < this.top + row || at > this.top + height - row * 2) {
      this.follow(false, true);
      this.top = Math.max(0, Math.min(this.foot, at - height / 3));
    }
    else if (this.following && this.foot > 0) this.follow(false, true);
  }

  /** 去第几行，按编号。 */
  go(line: number): void {
    if (line < this.buffer.first || line >= this.buffer.end) return;
    this.aimed = line;
    this.reveal({ line, at: 0 });
    this.paint();
  }

  /** 去画面上的第几行，点标尺时用。 */
  goRow(index: number): void {
    const row = this.rows.at(this.rows.top + index);
    if (row) this.go(row.line);
  }

  /** 往前或往后一处错误，到头就绕回。返回是第几处，从 1 起。 */
  stepProblem(way: 1 | -1): number {
    const { problems } = this;
    if (!problems.length) return 0;
    const from = this.aimed ?? this.rows.locate(this.crownNumber)?.line ?? 0;
    const near = this.aimed === undefined ? 0 : way;
    const at = way > 0 ? problems.findIndex((line) => line >= from + near) : problems.findLastIndex((line) => line <= from + near);
    const next = at < 0 ? (way > 0 ? 0 : problems.length - 1) : at;
    this.go(problems[next]);
    return next + 1;
  }

  /* ---------- 查找 ---------- */

  /** 打开或关上查找。给了 `seed`，或选了一行里的几个字，就找它。 */
  find(open: boolean, seed = open ? this.seed : undefined): void {
    const only = this.onlyMatches;
    this.again(() => { this.finding = open; if (!open) this.onlyMatches = false; });
    if (open) {
      this.asked++;
      if (seed) this.ask({ text: seed, regex: false });
      else if (this.finder.query.text) this.ask({});
    } else {
      if (only && this.current) this.reveal({ line: this.current.line, at: this.current.from });
      this.current = undefined;
    }
    this.paint();
  }
  private get seed(): string | undefined {
    const { span } = this;
    return span && span.from.line === span.to.line && span.to.at - span.from.at < 200 ? this.text(span) : undefined;
  }

  /** 改一部分要找的。从正看着的地方找起，后面没有就退回最近的一处。 */
  ask(part: Partial<SearchQuery>): void {
    const { finder } = this;
    const crown = this.rows.at(this.crownNumber);
    const here = this.current ? { line: this.current.line, at: this.current.from } : this.span?.from ?? { line: crown?.line ?? 0, at: crown?.from ?? 0 };
    finder.ask({ ...finder.query, ...part });
    this.current = undefined;
    if (this.onlyMatches) this.again(() => this.opened.clear());
    this.choose(Math.min(finder.from(here.line, here.at), finder.matches.length - 1));
  }

  step(by: 1 | -1): void {
    const { finder, current } = this;
    if (finder.matches.length) this.choose((current ? finder.from(current.line, current.from) : by > 0 ? -1 : 0) + by);
  }

  private choose(at: number): void {
    const { matches } = this.finder;
    this.current = matches.length ? matches[(at + matches.length) % matches.length] : undefined;
    if (this.current) this.reveal({ line: this.current.line, at: this.current.from });
    this.paint();
  }

  /** 现在是第几处，从 0 起；没有为 -1。 */
  get position(): number { return this.current ? this.finder.from(this.current.line, this.current.from) : -1; }

  /* ---------- 选择 ---------- */

  /** 选了的文字，前面的在前；两头在同一处就是没选。 */
  get span(): TerminalSpan | undefined {
    if (!this.selection) return undefined;
    const { anchor, focus } = this.selection;
    return before(anchor, focus) ? { from: anchor, to: focus } : before(focus, anchor) ? { from: focus, to: anchor } : undefined;
  }

  select(anchor?: TerminalPlace, focus = anchor): void {
    this.selection = anchor && focus ? { anchor, focus } : undefined;
    this.paint();
  }
  selectAll(): void {
    const { first, end } = this.buffer;
    if (end > first) this.select({ line: first, at: 0 }, { line: end - 1, at: this.buffer.line(end - 1)!.text.length });
  }

  lineSpan(line: number): TerminalSpan {
    const from = { line, at: 0 };
    return { from, to: line + 1 < this.buffer.end ? { line: line + 1, at: 0 } : { line, at: this.buffer.line(line)?.text.length ?? 0 } };
  }
  wordSpan({ line, at }: TerminalPlace): TerminalSpan {
    const text = this.buffer.line(line)?.text ?? "";
    let from = Math.min(at, Math.max(0, text.length - 1));
    const kind = WORD.test(text[from] ?? "");
    let to = from;
    while (from > 0 && WORD.test(text[from - 1]) === kind) from--;
    while (to < text.length && WORD.test(text[to]) === kind) to++;
    return { from: { line, at: from }, to: { line, at: to } };
  }

  /** 用键盘挪选区的一头，并让它留在画面里。 */
  extend(key: string): void {
    const { buffer, selection } = this;
    const crown = this.rows.at(this.crownNumber);
    const from = selection?.focus ?? (crown && { line: crown.line, at: crown.from });
    if (!from) return;
    const length = (line: number) => buffer.line(line)?.text.length ?? 0;
    let { line, at } = from;
    switch (key) {
      case "ArrowLeft": if (at > 0) at--; else if (line > buffer.first) at = length(--line); break;
      case "ArrowRight": if (at < length(line)) at++; else if (line < buffer.end - 1) { line++; at = 0; } break;
      case "ArrowUp": if (line > buffer.first) line--; else at = 0; break;
      case "ArrowDown": if (line < buffer.end - 1) line++; else at = length(line); break;
      case "Home": at = 0; break;
      case "End": at = length(line); break;
    }
    const focus = { line, at: Math.min(at, length(line)) };
    this.selection = { anchor: selection?.anchor ?? from, focus };
    this.reveal(focus);
    this.paint();
  }

  /** 全部文字，或其中一段。按读到的样子，折下来的行不多出换行。 */
  text(span?: TerminalSpan): string {
    if (!span) return this.buffer.text();
    const { from, to } = span;
    const lines: string[] = [];
    for (let number = from.line; number <= to.line; number++) {
      const line = this.buffer.line(number);
      if (line && !line.gap) lines.push(line.text.slice(number === from.line ? from.at : 0, number === to.line ? to.at : undefined));
    }
    return lines.join("\n");
  }

  /** 画面上的一行里标着什么：找到的、正看着的那一处，和选中的。 */
  marks({ line, from, to }: TerminalRow): TerminalMark[] {
    const marks: TerminalMark[] = [];
    const { finder, current, span } = this;
    if (this.finding) for (let index = finder.from(line); index < finder.matches.length; index++) {
      const match = finder.matches[index];
      if (match.line !== line || match.from >= to) break;
      if (match.to > from) marks.push({ from: match.from, to: match.to, kind: current?.line === line && current.from === match.from ? "current" : "found" });
    }
    if (span && span.from.line <= line && span.to.line >= line) {
      const start = span.from.line === line ? span.from.at : 0;
      const end = span.to.line === line ? span.to.at : Infinity;
      if (end > from && start < to) marks.push({ from: start, to: end, kind: "selected" });
    }
    return marks;
  }
}
