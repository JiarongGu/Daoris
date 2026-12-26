/**
 * 语法高亮引擎：逐行、带状态、可续算。
 * 一门语言是一组状态，每个状态是一串带 y 标志的正则规则；跨行的注释、字符串和内嵌语言都由行末状态接着走。
 */
import { builtin } from "./grammars.ts";

export type TokenKind =
  | "comment" | "keyword" | "string" | "escape" | "number" | "constant" | "type" | "function" | "property"
  | "variable" | "operator" | "punctuation" | "tag" | "attribute" | "regex" | "meta" | "heading" | "strong"
  | "emphasis" | "link" | "inserted" | "deleted" | "failure" | "warning" | "success";

export interface Token { readonly from: number; readonly to: number; readonly kind: TokenKind }

export interface RuleContext { readonly line: string; readonly from: number; readonly to: number }

export interface Embed {
  /** 完整的状态名，例如 `typescript.root`。 */
  state: string;
  /** 在哪里结束内嵌，必须带 y 标志。 */
  until: RegExp;
  /** 结束后先回到本语言的这个状态。 */
  back?: string;
}

export interface Rule {
  /** 必须带 y 标志。 */
  match: RegExp;
  kind?: TokenKind | ((text: string, context: RuleContext) => TokenKind | undefined);
  /** 压入一个状态；不带点号时指本语言的状态。 */
  enter?: string;
  leave?: boolean;
  become?: string;
  embed?: (text: string) => Embed;
  /** 只在这里该出现一个值（而不是运算符）时适用，用来分辨正则、JSX 与除号、小于号。 */
  expectsValue?: boolean;
  /** 这一段之后是否已经有了一个值；不写时按种类推断。 */
  operand?: boolean;
  /** 标识符规则：除关键字外都算一个值。 */
  word?: boolean;
}

export interface GrammarState {
  rules: Rule[];
  /** 到行末自动退出，用于单行字符串。 */
  line?: boolean;
  /** 规则都不中的字符归为哪一种。 */
  plain?: TokenKind;
}

export type Grammar = Record<string, GrammarState>;

interface Guard { readonly until: RegExp; readonly base: number }

export interface LineState {
  readonly stack: readonly string[];
  readonly operand: boolean;
  readonly guards: readonly Guard[];
}

const NO_GUARDS: readonly Guard[] = [];
const NO_TOKENS: readonly Token[] = [];
const TEXT: GrammarState = { rules: [] };

/** 超过这个长度的单行不再分析，按纯文本显示。 */
const LONG_LINE = 6000;

const added = new Map<string, Grammar>();

/** 添一门语言，或换掉自带的一门。`root` 是入口状态。 */
export function registerLanguage(id: string, grammar: Grammar): void {
  if (!grammar.root) throw new Error(`The grammar ${id} has no root state`);
  added.set(id, grammar);
  resolved.clear();
}

export function hasLanguage(id: string): boolean {
  return added.has(id) || Object.hasOwn(builtin, id);
}

export function languageIds(): string[] {
  return [...new Set([...Object.keys(builtin), ...added.keys()])].sort();
}

function grammarOf(id: string): Grammar | undefined {
  return added.get(id) ?? (Object.hasOwn(builtin, id) ? builtin[id] : undefined);
}

const resolved = new Map<string, GrammarState>();

function stateOf(key: string): GrammarState {
  let state = resolved.get(key);
  if (!state) {
    const dot = key.indexOf(".");
    state = grammarOf(key.slice(0, dot))?.[key.slice(dot + 1)] ?? TEXT;
    resolved.set(key, state);
  }
  return state;
}

export function startState(language: string): LineState {
  return { stack: [`${language}.root`], operand: false, guards: NO_GUARDS };
}

function yieldsValue(kind: TokenKind | undefined, before: boolean): boolean {
  if (kind === undefined || kind === "comment") return before;
  return kind !== "keyword" && kind !== "operator" && kind !== "punctuation";
}

