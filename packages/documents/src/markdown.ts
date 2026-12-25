import { naming, plainText, slug, leavesOf, type Align, type Block, type CalloutTone, type DocumentContent, type Footnote, type Inline, type ListItem, type SpanType } from "./model.ts";

/// Markdown as a document's structure: the one reading every window, plugin panel, saved file and agent hand-over shares.
/// It takes headings, paragraphs, lists and tasks, quotes, callouts, code, tables, pictures, folded passages, notes and, for a text written as an article,
/// formulas, citations, highlights, keys and the settings above it. Of HTML it knows a few harmless tags; every other tag stays the text it is, never an element.
///
/// For Chinese: a mark right against full-width punctuation still holds, a line that wraps between two Han characters gains no space, a bare address stops at
/// full-width punctuation, and `1、` counts as a number too.
/// For words still arriving (`streaming`): a mark, a passage of code, a link or a table not yet closed is shown as it will be, so its signs never flash by.
export interface MarkdownOptions {
  /** A single line break starts a new line, as it does in a message. */
  breaks?: boolean;
  /** The words are still arriving. */
  streaming?: boolean;
  /**
    Only what people write without meaning to write an article. Formulas, highlights, citations, HTML, entities and the settings above a file stay the text
    they are, so `$HOME`, `a == b`, `[@types/node]` and a tag are never lost. A note is still a note where the text itself says what it holds.
  */
  basic?: boolean;
}

/// How words that were said are read: a message, a report, a comment, a plugin's text. Its line breaks are the writer's own.
export const spoken = { basic: true, breaks: true } as const satisfies MarkdownOptions;
/// How a Markdown file is read. Its lines are wrapped to a width, and a line of signs under words makes them a heading.
export const filed = { basic: true } as const satisfies MarkdownOptions;

interface Context {
  breaks: boolean;
  streaming: boolean;
  basic: boolean;
  links: Map<string, { href: string; title?: string }>;
  notes: Map<string, { lines: string[]; line: number }>;
  noted: string[];
  cited: string[];
  named: (text: string) => string;
}

const callouts = new Map<string, CalloutTone>([
  ["note", "note"], ["info", "note"], ["abstract", "note"],
  ["tip", "tip"], ["hint", "tip"], ["success", "tip"],
  ["important", "important"],
  ["warning", "warning"], ["attention", "warning"],
  ["caution", "caution"], ["danger", "caution"], ["error", "caution"],
]);

// Quotes and lists are read no deeper than this, so a line of angle brackets cannot fill the stack.
const deepest = 24;
// How far a bracket looks for its end, so brackets that never close do not make the reading slower and slower.
const labelReach = 2000;

const cjk = /[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}\p{Script=Hangul}\u3000-\u303f\uff00-\uffef]/u;
const punctuation = /[\p{P}\p{S}]/u;

const contextOf = ({ breaks = false, streaming = false, basic = false }: MarkdownOptions): Context =>
  ({ breaks, streaming, basic, links: new Map(), notes: new Map(), noted: [], cited: [], named: naming() });

/// The document a text says.
export function parseMarkdown(text: string, options: MarkdownOptions = {}): DocumentContent {
  const context = contextOf(options);
  const lines = text.replace(/^\ufeff/u, "").replace(/\r\n?/gu, "\n").replace(/\0/gu, "\ufffd").split("\n");
  const { meta, from } = context.basic ? { from: 0 } : frontMatter(lines);
  const rest = collect(lines.slice(from), from, context);
  const content: DocumentContent = { blocks: blocksOf(rest, from, ":", true, context) };

  // A note may point at another note, so what is noted grows while it is read.
  const footnotes: Footnote[] = [];
  const read = (id: string) => {
    const note = context.notes.get(id);
    if (note) footnotes.push({ id, children: blocksOf(note.lines, note.line, `:note-${id}.`, false, context) });
  };
  for (let at = 0; at < context.noted.length; at += 1) read(context.noted[at]!);
  for (const id of context.notes.keys()) if (!context.noted.includes(id)) read(id);

  if (footnotes.length > 0) content.footnotes = footnotes;
  if (context.cited.length > 0) content.cited = context.cited;
  if (meta) content.meta = meta;
  return content;
}

/// A file's own words, without the settings some writers keep above them.
export const article = (text: string): string => text.replace(/^\ufeff?---\r?\n[\s\S]*?\r?\n---[^\S\n]*(?:\r?\n|$)/u, "");

// Settings and definitions.

