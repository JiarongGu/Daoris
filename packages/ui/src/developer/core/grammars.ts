/** 自带语言的语法。只求读得清楚，不求编译器那样分毫不差。 */
import type { Embed, Grammar, GrammarState, Rule, RuleContext, TokenKind } from "./highlight.ts";
import { normalLanguage } from "./language.ts";

const SPACE: Rule = { match: /\s+/y };
const CLOSE: Rule = { match: /[)\]]/y, kind: "punctuation", operand: true };
const PUNCTUATION: Rule = { match: /[{}(\[;,.]/y, kind: "punctuation" };
const OPERATOR: Rule = { match: /[=!<>+\-*/%&|^~?:]+/y, kind: "operator" };
const NUMBER: Rule = {
  match: /(?:0[xX][\da-fA-F_]+|0[bB][01_]+|0[oO][0-7_]+|(?:\d[\d_]*)?\.?\d[\d_]*(?:[eE][+-]?\d+)?)[a-zA-Z%]*/y,
  kind: "number",
};
const ESCAPE: Rule = { match: /\\(?:u\{[\da-fA-F]+\}|u[\da-fA-F]{4}|x[\da-fA-F]{2}|.|$)/y, kind: "escape" };

type Words = Map<string, TokenKind>;

function table(groups: Partial<Record<TokenKind, string>>, fold = false): Words {
  const words: Words = new Map();
  for (const kind of Object.keys(groups) as TokenKind[]) {
    for (const word of groups[kind]!.split(/\s+/)) if (word) words.set(fold ? word.toLowerCase() : word, kind);
  }
  return words;
}

function following({ line, to }: RuleContext): string {
  let at = to;
  while (at < line.length && (line[at] === " " || line[at] === "\t")) at++;
  return line[at] ?? "";
}

function word(words: Words, options: { fold?: boolean; capitals?: boolean; labels?: boolean; match?: RegExp } = {}): Rule {
  const { fold = false, capitals = true, labels = false } = options;
  return {
    match: options.match ?? /[A-Za-z_$\u00a1-\uffff][\w$\u00a1-\uffff]*/y,
    word: true,
    kind: (text, context) => {
      const next = following(context);
      if (context.line[context.from - 1] === "." && context.line[context.from - 2] !== ".") {
        return next === "(" ? "function" : "property";
      }
      const known = words.get(fold ? text.toLowerCase() : text);
      // `type: "x"` 里的 type 是属性名；`ok ? null : x` 里的 null 仍是常量。
      const label = labels && next === ":" && known !== "constant" && text !== "default" && text !== "case";
      if (known && !label) return known;
      if (next === "(") return "function";
      if (labels && next === ":") return "property";
      return capitals && /^[A-Z]/.test(text) ? "type" : undefined;
    },
  };
}

/** 一种引号里的内容。 */
function quoted(end: RegExp, body: RegExp, options: { multiline?: boolean; escapes?: Rule[] } = {}): GrammarState {
  return {
    plain: "string",
    line: !options.multiline,
    rules: [
      ...(options.escapes ?? [ESCAPE]),
      { match: end, kind: "string", leave: true, operand: true },
      { match: body, kind: "string" },
    ],
  };
}

const DOUBLE = quoted(/"/y, /[^"\\]+/y);
const SINGLE = quoted(/'/y, /[^'\\]+/y);
const BLOCK_COMMENT: GrammarState = {
  plain: "comment",
  rules: [
    { match: /\*\//y, kind: "comment", leave: true },
    { match: /[^*]+/y, kind: "comment" },
  ],
};
const LINE_COMMENT: Rule = { match: /\/\/.*/y, kind: "comment" };
const OPEN_COMMENT: Rule = { match: /\/\*/y, kind: "comment", enter: "comment" };
const OPEN_DOUBLE: Rule = { match: /"/y, kind: "string", enter: "double" };
const OPEN_SINGLE: Rule = { match: /'/y, kind: "string", enter: "single" };

/** 花括号语言的骨架；各语言把自己特有的规则放在前面。 */
function braces(words: Words, before: Rule[] = [], states: Grammar = {}, single = true): Grammar {
  return {
    root: {
      rules: [
        SPACE, ...before, LINE_COMMENT, OPEN_COMMENT, OPEN_DOUBLE, ...(single ? [OPEN_SINGLE] : []),
        NUMBER, word(words), CLOSE, PUNCTUATION, OPERATOR,
      ],
    },
    comment: BLOCK_COMMENT,
    double: DOUBLE,
    single: SINGLE,
    ...states,
  };
}

/* ---------- JavaScript 与 TypeScript ---------- */

const SCRIPT_WORDS = {
  keyword: `abstract as asserts async await break case catch class const continue debugger declare default delete do else
    enum export extends finally for from function get if implements import in infer instanceof interface is keyof let
    namespace new of override package private protected public readonly return satisfies set static switch throw try type
    typeof using var while with yield`,
  constant: "true false null undefined NaN Infinity this super globalThis",
  type: "any bigint boolean never number object string symbol unknown void",
};

function script(typed: boolean, markup: boolean): Grammar {
  const words = table(typed ? SCRIPT_WORDS : { ...SCRIPT_WORDS, type: "" });
  const common: Rule[] = [
    SPACE, LINE_COMMENT, OPEN_COMMENT, OPEN_DOUBLE, OPEN_SINGLE,
    { match: /`/y, kind: "string", enter: "template" },
    {
      match: /\/(?![*/])(?:[^\\/[]|\\.|\[(?:[^\]\\]|\\.)*\])+\/[dgimsuvy]*/y,
      kind: "regex", expectsValue: true, operand: true,
    },
    ...(markup ? [{
      match: /<(?![\w$]+\s+extends\b)(?=>|[A-Za-z_$][\w$.:-]*(?:\s*\/?>|\s*$|\s*\{|\s+[A-Za-z_$][\w$:-]*(?:\s*=|\s*\/?>|\s*$|\s+[A-Za-z_${])|\s+\{))/y,
      kind: "punctuation", expectsValue: true, enter: "tag",
    } satisfies Rule] : []),
    { match: /@[\w$.]+/y, kind: "meta" },
    { match: /#[\w$]+/y, kind: "property" },
    NUMBER,
    word(words, { labels: true }),
    { match: /\{/y, kind: "punctuation", enter: "block" },
    CLOSE, PUNCTUATION, OPERATOR,
  ];
  const attributes: Rule[] = [
    SPACE, OPEN_COMMENT,
    { match: /\/>/y, kind: "punctuation", leave: true, operand: true },
    { match: />/y, kind: "punctuation", become: "children" },
    { match: /[A-Za-z_$][\w$:.-]*/y, kind: "attribute" },
    { match: /=/y, kind: "operator" },
    { match: /"[^"]*"?|'[^']*'?/y, kind: "string" },
    { match: /\{/y, kind: "punctuation", enter: "block", operand: false },
  ];
  return {
    root: { rules: common },
    block: { rules: [{ match: /\}/y, kind: "punctuation", leave: true, operand: true }, ...common] },
    comment: BLOCK_COMMENT,
    double: DOUBLE,
    single: SINGLE,
    template: {
      plain: "string",
      rules: [
        ESCAPE,
        { match: /`/y, kind: "string", leave: true, operand: true },
        { match: /\$\{/y, kind: "punctuation", enter: "block", operand: false },
        { match: /[^`\\$]+/y, kind: "string" },
      ],
    },
    tag: {
      rules: [
        { match: />/y, kind: "punctuation", become: "children" },
        { match: /[A-Za-z_$][\w$.:-]*/y, kind: "tag", become: "attributes" },
      ],
    },
    attributes: { rules: attributes },
    children: {
      rules: [
        { match: /<\/[\w$.:-]*\s*>?/y, kind: "tag", leave: true, operand: true },
        { match: /<(?=[A-Za-z_$>])/y, kind: "punctuation", enter: "tag" },
        { match: /\{/y, kind: "punctuation", enter: "block", operand: false },
        { match: /&#?\w+;/y, kind: "escape" },
        { match: /[^<{&]+/y },
      ],
    },
  };
}

/* ---------- 标记与数据 ---------- */

const json: Grammar = {
  root: {
    rules: [
      SPACE, LINE_COMMENT, OPEN_COMMENT,
      { match: /"(?:[^"\\]|\\.)*"(?=\s*:)/y, kind: "property" },
      OPEN_DOUBLE, NUMBER,
      { match: /-/y, kind: "number" },
      { match: /\b(?:true|false|null)\b/y, kind: "constant" },
      { match: /[{}[\],:]/y, kind: "punctuation" },
    ],
  },
  comment: BLOCK_COMMENT,
  double: DOUBLE,
};

const STYLE_SELECTORS: Rule[] = [
  SPACE, OPEN_COMMENT, { match: /\/\/.*/y, kind: "comment" },
  { match: /@[\w-]+/y, kind: "keyword" },
  { match: /\{/y, kind: "punctuation", enter: "block" },
  OPEN_DOUBLE, OPEN_SINGLE,
  { match: /[.#][\w-]+/y, kind: "type" },
  { match: /::?[\w-]+/y, kind: "keyword" },
  { match: /\[[^\]]*\]?/y, kind: "attribute" },
  { match: /\d[\d.]*(?:[a-z]+|%)?/y, kind: "number" },
  { match: /&/y, kind: "keyword" },
  { match: /[\w-]+(?=\()/y, kind: "function" },
  { match: /[\w-]+/y, kind: "tag" },
  { match: /[>+~*,()=<:]/y, kind: "operator" },
];

const css: Grammar = {
  root: { rules: STYLE_SELECTORS },
  block: {
    rules: [
      SPACE,
      { match: /\}/y, kind: "punctuation", leave: true },
      { match: /(?:--|\$)?[\w-]+(?=\s*:(?![^;{}]*\{))/y, kind: "property" },
      { match: /:(?![\w-]+[^;}]*\{|:)/y, kind: "punctuation", enter: "value" },
      { match: /;/y, kind: "punctuation" },
      ...STYLE_SELECTORS,
    ],
  },
  value: {
    rules: [
      SPACE, OPEN_COMMENT, OPEN_DOUBLE, OPEN_SINGLE,
      { match: /;/y, kind: "punctuation", leave: true },
      { match: /(?=\})/y, leave: true },
      { match: /!important|!default/y, kind: "keyword" },
      { match: /#[\da-fA-F]{3,8}\b/y, kind: "constant" },
      { match: /[+-]?(?:\d*\.)?\d+(?:[a-z]+|%)?/y, kind: "number" },
      { match: /(?:--|\$)[\w-]+/y, kind: "variable" },
      { match: /[\w-]+(?=\()/y, kind: "function" },
      { match: /[\w-]+/y },
      { match: /[(),/*+]/y, kind: "punctuation" },
    ],
  },
  comment: BLOCK_COMMENT,
  double: DOUBLE,
  single: SINGLE,
};

const MARKUP_ATTRIBUTES: Rule[] = [
  SPACE,
  { match: /[@:#A-Za-z_][\w:.@-]*/y, kind: "attribute" },
  { match: /=/y, kind: "operator" },
  { match: /"/y, kind: "string", enter: "double" },
  { match: /'/y, kind: "string", enter: "single" },
];

function embedded(state: string, tag: string): GrammarState {
  return {
    rules: [
      { match: /\/>/y, kind: "tag", leave: true },
      {
        match: />/y, kind: "tag",
        embed: () => ({ state, until: new RegExp(`</${tag}`, "iy") }),
      },
      ...MARKUP_ATTRIBUTES,
    ],
  };
}

const html: Grammar = {
  root: {
    rules: [
      { match: /<!--/y, kind: "comment", enter: "comment" },
      { match: /<!\[CDATA\[|\]\]>/y, kind: "meta" },
      { match: /<[!?][^>]*>?/y, kind: "meta" },
      { match: /<script\b/iy, kind: "tag", enter: "script" },
      { match: /<style\b/iy, kind: "tag", enter: "style" },
      { match: /<\/[\w:.-]*\s*>?/y, kind: "tag" },
      { match: /<[A-Za-z][\w:.-]*/y, kind: "tag", enter: "tag" },
      { match: /&#?\w+;/y, kind: "escape" },
      { match: /[^<&\]]+/y },
    ],
  },
  tag: { rules: [{ match: /\/?>/y, kind: "tag", leave: true }, ...MARKUP_ATTRIBUTES] },
  script: embedded("typescript.root", "script"),
  style: embedded("css.root", "style"),
  comment: { plain: "comment", rules: [{ match: /-->/y, kind: "comment", leave: true }, { match: /[^-]+/y, kind: "comment" }] },
  double: quoted(/"/y, /[^"&]+/y, { multiline: true, escapes: [{ match: /&#?\w+;/y, kind: "escape" }] }),
  single: quoted(/'/y, /[^'&]+/y, { multiline: true, escapes: [{ match: /&#?\w+;/y, kind: "escape" }] }),
};

function fence(text: string): Embed {
  const name = /[`~]{3,}\s*([\w+#.-]*)/.exec(text)?.[1].toLowerCase() ?? "";
  const known = name === "suggestion" ? "text" : normalLanguage(name);
  return { state: `${known}.root`, until: /^\s*(?:`{3,}|~{3,})\s*$/y, back: "fenceEnd" };
}

const markdown: Grammar = {
  root: {
    rules: [
      { match: /^\s*(?:`{3,}|~{3,})[^`]*$/y, kind: "meta", embed: fence },
      { match: /^#{1,6}\s.*/y, kind: "heading" },
      { match: /^\s*(?:[-*_]\s*){3,}$/y, kind: "punctuation" },
      { match: /^\s*>+/y, kind: "comment" },
      { match: /^\s*(?:[-*+]|\d+[.)])(?=\s)/y, kind: "keyword" },
      { match: /\[[ xX]\](?=\s)/y, kind: "constant" },
      { match: /(`+)[^`].*?\1/y, kind: "string" },
      { match: /(\*\*|__)(?=\S).+?\1/y, kind: "strong" },
      { match: /(?<![A-Za-z0-9])([*_])(?=[^\s*_])(?:(?!\1).)+\1/y, kind: "emphasis" },
      { match: /!?\[[^\]]*\](?:\([^)]*\)|\[[^\]]*\])/y, kind: "link" },
      { match: /<https?:[^>]*>|https?:\/\/[^\s)]+/y, kind: "link" },
      { match: /<\/?[A-Za-z][^>]*>|<!--.*?-->/y, kind: "tag" },
      { match: /\\./y, kind: "escape" },
      { match: /[A-Za-z0-9\u00a1-\uffff ,.;:?]+/y },
    ],
  },
  fenceEnd: { rules: [{ match: /.+/y, kind: "meta", leave: true }] },
};

const yaml: Grammar = {
  root: {
    rules: [
      { match: /^(?:---|\.\.\.)\s*$/y, kind: "meta" },
      SPACE,
      { match: /(?<!\S)#.*/y, kind: "comment" },
      { match: /-(?=\s|$)/y, kind: "punctuation" },
      { match: /(?:"[^"]*"|'[^']*'|[^\s#:,[\]{}&*!|>'"%@`-][^#:]*?|-[^\s#:][^#:]*?)(?=\s*:(?:\s|$))/y, kind: "property" },
      { match: /:(?=\s|$)/y, kind: "punctuation" },
      { match: /[&*][\w-]+/y, kind: "variable" },
      { match: /![\w!/-]*/y, kind: "type" },
      { match: /(?:true|false|null|yes|no|on|off|~)(?=\s*(?:$|[#,\]}]))/iy, kind: "constant" },
      { match: /[+-]?\d[\d_]*(?:\.\d+)?(?:[eE][+-]?\d+)?(?=\s*(?:$|[#,\]}]))/y, kind: "number" },
      OPEN_DOUBLE,
      { match: /'/y, kind: "string", enter: "single" },
      { match: /[|>][+-]?\d*(?=\s*(?:#|$))/y, kind: "operator" },
      { match: /[[\]{},]/y, kind: "punctuation" },
      { match: /[^\s,[\]{}]+/y, kind: "string" },
    ],
  },
  double: { ...DOUBLE, line: false },
  single: quoted(/'(?!')/y, /[^']+|''/y, { multiline: true, escapes: [] }),
};

const toml: Grammar = {
  root: {
    rules: [
      SPACE,
      { match: /[#;].*/y, kind: "comment" },
      { match: /^\[{1,2}[^\]]*\]{0,2}/y, kind: "heading" },
      { match: /(?:"[^"]*"|'[^']*'|[\w.-]+)(?=\s*=)/y, kind: "property" },
      { match: /"""/y, kind: "string", enter: "long" },
      { match: /'''/y, kind: "string", enter: "longSingle" },
      OPEN_DOUBLE,
      { match: /'[^']*'?/y, kind: "string" },
      { match: /\b(?:true|false)\b/y, kind: "constant" },
      { match: /\d{4}-\d\d-\d\d(?:[T ][\d:.+Z-]+)?/y, kind: "constant" },
      NUMBER,
      { match: /[=]/y, kind: "operator" },
      { match: /[[\]{},]/y, kind: "punctuation" },
      { match: /[^\s,[\]{}]+/y },
    ],
  },
  double: DOUBLE,
  long: quoted(/"""/y, /[^"\\]+|"/y, { multiline: true }),
  longSingle: quoted(/'''/y, /[^']+|'/y, { multiline: true, escapes: [] }),
};

const diff: Grammar = {
  root: {
    rules: [
      { match: /^(?:diff |index |old mode|new mode|similarity|rename |copy |deleted file|new file|Binary ).*/y, kind: "comment" },
      { match: /^(?:---|\+\+\+)(?: .*)?$/y, kind: "strong" },
      { match: /^@@.*/y, kind: "meta" },
      { match: /^\+.*/y, kind: "inserted" },
      { match: /^-.*/y, kind: "deleted" },
      { match: /.+/y },
    ],
  },
};

/* ---------- 其余通用语言 ---------- */

const RAW_TEXT = quoted(/"""/y, /[^"\\]+|"/y, { multiline: true, escapes: [] });

const csharp = braces(table({
  keyword: `abstract as async await base break case catch checked class const continue default delegate do else enum event
    explicit extern file finally fixed for foreach from get global goto if implicit in init interface internal is join let
    lock namespace new not operator or and orderby out override params partial private protected public readonly record ref
    required return scoped sealed select set sizeof stackalloc static struct switch throw try typeof unchecked unsafe using
    virtual volatile when where while with yield`,
  constant: "true false null this value",
  type: `bool byte char decimal double dynamic float int long nint nuint object sbyte short string uint ulong ushort var void`,
}), [
  { match: /^\s*#\s*\w+.*/y, kind: "meta" },
  { match: /\$*"""/y, kind: "string", enter: "raw" },
  { match: /(?:\$@|@\$|@)"/y, kind: "string", enter: "verbatim" },
  { match: /\$"/y, kind: "string", enter: "interpolated" },
  { match: /'(?:\\.[^']*|[^'\\])'/y, kind: "string" },
], {
  raw: RAW_TEXT,
  verbatim: quoted(/"(?!")/y, /[^"]+|""/y, { multiline: true, escapes: [] }),
  interpolated: {
    plain: "string",
    line: true,
    rules: [
      ESCAPE,
      { match: /\{\{|\}\}/y, kind: "escape" },
      { match: /\{/y, kind: "punctuation", enter: "hole", operand: false },
      { match: /"/y, kind: "string", leave: true, operand: true },
      { match: /[^"\\{}]+/y, kind: "string" },
    ],
  },
  hole: {
    line: true,
    rules: [
      { match: /\}/y, kind: "punctuation", leave: true },
      { match: /:[\w.#,%-]+(?=\})/y, kind: "constant" },
      SPACE, OPEN_DOUBLE, NUMBER, word(new Map()), CLOSE, PUNCTUATION, OPERATOR,
    ],
  },
}, false);

const java = braces(table({
  keyword: `abstract assert break case catch class const continue default do else enum extends final finally for goto if
    implements import instanceof interface native new package permits private protected public record return sealed static
    strictfp super switch synchronized throw throws transient try volatile while yield`,
  constant: "true false null this",
  type: "boolean byte char double float int long short var void",
}), [{ match: /@[\w.]+/y, kind: "meta" }, { match: /"""/y, kind: "string", enter: "raw" }], { raw: RAW_TEXT });

const kotlin = braces(table({
  keyword: `abstract actual annotation as break by catch class companion const constructor continue crossinline data do else
    enum expect external final finally for fun get if import in infix init inline inner interface internal is lateinit
    noinline object open operator out override package private protected public reified return sealed set super suspend
    tailrec throw try typealias val var vararg when where while`,
  constant: "true false null this it",
}), [{ match: /@[\w.]+/y, kind: "meta" }, { match: /"""/y, kind: "string", enter: "raw" }], { raw: RAW_TEXT });

const swift = braces(table({
  keyword: `actor as associatedtype async await break case catch class continue default defer deinit do else enum extension
    fallthrough fileprivate final for func get guard if import in indirect init inout internal is isolated lazy let
    mutating nonisolated open operator override private protocol public repeat required rethrows return set some static
    struct subscript super switch throw throws try typealias unowned var weak where while`,
  constant: "true false nil self Self",
}), [{ match: /[@#]\w+/y, kind: "meta" }, { match: /"""/y, kind: "string", enter: "raw" }], { raw: RAW_TEXT }, false);

const go = braces(table({
  keyword: `break case chan const continue default defer else fallthrough for func go goto if import interface map package
    range return select struct switch type var`,
  constant: "true false nil iota",
  type: `any bool byte comparable complex64 complex128 error float32 float64 int int8 int16 int32 int64 rune string uint
    uint8 uint16 uint32 uint64 uintptr`,
}), [{ match: /`/y, kind: "string", enter: "raw" }], { raw: quoted(/`/y, /[^`]+/y, { multiline: true, escapes: [] }) });

const rust = braces(table({
  keyword: `as async await break const continue crate dyn else enum extern fn for if impl in let loop match mod move mut pub
    ref return static struct super trait type union unsafe use where while yield`,
  constant: "true false self Self None Some Ok Err",
  type: "bool char f32 f64 i8 i16 i32 i64 i128 isize str u8 u16 u32 u64 u128 usize",
}), [
  { match: /#!?\[[^\]]*\]?/y, kind: "meta" },
  { match: /b?r#+"/y, kind: "string", enter: "raw" },
  { match: /b?'(?:\\[^']+|[^'\\])'/y, kind: "string" },
  { match: /'[a-z_]\w*/y, kind: "variable" },
  { match: /[a-z_]\w*!(?!=)/y, kind: "function" },
], { raw: quoted(/"#+/y, /[^"]+|"/y, { multiline: true, escapes: [] }), double: { ...DOUBLE, line: false } }, false);

const C_WORDS = {
  keyword: `break case const continue default do else enum extern for goto if inline register restrict return sizeof static
    struct switch typedef union volatile while`,
  constant: "true false NULL",
  type: `bool char double float int long short signed size_t ssize_t uint8_t uint16_t uint32_t uint64_t int8_t int16_t
    int32_t int64_t unsigned void`,
};
const DIRECTIVE: Rule = { match: /^\s*#\s*\w+/y, kind: "meta" };
const c = braces(table(C_WORDS), [DIRECTIVE]);
const cpp = braces(table({
  keyword: `${C_WORDS.keyword} alignas alignof auto catch class co_await co_return co_yield concept consteval constexpr
    constinit decltype delete explicit export final friend import module mutable namespace new noexcept operator override
    private protected public requires static_assert static_cast dynamic_cast reinterpret_cast const_cast template throw try
    typeid typename using virtual`,
  constant: "true false nullptr this NULL",
  type: `${C_WORDS.type} char8_t char16_t char32_t wchar_t`,
}), [DIRECTIVE]);

const php = braces(table({
  keyword: `abstract and array as break callable case catch class clone const continue declare default do echo else elseif
    empty enddeclare endfor endforeach endif endswitch endwhile enum extends final finally fn for foreach function global
    if implements include include_once instanceof insteadof interface isset list match namespace new or print private
    protected public readonly require require_once return static switch throw trait try unset use var while xor yield`,
  constant: "true false null self parent",
  type: "bool float int iterable mixed never object string void",
}), [
  { match: /<\?(?:php|=)?|\?>/y, kind: "meta" },
  { match: /#(?!\[).*/y, kind: "comment" },
  { match: /\$\w+/y, kind: "variable" },
]);

const python: Grammar = {
  root: {
    rules: [
      SPACE,
      { match: /#.*/y, kind: "comment" },
      { match: /@[\w.]+/y, kind: "meta", expectsValue: true },
      { match: /[rRbBfFuU]{0,2}"""/y, kind: "string", enter: "long" },
      { match: /[rRbBfFuU]{0,2}'''/y, kind: "string", enter: "longSingle" },
      { match: /[rRbBfFuU]{0,2}"/y, kind: "string", enter: "double" },
      { match: /[rRbBfFuU]{0,2}'/y, kind: "string", enter: "single" },
      NUMBER,
      word(table({
        keyword: `and as assert async await break case class continue def del elif else except finally for from global if
          import in is lambda match nonlocal not or pass raise return try type while with yield`,
        constant: "True False None self cls",
        type: "bool bytes dict float frozenset int list object set str tuple",
      })),
      CLOSE, PUNCTUATION, OPERATOR,
    ],
  },
  double: DOUBLE,
  single: SINGLE,
  long: quoted(/"""/y, /[^"\\]+|"/y, { multiline: true }),
  longSingle: quoted(/'''/y, /[^'\\]+|'/y, { multiline: true }),
};

const ruby: Grammar = {
  root: {
    rules: [
      SPACE,
      { match: /#.*/y, kind: "comment" },
      OPEN_DOUBLE, OPEN_SINGLE,
      { match: /:[A-Za-z_]\w*[?!]?/y, kind: "constant", expectsValue: true },
      { match: /@{1,2}\w+|\$\w+/y, kind: "variable" },
      NUMBER,
      word(table({
        keyword: `alias and begin break case class def do else elsif end ensure for if in include module next not or private
          protected public redo require require_relative rescue retry return super then undef unless until when while yield`,
        constant: "true false nil self",
      }), { labels: true }),
      CLOSE, PUNCTUATION, OPERATOR,
    ],
  },
  double: { ...DOUBLE, line: false },
  single: { ...SINGLE, line: false },
};

const SHELL_VARIABLE: Rule = { match: /\$\{[^}]*\}?|\$[\w@#?*!$-]+/y, kind: "variable" };
const SHELL_RULES: Rule[] = [
  SPACE,
  { match: /(?<![^\s;|&(])#.*/y, kind: "comment" },
  OPEN_DOUBLE, OPEN_SINGLE,
  { match: /\$\(/y, kind: "punctuation", operand: false },
  SHELL_VARIABLE,
  { match: /\b(?:if|then|else|elif|fi|for|in|do|done|while|until|case|esac|function|select|return|export|local|readonly|set|unset|exit|source)\b(?![=/.-])/y, kind: "keyword" },
  { match: /[A-Za-z_]\w*(?=\+?=)/y, kind: "variable" },
  { match: /(?<=(?:^|[|;&(]|&&|\|\|)\s*)[\w./~@+-]+/y, kind: "function" },
  { match: /(?<=\s)--?[A-Za-z][\w-]*/y, kind: "attribute" },
  { match: /\d+(?![\w./-])/y, kind: "number" },
  { match: /\\(?:.|$)/y, kind: "escape" },
  { match: /[|&;<>=!]+/y, kind: "operator" },
  { match: /[{}()[\]]/y, kind: "punctuation" },
  { match: /[^\s"'$|&;<>=!{}()[\]\\]+/y },
];
const shell: Grammar = {
  root: { rules: SHELL_RULES },
  double: quoted(/"/y, /[^"\\$]+|\$/y, { multiline: true, escapes: [ESCAPE, SHELL_VARIABLE] }),
  single: quoted(/'/y, /[^']+/y, { multiline: true, escapes: [] }),
};
const dockerfile: Grammar = {
  ...shell,
  root: {
    rules: [
      { match: /^\s*(?:FROM|RUN|CMD|LABEL|EXPOSE|ENV|ADD|COPY|ENTRYPOINT|VOLUME|USER|WORKDIR|ARG|ONBUILD|STOPSIGNAL|HEALTHCHECK|SHELL|AS)\b/iy, kind: "keyword" },
      { match: /\bAS\b/iy, kind: "keyword" },
      ...SHELL_RULES,
    ],
  },
};

const POWER_VARIABLE: Rule = { match: /\$\{[^}]*\}?|\$(?:\w+:)?[\w?^$]+/y, kind: "variable" };
const powershell: Grammar = {
  root: {
    rules: [
      SPACE,
      { match: /<#/y, kind: "comment", enter: "comment" },
      { match: /#.*/y, kind: "comment" },
      { match: /@"\s*$/y, kind: "string", enter: "here" },
      { match: /@'\s*$/y, kind: "string", enter: "hereSingle" },
      OPEN_DOUBLE, { match: /'[^']*'?/y, kind: "string" },
      POWER_VARIABLE,
      { match: /\[[A-Za-z][\w.[\]]*\]/y, kind: "type" },
      { match: /[A-Za-z]+-[A-Za-z]\w*/y, kind: "function" },
      { match: /(?<=[\s)])-(?:eq|ne|gt|ge|lt|le|like|notlike|match|notmatch|replace|contains|in|and|or|not|is|as|join|split|f)\b/iy, kind: "operator" },
      { match: /(?<=\s)-[A-Za-z]\w*/y, kind: "attribute" },
      NUMBER,
      word(table({
        keyword: `begin break catch class continue data do dynamicparam else elseif end enum exit filter finally for foreach
          function if in param process return switch throw trap try until using while`,
      }, true), { fold: true, capitals: false }),
      CLOSE, PUNCTUATION, OPERATOR,
    ],
  },
  comment: { plain: "comment", rules: [{ match: /#>/y, kind: "comment", leave: true }, { match: /[^#]+/y, kind: "comment" }] },
  double: quoted(/"/y, /[^"`$]+|\$/y, { multiline: true, escapes: [{ match: /`./y, kind: "escape" }, POWER_VARIABLE] }),
  here: quoted(/^"@/y, /[^$"]+|["$]/y, { multiline: true, escapes: [POWER_VARIABLE] }),
  hereSingle: quoted(/^'@/y, /[^']+|'/y, { multiline: true, escapes: [] }),
};

const sql: Grammar = {
  root: {
    rules: [
      SPACE,
      { match: /--.*/y, kind: "comment" },
      OPEN_COMMENT,
      { match: /'/y, kind: "string", enter: "single" },
      { match: /"[^"]*"?|`[^`]*`?|\[[\w ]+\]/y, kind: "property" },
      { match: /[@:$]\w+/y, kind: "variable" },
      NUMBER,
      word(table({
        keyword: `add all alter and any as asc begin between by cascade case check column commit constraint create cross
          database default delete desc distinct drop else end except exists explain foreign from full group having if
          in index inner insert intersect into is join key left like limit natural not offset on or order outer over
          partition pragma primary references returning right rollback row rows select set table then to transaction trigger
          union unique update using values view virtual when where window with without`,
        constant: "true false null current_date current_time current_timestamp",
        type: `bigint binary blob boolean char date datetime decimal double float int integer json jsonb numeric real serial
          smallint text time timestamp uuid varchar`,
      }, true), { fold: true, capitals: false }),
      CLOSE, PUNCTUATION, OPERATOR,
    ],
  },
  comment: BLOCK_COMMENT,
  single: quoted(/'(?!')/y, /[^']+|''/y, { multiline: true, escapes: [] }),
};

/* ---------- 用得少的语言：分清注释、文字、关键字就够读了 ---------- */

const CHARACTER: Rule = { match: /'(?:\\.[^']*|[^'\\])'/y, kind: "string" };
const LONG_TEXT: Rule = { match: /"""/y, kind: "string", enter: "raw" };

/** 注释不是双斜线的语言的骨架。 */
function plainly(comment: RegExp, name: Rule, before: Rule[] = [], states: Grammar = {}): Grammar {
  return {
    root: { rules: [SPACE, ...before, { match: comment, kind: "comment" }, OPEN_DOUBLE, OPEN_SINGLE, NUMBER, name, CLOSE, PUNCTUATION, OPERATOR] },
    double: DOUBLE,
    single: SINGLE,
    ...states,
  };
}

const scala = braces(table({
  keyword: `abstract case catch class def derives do else end enum export extends extension final finally for given if implicit
    import inline lazy match new object opaque open override package private protected return sealed super then throw trait
    transparent try type using val var while with yield`,
  constant: "true false null this",
}), [{ match: /@\w+/y, kind: "meta" }, LONG_TEXT, CHARACTER], { raw: RAW_TEXT }, false);

const dart = braces(table({
  keyword: `abstract as assert async await base break case catch class const continue covariant default deferred do else enum
    export extends extension external factory final finally for get hide if implements import in interface is late library
    mixin new on operator part required rethrow return sealed set show static super switch sync throw try typedef var when
    while with yield`,
  constant: "true false null this",
  type: "bool double dynamic int num void",
}), [{ match: /@\w+/y, kind: "meta" }]);

const proto = braces(table({
  keyword: `edition enum extend extensions import map max message oneof option optional package public repeated required
    reserved returns rpc service stream syntax to weak`,
  constant: "true false",
  type: "bool bytes double fixed32 fixed64 float int32 int64 sfixed32 sfixed64 sint32 sint64 string uint32 uint64",
}));

const zig = braces(table({
  keyword: `align allowzero and anyframe anytype asm async await break callconv catch comptime const continue defer else enum
    errdefer error export extern fn for if inline linksection noalias noinline nosuspend opaque or orelse packed pub resume
    return struct suspend switch test threadlocal try union unreachable usingnamespace var volatile while`,
  constant: "true false null undefined",
  type: "anyerror bool f16 f32 f64 f128 i8 i16 i32 i64 i128 isize noreturn type u8 u16 u32 u64 u128 usize void",
}), [{ match: /\\\\.*/y, kind: "string" }, { match: /@\w+/y, kind: "function" }, CHARACTER], {}, false);

const perl = plainly(/#.*/y, word(table({
  keyword: `and cmp defined die do else elsif eq eval foreach for ge gt if last le local lt my ne next no not or our package
    print qw redo ref require return say sub undef unless until use warn while x xor`,
})), [{ match: /[$@%&]\{?\^?\w[\w:]*\}?|\$[!@_&/\\,;.0]/y, kind: "variable" }]);

const r = plainly(/#.*/y, word(table({
  keyword: "break else for function if in library next repeat require return while",
  constant: "TRUE FALSE NULL NA NaN Inf",
}), { capitals: false, match: /[A-Za-z_.\u00a1-\uffff][\w.\u00a1-\uffff]*/y }));

const elixir = plainly(/#.*/y, word(table({
  keyword: `after alias and case catch cond def defexception defguard defimpl defmacro defmodule defp defprotocol defstruct do
    else end fn for if import in not or quote raise receive require rescue try unless unquote use when with`,
  constant: "true false nil",
}), { labels: true }), [
  LONG_TEXT, { match: /@\w+/y, kind: "meta" }, { match: /:[A-Za-z_]\w*[?!]?/y, kind: "constant", expectsValue: true },
], { raw: RAW_TEXT });

const nim = plainly(/#.*/y, word(table({
  keyword: `and as block break case concept const continue converter defer discard distinct div do elif else enum except export
    finally for from func if import in include is isnot iterator let macro method mod not object of or proc ptr raise ref
    return shl shr static template try tuple type using var when while xor yield`,
  constant: "true false nil",
  type: "bool char float int seq string void",
})), [LONG_TEXT, CHARACTER], { raw: RAW_TEXT });

const lua = plainly(/--.*/y, word(table({
  keyword: "and break do else elseif end for function goto if in local not or repeat return then until while",
  constant: "true false nil self",
})), [{ match: /--\[\[/y, kind: "comment", enter: "comment" }, { match: /\[\[/y, kind: "string", enter: "raw" }], {
  comment: { plain: "comment", rules: [{ match: /\]\]/y, kind: "comment", leave: true }, { match: /[^\]]+/y, kind: "comment" }] },
  raw: quoted(/\]\]/y, /[^\]]+|\]/y, { multiline: true, escapes: [] }),
});

const haskell = plainly(/--.*/y, word(table({
  keyword: `case class data default deriving do else forall foreign hiding if import in infix infixl infixr instance let module
    newtype of qualified then type where`,
  constant: "True False",
}), { match: /[A-Za-z_\u00a1-\uffff][\w'\u00a1-\uffff]*/y }), [{ match: /\{-/y, kind: "comment", enter: "comment" }, CHARACTER], {
  comment: { plain: "comment", rules: [{ match: /-\}/y, kind: "comment", leave: true }, { match: /[^-]+/y, kind: "comment" }] },
});

const ada = plainly(/--.*/y, word(table({
  keyword: `abort abs abstract accept access aliased all and array at begin body case constant declare delay delta digits do else
    elsif end entry exception exit for function generic goto if in interface is limited loop mod new not of or others out
    overriding package pragma private procedure protected raise range record rem renames requeue return reverse select
    separate some subtype synchronized tagged task terminate then type until use when while with xor`,
  constant: "true false null",
}, true), { fold: true, capitals: false }), [CHARACTER]);

/** 标签写法与 HTML 相同，只是没有内嵌的脚本和样式。 */
const xml: Grammar = { ...html, root: { rules: html.root.rules.filter((rule) => rule.enter !== "script" && rule.enter !== "style") } };

/** 程序打印出来的东西：只标出人扫一眼时要找的字。 */
const log: Grammar = {
  root: {
    rules: [
      { match: /(?<=^\W{0,2})(?:\d{4}-\d\d-\d\d[T ][\d:.,]+(?:Z|[+-]\d\d:?\d\d)?|\d\d:\d\d:\d\d(?:[.,]\d+)?)/y, kind: "comment" },
      { match: /https?:\/\/[^\s<>"')]+/y, kind: "link" },
      { match: /(?<![\w./\\@-])(?:\p{L}:)?[\w.@-]*[/\\][\w./\\@-]+\.[\p{L}\d]+(?::\d+(?::\d+)?|\(\d+(?:,\d+)?\))?/uy, kind: "property" },
      { match: /\b(?:errors?|fatal|failed|failure|exception|panic)\b|[✖✗×](?=\s)/iy, kind: "failure" },
      { match: /\b(?:warn|warnings?|deprecated)\b/iy, kind: "warning" },
      { match: /\b(?:passed|success|succeeded)\b|[✔✓](?=\s)/iy, kind: "success" },
      { match: /"[^"]*"/y, kind: "string" },
      { match: /(?<=^\s*)at\s(?=\S)/y, kind: "comment" },
    ],
  },
};

export const builtin: Record<string, Grammar> = {
  text: { root: { rules: [{ match: /.+/y }] } },
  javascript: script(false, false),
  jsx: script(false, true),
  typescript: script(true, false),
  tsx: script(true, true),
  json, css, html, markdown, yaml, toml, diff, csharp, java, kotlin, swift, go, rust, c, cpp, php, python, ruby, shell,
  dockerfile, powershell, sql, scala, dart, proto, zig, perl, r, elixir, nim, lua, haskell, ada, log,
  xml, ini: toml, make: shell,
};