export function tokenizeLine(line: string, state: LineState): { tokens: readonly Token[]; state: LineState } {
  if (line.length > LONG_LINE) return { tokens: NO_TOKENS, state };
  let stack: readonly string[] = state.stack;
  let operand = state.operand;
  let guards = state.guards;
  const tokens: { from: number; to: number; kind: TokenKind }[] = [];
  let at = 0;
  let still = 0;

  const emit = (from: number, to: number, kind: TokenKind | undefined) => {
    if (!kind || to <= from) return;
    const last = tokens[tokens.length - 1];
    if (last && last.kind === kind && last.to === from) last.to = to;
    else tokens.push({ from, to, kind });
  };

  while (at < line.length) {
    for (let index = 0; index < guards.length; index++) {
      const guard = guards[index];
      guard.until.lastIndex = at;
      if (!guard.until.test(line)) continue;
      stack = stack.slice(0, guard.base);
      guards = guards.slice(0, index);
      break;
    }

    const key = stack[stack.length - 1];
    const current = stateOf(key);
    let hit = false;
    for (const rule of current.rules) {
      if (rule.expectsValue && operand) continue;
      rule.match.lastIndex = at;
      const found = rule.match.exec(line);
      if (!found) continue;
      const text = found[0];
      // 零宽规则只为换状态；连着几次不前进就跳过，免得语法写错时转圈。
      if (text.length === 0 && ++still > 6) continue;
      if (text.length > 0) still = 0;
      const to = at + text.length;
      const kind = typeof rule.kind === "function" ? rule.kind(text, { line, from: at, to }) : rule.kind;
      emit(at, to, kind ?? (rule.word ? undefined : current.plain));
      operand = rule.operand ?? (rule.word ? kind !== "keyword" : yieldsValue(kind, operand));

      const own = key.slice(0, key.indexOf(".") + 1);
      const full = (name: string) => name.includes(".") ? name : own + name;
      if ((rule.leave || rule.become || rule.embed) && stack.length > 1) stack = stack.slice(0, -1);
      if (rule.become) stack = [...stack, full(rule.become)];
      if (rule.enter) stack = [...stack, full(rule.enter)];
      if (rule.embed) {
        const inner = rule.embed(text);
        // 根状态里的内嵌（Markdown 围栏）刚才没有退出，层数照旧。
        if (inner.back) stack = [...stack, full(inner.back)];
        guards = [...guards, { until: inner.until, base: stack.length }];
        stack = [...stack, inner.state];
        operand = false;
      }
      at = to;
      hit = true;
      break;
    }
    if (!hit) {
      emit(at, at + 1, current.plain);
      if (line.charCodeAt(at) > 32) operand = false;
      at += 1;
      still = 0;
    }
  }

  while (stack.length > 1 && stateOf(stack[stack.length - 1]).line) stack = stack.slice(0, -1);
  return { tokens, state: { stack, operand, guards } };
}

/** 一份文本的高亮，按需往下算，算过的不重来。 */
export class Highlighter {
  readonly lines: readonly string[];
  readonly language: string;
  /** 已算完的行数。 */
  ready = 0;
  /** 画面要到哪一行；后台据此补算。 */
  wanted = 0;
  private tokens: (readonly Token[])[] = [];
  private state: LineState;
  private states: LineState[] = [];

  constructor(lines: readonly string[], language: string, previous?: Highlighter | null) {
    this.lines = lines;
    this.language = language;
    this.state = startState(language);
    if (!previous || previous.language !== language) return;
    // 流式追加时，前面没变的行直接沿用。
    const most = Math.min(previous.ready, lines.length);
    let same = 0;
    while (same < most && previous.lines[same] === lines[same]) same++;
    if (same === 0) return;
    this.tokens = previous.tokens.slice(0, same);
    this.states = previous.states.slice(0, same);
    this.state = same < previous.ready ? previous.states[same] : previous.state;
    this.ready = same;
  }

  advance(to: number, budget = Infinity): void {
    const end = Math.min(to, this.lines.length);
    const until = budget === Infinity ? Infinity : performance.now() + budget;
    while (this.ready < end) {
      this.states[this.ready] = this.state;
      const result = tokenizeLine(this.lines[this.ready], this.state);
      this.tokens[this.ready] = result.tokens;
      this.state = result.state;
      this.ready++;
      if (until !== Infinity && this.ready % 64 === 0 && performance.now() > until) return;
    }
  }

  /** 离已算完的地方不远就当场算；太远则先给纯文本，记下来留给后台。 */
  at(index: number, reach = 1500): readonly Token[] {
    if (index >= this.ready) {
      if (index - this.ready > reach) {
        if (index + 1 > this.wanted) this.wanted = index + 1;
        return NO_TOKENS;
      }
      this.advance(index + 1);
    }
    return this.tokens[index] ?? NO_TOKENS;
  }
}

export function highlightLines(value: readonly string[], language: string): (readonly Token[])[] {
  const source = new Highlighter(value, language);
  source.advance(value.length);
  return value.map((_, index) => source.at(index));
}