function frontMatter(lines: string[]): { meta?: Record<string, string>; from: number } {
  if (lines[0]?.trimEnd() !== "---") return { from: 0 };
  const end = lines.findIndex((line, at) => at > 0 && /^(?:---|\.\.\.)\s*$/u.test(line));
  if (end < 0) return { from: 0 };
  const meta: Record<string, string> = {};
  let last = "";
  for (const line of lines.slice(1, end)) {
    const pair = /^([\p{L}\p{N}_-]+)\s*[:：]\s*(.*)$/u.exec(line);
    const item = /^\s*-\s+(.*)$/u.exec(line);
    if (pair) {
      last = pair[1]!;
      meta[last] = pair[2]!.trim().replace(/^(["'])(.*)\1$/u, "$2");
    } else if (item && last) meta[last] = meta[last] ? `${meta[last]}, ${item[1]!.trim()}` : item[1]!.trim();
    else if (line.trim() && !line.trimStart().startsWith("#")) return { from: 0 };
  }
  return Object.keys(meta).length > 0 ? { meta, from: end + 1 } : { from: 0 };
}

/// Takes out what defines a link or a note. An empty line is left in its place, so every line keeps its number.
function collect(lines: string[], base: number, context: Context): string[] {
  const rest = [...lines];
  const whole = context.basic ? lines.join("\n").toLowerCase() : "";
  let fence = "";
  for (let at = 0; at < rest.length; at += 1) {
    const line = rest[at]!;
    const mark = /^\s*(`{3,}|~{3,})/u.exec(line)?.[1];
    if (mark) {
      if (!fence) fence = mark;
      else if (mark[0] === fence[0] && mark.length >= fence.length && line.trim() === mark) fence = "";
      continue;
    }
    if (fence) continue;

    const note = /^ {0,3}\[\^([^\]\s]+)\]:[ \t]?(.*)$/u.exec(line);
    // In words that were only said, a line like this defines a note when something points at it. It never defines a link.
    if (note && context.basic && !usesLabel(whole, `^${note[1]!.toLowerCase()}`)) continue;
    if (note) {
      const body = [note[2]!];
      const start = at;
      rest[at] = "";
      while (at + 1 < rest.length) {
        const next = rest[at + 1]!;
        if (!next.trim()) {
          const following = rest.slice(at + 2).find((later) => later.trim());
          if (!following || columns(following) < 2) break;
          body.push("");
        } else if (columns(next) >= 2) body.push(strip(next, 4));
        else if (body[body.length - 1] && !startsBlock(next, context) && !/^ {0,3}\[[^\]]+\]:/u.test(next)) body.push(next);
        else break;
        at += 1;
        rest[at] = "";
      }
      if (!context.notes.has(note[1]!)) context.notes.set(note[1]!, { lines: body, line: base + start });
      continue;
    }

    const link = /^ {0,3}\[((?:[^\]\\]|\\.)+)\]:\s*(?:<([^>]*)>|(\S+))(?:\s+(?:"([^"]*)"|'([^']*)'|\(([^)]*)\)))?\s*$/u.exec(line);
    // A line of a log like `[INFO]: http://…` defines no link: it is taken only when its name is used.
    const wanted = link && (!context.basic || usesLabel(whole, link[1]!.toLowerCase()));
    if (link && wanted && (at === 0 || !rest[at - 1]!.trim() || startsBlock(rest[at - 1]!, context))) {
      const key = linkKey(link[1]!);
      if (!context.links.has(key)) context.links.set(key, { href: link[2] ?? link[3] ?? "", title: link[4] ?? link[5] ?? link[6] });
      rest[at] = "";
    }
  }
  return rest;
}

function usesLabel(text: string, label: string): boolean {
  const mark = `[${label}]`;
  for (let at = text.indexOf(mark); at >= 0; at = text.indexOf(mark, at + mark.length)) if (text[at + mark.length] !== ":") return true;
  return false;
}

const linkKey = (label: string): string => label.trim().replace(/\s+/gu, " ").toLowerCase();

// Indents.

/// How many columns a line starts in. A tab goes to the next multiple of four.
function columns(line: string): number {
  let count = 0;
  for (const char of line) {
    if (char === " ") count += 1;
    else if (char === "\t") count += 4 - (count % 4);
    else break;
  }
  return count;
}

/// Takes up to so many columns of space off the start of a line.
function strip(line: string, count: number): string {
  let gone = 0;
  let at = 0;
  while (at < line.length && gone < count) {
    if (line[at] === " ") gone += 1;
    else if (line[at] === "\t") gone += 4 - (gone % 4);
    else break;
    at += 1;
  }
  return " ".repeat(Math.max(0, gone - count)) + line.slice(at);
}

// Blocks.

interface Marker {
  kind: string;
  ordered: boolean;
  start: number;
  indent: number;
  /** The column its words start in. */
  content: number;
  rest: string;
}

const rulePattern = /^(?:(?:\*[ \t]*){3,}|(?:-[ \t]*){3,}|(?:_[ \t]*){3,})$/u;
const fencePattern = /^(`{3,}(?!.*`)|~{3,})(.*)$/u;
const headingPattern = /^(#{1,6})(?:[ \t]+(.*?))?(?:[ \t]+#+)?[ \t]*$/u;
const dividerPattern = /^\|?[ \t]*:?-+:?[ \t]*(?:\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$/u;
const containerPattern = /^(:{3,})[ \t]*([a-z]+)[ \t]*(.*)$/iu;

function markerOf(line: string): Marker | undefined {
  const indent = columns(line);
  if (indent >= 4) return undefined;
  const body = line.trimStart();
  if (rulePattern.test(body.trimEnd())) return undefined;
  const chinese = /^(\d{1,3})、[ \t]*(.*)$/u.exec(body);
  if (chinese) return { kind: "、", ordered: true, start: Number(chinese[1]), indent, content: indent + 2, rest: chinese[2]! };
  const found = /^([-*+]|(\d{1,9})([.)]))(?:([ \t]+)(.*))?$/u.exec(body);
  if (!found) return undefined;
  const [, mark, digits, closing, gap = "", rest = ""] = found;
  const wide = rest && gap.length <= 4 ? gap.length : 1;
  return {
    kind: closing ?? mark!,
    ordered: digits !== undefined,
    start: digits === undefined ? 1 : Number(digits),
    indent,
    content: indent + mark!.length + wide,
    rest: gap.length > 4 ? gap.slice(1) + rest : rest,
  };
}

function containerOf(body: string): { fence: string; name: string; title: string } | undefined {
  const found = containerPattern.exec(body);
  if (!found) return undefined;
  const name = found[2]!.toLowerCase();
  return callouts.has(name) || name === "details" ? { fence: found[1]!, name, title: found[3]!.trim() } : undefined;
}

/// Whether a line may cut into the paragraph above it.
function startsBlock(line: string, context: Context): boolean {
  if (columns(line) >= 4) return false;
  const body = line.trim();
  if (body.startsWith(">") || fencePattern.test(body) || headingPattern.test(body) || rulePattern.test(body)) return true;
  if (containerOf(body) || (!context.basic && (body.startsWith("$$") || body === "\\[" || /^<details[\s>]/iu.test(body)))) return true;
  const marker = markerOf(line);
  return marker !== undefined && marker.rest !== "" && (!marker.ordered || marker.start === 1);
}

const isDivider = (line: string | undefined): boolean =>
  line !== undefined && line.includes("-") && (line.includes("|") || line.includes(":")) && dividerPattern.test(line.trim());

function blocksOf(lines: string[], base: number, path: string, tail: boolean, context: Context): Block[] {
  const blocks: Block[] = [];
  const deep = path.split(".").length > deepest;
  let at = 0;
  const last = lines.findLastIndex((line) => line.trim() !== "");
  const atEnd = () => tail && at > last;

  while (at < lines.length) {
    const line = lines[at]!;
    if (!line.trim()) { at += 1; continue; }
    const start = at;
    const id = path + blocks.length;
    const place = { id, line: base + start };
    const indent = columns(line);
    const body = line.trim();

    if (indent >= 4) {
      const code: string[] = [];
      while (at < lines.length && (!lines[at]!.trim() || columns(lines[at]!) >= 4)) { code.push(strip(lines[at]!, 4)); at += 1; }
      blocks.push({ ...place, type: "code", text: code.join("\n").trimEnd() });
      continue;
    }

    const fence = fencePattern.exec(body);
    if (fence) {
      const [, mark, info] = fence;
      const code: string[] = [];
      at += 1;
      let closed = false;
      while (at < lines.length) {
        const next = lines[at]!;
        const end = next.trim();
        at += 1;
        if (columns(next) < 4 && end.length >= mark!.length && end === mark![0]!.repeat(end.length)) { closed = true; break; }
        code.push(strip(next, indent));
      }
      blocks.push({ ...place, type: "code", ...codeInfo(info!), text: code.join("\n"), ...(!closed && tail && context.streaming ? { unfinished: true } : {}) });
      continue;
    }

    const close = body === "\\[" ? "\\]" : "$$";
    const oneLine = body.length > 4 && body.startsWith("$$") && body.endsWith("$$");
    // A formula nobody closed may not swallow all that follows.
    if (!context.basic && (body.startsWith("$$") || close === "\\]") && (oneLine || (tail && context.streaming) || lines.slice(at + 1).some((next) => next.trim().endsWith(close)))) {
      const first = close === "$$" ? body.slice(2) : "";
      at += 1;
      if (oneLine) {
        blocks.push({ ...place, type: "math", text: first.slice(0, -2).trim() });
        continue;
      }
      const math = first.trim() ? [first] : [];
      while (at < lines.length) {
        const next = lines[at]!.trimEnd();
        at += 1;
        if (next.trim().endsWith(close)) {
          const last = next.trim().slice(0, -2);
          if (last.trim()) math.push(last);
          break;
        }
        math.push(next);
      }
      blocks.push({ ...place, type: "math", text: math.join("\n").trim() });
      continue;
    }

    const heading = headingPattern.exec(body);
    if (heading) {
      at += 1;
      let text = heading[2] ?? "";
      const named = context.basic ? null : /[ \t]*\{#([^\s}]+)\}$/u.exec(text);
      if (named) text = text.slice(0, named.index);
      const children = inlinesOf(text, context, atEnd());
      if (children.length > 0) blocks.push({ ...place, id: context.named(named ? named[1]! : slug(children)), type: "heading", level: heading[1]!.length as 1, children });
      continue;
    }

    if (rulePattern.test(body)) {
      at += 1;
      blocks.push({ ...place, type: "rule" });
      continue;
    }

    if (!context.basic && body.startsWith("<!--")) {
      while (at < lines.length && !lines[at]!.includes("-->")) at += 1;
      at += 1;
      continue;
    }

    if (!context.basic && !deep && /^<details[\s>]/iu.test(body)) {
      let inside = 0;
      while (at < lines.length) {
        inside += (lines[at]!.match(/<details[\s>]/giu)?.length ?? 0) - (lines[at]!.match(/<\/details>/giu)?.length ?? 0);
        at += 1;
        if (inside <= 0) break;
      }
      const opening = /^\s*<details([^>]*)>/iu;
      let inner = lines.slice(start, at).join("\n");
      const open = /\bopen\b/iu.test(opening.exec(inner)?.[1] ?? "");
      inner = inner.replace(opening, "");
      if (inside <= 0) inner = inner.replace(/<\/details>\s*$/iu, "");
      let title = "";
      inner = inner.replace(/<summary[^>]*>([\s\S]*?)(?:<\/summary>|$)/iu, (whole: string, text: string) => {
        title = text.trim();
        return "\n".repeat(whole.split("\n").length - 1);
      });
      blocks.push({
        ...place, type: "toggle", summary: inlinesOf(title, context), ...(open ? { open } : {}),
        children: blocksOf(inner.split("\n"), base + start, `${id}.`, atEnd(), context),
      });
      continue;
    }

    const container = deep ? undefined : containerOf(body);
    if (container) {
      at += 1;
      const inner: string[] = [];
      let inside = 1;
      while (at < lines.length) {
        const next = lines[at]!.trim();
        at += 1;
        if (/^:{3,}$/u.test(next) && next.length >= container.fence.length) { inside -= 1; if (inside === 0) break; }
        else if (containerOf(next)) inside += 1;
        inner.push(lines[at - 1]!);
      }
      const children = blocksOf(inner, base + start + 1, `${id}.`, atEnd(), context);
      const tone = callouts.get(container.name);
      const title = container.title ? inlinesOf(container.title, context) : undefined;
      if (!tone) blocks.push({ ...place, type: "toggle", summary: title ?? [], children });
      else blocks.push({ ...place, type: "callout", tone, ...(title ? { title } : {}), children });
      continue;
    }

    if (body.startsWith(">") && !deep) {
      const inner: string[] = [];
      while (at < lines.length) {
        const next = lines[at]!;
        const mark = /^ {0,3}> ?(.*)$/u.exec(next);
        if (mark) inner.push(mark[1]!);
        else if (next.trim() && inner[inner.length - 1]?.trim() && !startsBlock(next, context)) inner.push(next);
        else break;
        at += 1;
      }
      blocks.push(quoteOf(inner, place, atEnd(), context));
      continue;
    }

    const marker = deep ? undefined : markerOf(line);
    if (marker) {
      const items: ListItem[] = [];
      let loose = false;
      while (at < lines.length) {
        const own = markerOf(lines[at]!);
        if (!own || own.kind !== marker.kind) break;
        const itemStart = at;
        let content = own.content;
        let nested = false;
        const inner = [own.rest];
        at += 1;
        while (at < lines.length) {
          const next = lines[at]!;
          const indented = columns(next);
          if (!next.trim()) inner.push("");
          else if (indented >= content) inner.push(strip(next, content));
          // A list only two columns in under `1.` was meant to go under it.
          else if (!nested && indented >= own.indent + 2 && markerOf(strip(next, indented))) { nested = true; content = indented; inner.push(strip(next, indented)); }
          else if (!inner[inner.length - 1]!.trim() || markerOf(next) || startsBlock(next, context)) break;
          else inner.push(next.trimStart());
          at += 1;
        }
        let blanks = 0;
        while (inner.length > 1 && !inner[inner.length - 1]!.trim()) { inner.pop(); blanks += 1; }
        const last = atEnd();
        const itemId = `${id}.${items.length}`;
        const item: ListItem = { id: itemId, line: base + itemStart, children: [] };
        const task = /^\[([ xX])\](?:[ \t]+(.*))?$/u.exec(inner[0]!);
        if (task) { item.checked = task[1] !== " "; inner[0] = task[2] ?? ""; }
        item.children = blocksOf(inner, base + itemStart, `${itemId}.`, last, context);
        items.push(item);
        const more = at < lines.length ? markerOf(lines[at]!) : undefined;
        if ((blanks > 0 && more?.kind === marker.kind) || item.children.filter((child) => child.type === "paragraph").length > 1) loose = true;
      }
      blocks.push({ ...place, type: "list", ordered: marker.ordered, ...(marker.ordered && marker.start !== 1 ? { start: marker.start } : {}), ...(loose ? { loose } : {}), items });
      continue;
    }

    // The head is written and the line under it is still on its way: it is a table already.
    const growing = tail && context.streaming && body.startsWith("|") && lines.slice(at + 1).every((next) => /^[\s|:-]*$/u.test(next));
    if (body.includes("|") && (isDivider(lines[at + 1]) || growing)) {
      const head = cellsOf(body);
      const divider = isDivider(lines[at + 1]) ? cellsOf(lines[at + 1]!.trim()) : [];
      if (head.length > 0 && (growing || divider.length === head.length)) {
        at += 1;
        if (growing) at = lines.length;
        else at += 1;
        const rows: string[][] = [];
        while (at < lines.length && lines[at]!.includes("|") && lines[at]!.trim()) {
          const cells = cellsOf(lines[at]!.trim());
          rows.push(head.map((_, column) => cells[column] ?? ""));
          at += 1;
        }
        const ending = atEnd();
        blocks.push({
          ...place, type: "table",
          align: head.map((_, column) => alignOf(divider[column])),
          head: head.map((cell) => inlinesOf(cell, context, ending && rows.length === 0)),
          rows: rows.map((row, r) => row.map((cell) => inlinesOf(cell, context, ending && r === rows.length - 1))),
        });
        continue;
      }
    }

    const text: string[] = [];
    let level = 0;
    while (at < lines.length) {
      const next = lines[at]!;
      if (!next.trim()) break;
      if (text.length > 0) {
        // In a message a line is a line: agents often put one right under a passage. In a file it makes the passage a heading.
        const under = !(context.basic && context.breaks) && columns(next) < 4 ? /^(?:(=+)|(-+))$/u.exec(next.trim()) : null;
        if (under) {
          const half = tail && context.streaming && at === lines.length - 1 && next.trim().length < 3;
          at += 1;
          if (!half) level = under[1] ? 1 : 2;
          break;
        }
        if (startsBlock(next, context) || (next.includes("|") && isDivider(lines[at + 1]))) break;
      }
      text.push(next.trimStart());
      at += 1;
    }
    const children = inlinesOf(text.join("\n").trimEnd(), context, atEnd());
    if (children.length === 0) continue;
    if (level > 0) blocks.push({ ...place, id: context.named(slug(children)), type: "heading", level: level as 1, children });
    else blocks.push(paragraphOf(children, place, context));
  }
  return blocks;
}

function paragraphOf(children: Inline[], place: { id: string; line: number }, context: Context): Block {
  const [only] = children;
  if (children.length === 1 && only!.type === "image") {
    return { ...place, type: "figure", src: only.src, alt: only.alt, ...(only.title ? { caption: inlinesOf(only.title, context) } : {}) };
  }
  return { ...place, type: "paragraph", children };
}

function quoteOf(inner: string[], place: { id: string; line: number }, tail: boolean, context: Context): Block {
  const first = inner.findIndex((line) => line.trim());
  const alert = first < 0 ? null : /^\[!([a-z]+)\]([+-])?[ \t]*(.*)$/iu.exec(inner[first]!.trim());
  const tone = alert && callouts.get(alert[1]!.toLowerCase());
  if (alert && tone) {
    const title = alert[3] ? inlinesOf(alert[3], context) : undefined;
    const fold = alert[2] === "-" ? "closed" as const : alert[2] === "+" ? "open" as const : undefined;
    return {
      ...place, type: "callout", tone, ...(title ? { title } : {}), ...(fold ? { fold } : {}),
      children: blocksOf(inner.slice(first + 1), place.line + first + 1, `${place.id}.`, tail, context),
    };
  }
  let end = inner.length;
  while (end > 0 && !inner[end - 1]!.trim()) end -= 1;
  const source = /^\s*(?:—{1,2}|――|--)[ \t]*([^\s—-].*)$/u.exec(inner[end - 1] ?? "");
  if (source && inner.slice(0, end - 1).some((line) => line.trim())) {
    return {
      ...place, type: "quote",
      children: blocksOf(inner.slice(0, end - 1), place.line, `${place.id}.`, false, context),
      source: inlinesOf(source[1]!, context, tail),
    };
  }
  return { ...place, type: "quote", children: blocksOf(inner, place.line, `${place.id}.`, tail, context) };
}

function codeInfo(info: string): { language?: string; title?: string } {
  const text = info.trim();
  if (!text) return {};
  const title = /\b(?:title|file(?:name)?)=(?:"([^"]*)"|'([^']*)'|(\S+))/u.exec(text);
  const [word] = text.split(/[\s{]/u);
  const pair = /^([\w#+-]+):(.+)$/u.exec(word!);
  const language = (pair ? pair[1]! : word!.includes("=") ? "" : word!).toLowerCase();
  const name = title?.[1] ?? title?.[2] ?? title?.[3] ?? pair?.[2];
  return { ...(language ? { language } : {}), ...(name ? { title: name } : {}) };
}

/// A row by its cells. A pipe in code, or one that is escaped, belongs to its cell.
function cellsOf(line: string): string[] {
  const cells: string[] = [];
  let cell = "";
  let code = 0;
  for (let at = line.startsWith("|") ? 1 : 0; at < line.length; at += 1) {
    const char = line[at];
    if (char === "\\" && line[at + 1] === "|") { cell += "|"; at += 1; continue; }
    if (char === "`") {
      let run = 1;
      while (line[at + run] === "`") run += 1;
      if (code === run) code = 0;
      else if (code === 0 && line.indexOf("`".repeat(run), at + run) >= 0) code = run;
      cell += "`".repeat(run);
      at += run - 1;
      continue;
    }
    if (char === "|" && code === 0) { cells.push(cell.trim()); cell = ""; continue; }
    cell += char;
  }
  if (cell.trim()) cells.push(cell.trim());
  return cells;
}

function alignOf(divider: string | undefined): Align | undefined {
  if (!divider) return undefined;
  const left = divider.startsWith(":");
  const right = divider.endsWith(":");
  return left && right ? "center" : right ? "right" : left ? "left" : undefined;
}

// Inside a line.

interface Run {
  type: "run";
  char: string;
  count: number;
  size: number;
  opens: boolean;
  closes: boolean;
}
type Piece = Inline | Run;

const tags = new Map<string, SpanType | "code" | "key">([
  ["sup", "superscript"], ["sub", "subscript"], ["mark", "mark"], ["u", "underline"], ["ins", "underline"],
  ["b", "strong"], ["strong", "strong"], ["i", "emphasis"], ["em", "emphasis"], ["s", "strike"], ["del", "strike"],
  ["code", "code"], ["kbd", "key"],
]);

const entities = new Map(Object.entries({
  amp: "&", lt: "<", gt: ">", quot: "\"", apos: "'", nbsp: "\u00a0", ensp: "\u2002", emsp: "\u2003", copy: "©", reg: "®", trade: "™",
  hellip: "…", mdash: "—", ndash: "–", middot: "·", bull: "•", times: "×", divide: "÷", deg: "°", plusmn: "±",
  larr: "←", rarr: "→", uarr: "↑", darr: "↓", laquo: "«", raquo: "»", ldquo: "“", rdquo: "”", lsquo: "‘", rsquo: "’", yen: "¥", euro: "€",
}));

const plainRun = /[^\\`*_~=[!<&$\nhHwW]+/uy;
const webAddress = /(?:https?:\/\/|www\.)[^\s<>"'`|\\^{}\p{Script=Han}\u3000-\u303f\uff00-\uffef“”‘’…—]+/iuy;

/// One passage's words, for a line that is no document of its own.
export function parseInline(text: string, options: MarkdownOptions = {}): Inline[] {
  return inlinesOf(text, contextOf(options), options.streaming);
}

function inlinesOf(text: string, context: Context, last = false, inLink = false): Inline[] {
  const tail = last && context.streaming;
  const pieces: Piece[] = [];
  let buffer = "";
  let at = 0;
  const push = (piece: Piece) => {
    if (buffer) pieces.push({ type: "text", text: buffer });
    buffer = "";
    pieces.push(piece);
  };
  const append = (inlines: Inline[]) => inlines.forEach(push);

  while (at < text.length) {
    plainRun.lastIndex = at;
    const plain = plainRun.exec(text)?.[0];
    if (plain) { buffer += plain; at += plain.length; continue; }
    const char = text[at]!;
    const next = text[at + 1];

    if (char === "\\") {
      if (next === "\n") { push({ type: "break" }); at += 2; continue; }
      if (next === "(" && !context.basic) {
        const end = text.indexOf("\\)", at + 2);
        if (end > at + 2) { push({ type: "math", text: text.slice(at + 2, end).trim() }); at = end + 2; continue; }
      }
      if (next !== undefined && /[!-/:-@[-`{-~]/u.test(next)) { buffer += next; at += 2; continue; }
      buffer += char; at += 1; continue;
    }

    if (char === "\n") {
      const hard = context.breaks || / {2,}$/u.test(buffer);
      buffer = buffer.trimEnd();
      at += 1;
      while (text[at] === " " || text[at] === "\t") at += 1;
      if (hard) push({ type: "break" });
      else {
        const before = buffer ? [...buffer.slice(-2)].pop() ?? "" : lastChar(pieces);
        const after = /^[*_~=`[]*(.)/su.exec(text.slice(at, at + 12))?.[1] ?? " ";
        if (!(cjk.test(before) && cjk.test(after))) buffer += " ";
      }
      continue;
    }

    if (char === "`") {
      let run = 1;
      while (text[at + run] === "`") run += 1;
      const from = at + run;
      let end = -1;
      for (let look = text.indexOf("`", from); look >= 0;) {
        let length = 1;
        while (text[look + length] === "`") length += 1;
        if (length === run) { end = look; break; }
        look = text.indexOf("`", look + length);
      }
      if (end < 0 && !tail) { buffer += "`".repeat(run); at = from; continue; }
      let code = text.slice(from, end < 0 ? undefined : end).replace(/\n/gu, " ");
      if (code.startsWith(" ") && code.endsWith(" ") && code.trim()) code = code.slice(1, -1);
      if (code) push({ type: "code", text: code });
      at = end < 0 ? text.length : end + run;
      continue;
    }

    if (context.basic && (char === "$" || char === "&" || char === "=")) { buffer += char; at += 1; continue; }

    if (char === "$") {
      const math = /^\$(?![\s$])((?:[^$\\\n]|\\.)*[^\s\\$])\$(?!\d)/u.exec(text.slice(at, at + 400));
      if (math) { push({ type: "math", text: math[1]! }); at += math[0].length; continue; }
      buffer += char; at += 1; continue;
    }

    if (char === "&") {
      const entity = /^&(?:#(\d{1,7})|#x([\da-f]{1,6})|([a-z]+));/iu.exec(text.slice(at, at + 12));
      const code = entity && (entity[1] ? Number(entity[1]) : entity[2] ? parseInt(entity[2], 16) : 0);
      const value = entity && (code ? (code <= 0x10ffff ? String.fromCodePoint(code) : undefined) : entities.get(entity[3] ?? ""));
      if (entity && value) { buffer += value; at += entity[0].length; }
      else { buffer += char; at += 1; }
      continue;
    }

    if (char === "<") {
      const rest = text.slice(at);
      const link = /^<([a-z][a-z\d+.-]{1,31}:[^\s<>]*)>/iu.exec(rest);
      const mail = /^<([\w.+-]+@[\w-]+(?:\.[\w-]+)+)>/u.exec(rest);
      if (!link && !mail && context.basic) { buffer += char; at += 1; continue; }
      const line = /^<br\s*\/?>/iu.exec(rest);
      const comment = /^<!--[\s\S]*?-->/u.exec(rest);
      const tag = /^<([a-z]+)>/iu.exec(rest);
      const kind = tag && tags.get(tag[1]!.toLowerCase());
      if (link) { push({ type: "link", href: link[1]!, children: [{ type: "text", text: link[1]! }] }); at += link[0].length; continue; }
      if (mail) { push({ type: "link", href: `mailto:${mail[1]}`, children: [{ type: "text", text: mail[1]! }] }); at += mail[0].length; continue; }
      if (line) { push({ type: "break" }); at += line[0].length; continue; }
      if (comment) { at += comment[0].length; continue; }
      if (tag && kind) {
        const close = rest.toLowerCase().indexOf(`</${tag[1]!.toLowerCase()}>`, tag[0].length);
        if (close >= 0) {
          const inner = rest.slice(tag[0].length, close);
          if (kind === "code" || kind === "key") push({ type: kind, text: inner });
          else push({ type: kind, children: inlinesOf(inner, context, false, inLink) });
          at += close + tag[1]!.length + 3;
          continue;
        }
      }
      buffer += char; at += 1; continue;
    }

    if (char === "[" || (char === "!" && next === "[")) {
      const image = char === "!";
      const open = image ? at + 1 : at;
      if (!image) {
        const note = next === "^" ? /^\[\^([^\]\s]+)\]/u.exec(text.slice(at, at + labelReach)) : null;
        if (note && (context.notes.has(note[1]!) || (context.streaming && !context.basic))) {
          if (!context.noted.includes(note[1]!)) context.noted.push(note[1]!);
          push({ type: "footnote", id: note[1]! });
          at += note[0].length;
          continue;
        }
        const cite = context.basic || next !== "@" ? null : /^\[(@[^\s\];,；，]+(?:\s*[;,；，]\s*@[^\s\];,；，]+)*)\]/u.exec(text.slice(at));
        // One that an address follows is a link: a package's name is written so, `[@types/node](…)`.
        if (cite && text[at + cite[0].length] !== "(") {
          const ids = cite[1]!.split(/[;,；，]/u).map((part) => part.trim().slice(1));
          for (const id of ids) if (!context.cited.includes(id)) context.cited.push(id);
          push({ type: "citation", ids });
          at += cite[0].length;
          continue;
        }
      }
      const close = closingBracket(text, open);
      if (close < 0) {
        // A link half written shows its words now and its brackets never.
        if (tail && !inLink && !text.slice(open).includes("\n")) {
          if (!image) append(inlinesOf(text.slice(open + 1), context, true, true));
          at = text.length;
          continue;
        }
        buffer += image ? "![" : "["; at = open + 1; continue;
      }
      const label = text.slice(open + 1, close);
      const target = targetOf(text, close + 1, label, context);
      if (target) {
        if (image) push({ type: "image", src: target.href, alt: plainText(inlinesOf(label, context)), ...(target.title ? { title: target.title } : {}) });
        else if (inLink) append(inlinesOf(label, context, false, true));
        else push({ type: "link", href: target.href, ...(target.title ? { title: target.title } : {}), children: inlinesOf(label, context, false, true) });
        at = target.end;
        continue;
      }
      if (tail && text[close + 1] === "(") {
        if (!image) append(inlinesOf(label, context, false, true));
        at = text.length;
        continue;
      }
      buffer += image ? "![" : "["; at = open + 1; continue;
    }

    if (char === "*" || char === "_" || char === "~" || char === "=") {
      let size = 1;
      while (text[at + size] === char) size += 1;
      const before = at === 0 ? "" : [...text.slice(Math.max(0, at - 2), at)].pop() ?? "";
      const after = at + size < text.length ? String.fromCodePoint(text.codePointAt(at + size) ?? 32) : "";
      at += size;
      if ((char === "~" || char === "=") && size !== 2) { buffer += char.repeat(size); continue; }
      push({ type: "run", char, count: size, size, ...flank(char, before, after) });
      continue;
    }

    if (/[hw]/iu.test(char) && !inLink && !/[\p{L}\p{N}_]$/u.test(cjk.test(text[at - 1] ?? "") ? "" : text[at - 1] ?? "")) {
      webAddress.lastIndex = at;
      let href = webAddress.exec(text)?.[0];
      if (href) {
        href = href.replace(/[.,;:!?*_~]+$/u, "");
        while (href.endsWith(")") && (href.match(/\)/gu)?.length ?? 0) > (href.match(/\(/gu)?.length ?? 0)) href = href.slice(0, -1);
        if (/\.|localhost/u.test(href)) {
          push({ type: "link", href: /^www\./iu.test(href) ? `https://${href}` : href, children: [{ type: "text", text: href }] });
          at += href.length;
          continue;
        }
      }
    }
    buffer += char;
    at += 1;
  }
  if (buffer) pieces.push({ type: "text", text: buffer });
  return pair(pieces, tail);
}

function lastChar(pieces: Piece[]): string {
  const last = pieces.findLast((piece): piece is Inline => piece.type !== "run");
  return last ? [...plainText([last]).slice(-2)].pop() ?? "" : "";
}

/// Whether a run of signs beside punctuation may open or close. Han has no space between words, so standing against it is a word's edge too.
function flank(char: string, before: string, after: string): { opens: boolean; closes: boolean } {
  const spaceBefore = !before || /\s/u.test(before);
  const spaceAfter = !after || /\s/u.test(after);
  const markBefore = punctuation.test(before);
  const markAfter = punctuation.test(after);
  const left = !spaceAfter && (!markAfter || spaceBefore || markBefore || cjk.test(before));
  const right = !spaceBefore && (!markBefore || spaceAfter || markAfter || cjk.test(after));
  if (char !== "_") return { opens: left, closes: right };
  return { opens: left && (!right || markBefore), closes: right && (!left || markAfter) };
}

function closingBracket(text: string, open: number): number {
  if (!text.includes("]", open)) return -1;
  let deep = 0;
  const reach = Math.min(text.length, open + labelReach);
  for (let at = open; at < reach; at += 1) {
    const char = text[at];
    if (char === "\\") at += 1;
    else if (char === "`") {
      let run = 1;
      while (text[at + run] === "`") run += 1;
      const end = text.indexOf("`".repeat(run), at + run);
      at = end < 0 ? at + run - 1 : end + run - 1;
    } else if (char === "[") deep += 1;
    else if (char === "]") { deep -= 1; if (deep === 0) return at; }
  }
  return -1;
}

const unescape = (text: string): string => text.replace(/\\([!-/:-@[-`{-~])/gu, "$1");

function targetOf(text: string, from: number, label: string, context: Context): { href: string; title?: string; end: number } | undefined {
  if (text[from] === "(") {
    let at = from + 1;
    const skip = () => { while (/\s/u.test(text[at] ?? "")) at += 1; };
    skip();
    let href = "";
    if (text[at] === "<") {
      const end = text.indexOf(">", at);
      if (end < 0) return undefined;
      href = text.slice(at + 1, end);
      at = end + 1;
    } else {
      let deep = 0;
      const start = at;
      while (at < text.length && !/\s/u.test(text[at]!)) {
        if (text[at] === "\\") at += 1;
        else if (text[at] === "(") deep += 1;
        else if (text[at] === ")") { if (deep === 0) break; deep -= 1; }
        at += 1;
      }
      href = text.slice(start, at);
    }
    skip();
    let title: string | undefined;
    const quote = text[at];
    if (quote === "\"" || quote === "'") {
      let end = at + 1;
      while (end < text.length && text[end] !== quote) end += text[end] === "\\" ? 2 : 1;
      if (end >= text.length) return undefined;
      title = unescape(text.slice(at + 1, end));
      at = end + 1;
      skip();
    }
    return text[at] === ")" ? { href: unescape(href), title, end: at + 1 } : undefined;
  }
  const full = text[from] === "[" ? closingBracket(text, from) : -1;
  const name = full > from + 1 ? text.slice(from + 1, full) : label;
  const known = context.links.get(linkKey(name));
  return known && { ...known, end: full >= 0 ? full + 1 : from };
}

/// Pairs the signs. One with no partner stays the text it is; where the words are still arriving, one that opened reaches to the end.
function pair(pieces: Piece[], tail: boolean): Inline[] {
  if (tail) {
    const last = pieces[pieces.length - 1];
    if (last?.type === "run") {
      // `**word*` lacks one sign: it does not close yet.
      const opener = pieces.slice(0, -1).findLast((piece): piece is Run => piece.type === "run" && piece.char === last.char && piece.opens);
      if (opener && opener.count > last.count) pieces.pop();
    }
  }
  for (let at = 0; at < pieces.length; at += 1) {
    const closer = pieces[at]!;
    if (closer.type !== "run" || !closer.closes) continue;
    while (closer.count > 0) {
      let from = at - 1;
      for (; from >= 0; from -= 1) {
        const opener = pieces[from]!;
        if (opener.type !== "run" || opener.char !== closer.char || !opener.opens || opener.count === 0) continue;
        const uneven = (opener.closes || closer.opens) && (opener.size + closer.size) % 3 === 0 && !(opener.size % 3 === 0 && closer.size % 3 === 0);
        if (!uneven) break;
      }
      if (from < 0) break;
      const opener = pieces[from] as Run;
      const use = Math.min(2, opener.count, closer.count);
      const children = settle(pieces.slice(from + 1, at));
      opener.count -= use;
      closer.count -= use;
      pieces.splice(from + 1, at - from - 1, { type: spanOf(closer.char, use), children });
      at = from + 2;
    }
  }
  if (tail) {
    // A sign at the very end is most likely about to open; the next character will tell.
    if (pieces[pieces.length - 1]?.type === "run") pieces.pop();
    for (let at = pieces.length - 1; at >= 0; at -= 1) {
      const opener = pieces[at]!;
      if (opener.type !== "run" || !opener.opens || opener.count === 0) continue;
      let children = settle(pieces.splice(at + 1));
      for (let left = opener.count; left > 0 && children.length > 0; left -= 2) children = [{ type: spanOf(opener.char, Math.min(2, left)), children }];
      opener.count = 0;
      pieces.push(...children);
    }
  }
  return settle(pieces);
}

function spanOf(char: string, count: number): SpanType {
  if (char === "~") return "strike";
  if (char === "=") return "mark";
  return count === 2 ? "strong" : "emphasis";
}

function settle(pieces: Piece[]): Inline[] {
  const inlines: Inline[] = [];
  for (const piece of pieces) {
    const inline: Inline = piece.type === "run" ? { type: "text", text: piece.char.repeat(piece.count) } : piece;
    const last = inlines[inlines.length - 1];
    if (inline.type === "text") {
      if (!inline.text) continue;
      if (last?.type === "text") { inlines[inlines.length - 1] = { type: "text", text: last.text + inline.text }; continue; }
    }
    inlines.push(inline);
  }
  return inlines;
}

/// Markdown as plain words, for a search, a summary or a voice.
export function markdownText(text: string, options?: MarkdownOptions): string {
  return leavesOf(parseMarkdown(text, options)).map((leaf) => leaf.text).join("\n");
}

/// How a message begins, without its marks and on one line, for a list or a quotation. Only as much as it needs is read.
export function previewText(text: string, most = 400): string {
  const start = text.slice(0, most * 4).replace(/!\[([^\]]*)\]\([^)]*\)/gu, "$1");
  // Words cut off are read as still arriving, so half a link shows no address.
  return markdownText(start, { basic: true, streaming: text.length > most * 4 })
    // The marks left alone in words that begin halfway.
    .replace(/(?<=\S)\*\*(?=\s|$)|(?<=\s|^)\*\*(?=\S)/gu, "").replace(/\s+/gu, " ").trim().slice(0, most);
}
