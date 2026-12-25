import { clamp } from "../core/base.ts";
import { emptyDoc, isList, isMention, makeBlock, maxIndent, numbersOf, tidyPieces } from "./model.ts";
import type { Block, BlockType, Doc, MarkName, Mention, Piece, TextPiece } from "./model.ts";
import { normalizeLink } from "./rules.ts";

/* ---------- 纯文字 ---------- */

export function toText(doc: Doc): string {
  const numbers = numbersOf(doc);
  return doc.map((block, at) => {
    if (block.type === "divider") return "———";
    if (block.type === "picture") return block.alt || block.src || "";
    const text = block.pieces.map((piece) => (isMention(piece) ? `@${piece.mention.label}` : piece.text)).join("");
    const pad = "  ".repeat(block.indent ?? 0);
    if (block.type === "bullet") return `${pad}• ${text}`;
    if (block.type === "number") return `${pad}${numbers[at]}. ${text}`;
    if (block.type === "todo") return `${pad}${block.done ? "☑" : "☐"} ${text}`;
    return pad + text;
  }).join("\n");
}

export function fromText(text: string): Doc {
  const lines = text.replace(/\r\n?/g, "\n").split("\n");
  return lines.map((line) => makeBlock("paragraph", line ? [{ text: line }] : []));
}

/* ---------- Markdown ---------- */

const escaped = (text: string) => text.replace(/([\\`*~[\]])/g, "\\$1").replace(/(^|\s)_|_(?=\s|$)/g, (part) => part.replace("_", "\\_"));

function inlineMarkdown(pieces: readonly Piece[]): string {
  return pieces.map((piece) => {
    if (isMention(piece)) {
      const { kind, id, label } = piece.mention;
      return `[@${escaped(label)}](mention:${encodeURIComponent(kind)}/${encodeURIComponent(id)})`;
    }
    const marks = piece.marks ?? [];
    // 记号贴着空格不成立，空格挪到外面
    const [, lead = "", core = "", tail = ""] = /^(\s*)([\s\S]*?)(\s*)$/.exec(piece.text)!;
    if (!core) return piece.text;
    let out: string;
    if (marks.includes("code")) {
      const fence = "`".repeat(Math.max(0, ...[...core.matchAll(/`+/g)].map((run) => run[0].length)) + 1);
      const pad = /^`|`$/.test(core) ? " " : "";
      out = `${fence}${pad}${core}${pad}${fence}`;
    } else out = escaped(core);
    if (marks.includes("strike")) out = `~~${out}~~`;
    if (marks.includes("underline")) out = `<u>${out}</u>`;
    if (marks.includes("italic")) out = `*${out}*`;
    if (marks.includes("bold")) out = `**${out}**`;
    if (piece.link) out = `[${out}](${piece.link.replace(/[()\s]/g, encodeURIComponent).replace(/\(/g, "%28").replace(/\)/g, "%29")})`;
    return lead + out + tail;
  }).join("");
}

export function toMarkdown(doc: Doc): string {
  const numbers = numbersOf(doc);
  const parts: { text: string; tight: string }[] = doc.map((block, at) => {
    const body = inlineMarkdown(block.pieces);
    const pad = "  ".repeat(block.indent ?? 0);
    switch (block.type) {
      case "heading1": return { text: `# ${body}`, tight: "" };
      case "heading2": return { text: `## ${body}`, tight: "" };
      case "heading3": return { text: `### ${body}`, tight: "" };
      case "bullet": return { text: `${pad}- ${body.replace(/\n/g, `\n${pad}  `)}`, tight: "list" };
      case "number": return { text: `${pad}${numbers[at]}. ${body.replace(/\n/g, `\n${pad}  `)}`, tight: "list" };
      case "todo": return { text: `${pad}- [${block.done ? "x" : " "}] ${body.replace(/\n/g, `\n${pad}  `)}`, tight: "list" };
      case "quote": return { text: body.split("\n").map((line) => `> ${line}`).join("\n"), tight: "quote" };
      case "code": {
        const text = block.pieces.map((piece) => (isMention(piece) ? "" : piece.text)).join("");
        const fence = "`".repeat(Math.max(3, ...[...text.matchAll(/`+/g)].map((run) => run[0].length + 1)));
        return { text: `${fence}${block.language ?? ""}\n${text}\n${fence}`, tight: "" };
      }
      case "divider": return { text: "---", tight: "" };
      case "picture": return { text: `![${escaped(block.alt ?? "")}](${block.src ?? ""})`, tight: "" };
      // 正文开头像记号的字要转义，读回来才还是正文
      default: return { text: body.replace(/^(\s*)([#>+-]|\d+\.)(?=\s)/gm, (_, space: string, mark: string) => `${space}${mark.length > 1 ? mark.replace(".", "\\.") : `\\${mark}`}`), tight: "" };
    }
  });
  let out = "";
  parts.forEach(({ text, tight }, at) => {
    const previous = doc[at - 1];
    // 同一种列表和它的下级紧挨着；换了一种列表要空一行，读回来才分得开
    const close = tight && tight === parts[at - 1]?.tight
      && (tight === "quote" || previous!.type === doc[at]!.type || Boolean(previous!.indent) || Boolean(doc[at]!.indent));
    if (at) out += close ? "\n" : "\n\n";
    out += text;
  });
  return out.replace(/\n{3,}/g, (run, at: number) => (inFence(out, at) ? run : "\n\n")).trim();
}

/** 代码块里的空行要原样留着 */
function inFence(text: string, at: number): boolean {
  return (text.slice(0, at).match(/^`{3,}/gm)?.length ?? 0) % 2 === 1;
}

const inline = /\\([\\`*_~[\]#>+\-.()!])|(`+)([\s\S]*?[^`])\2(?!`)|\[((?:\\.|[^\]\\])*)\]\(([^)\s]+)\)|(\*\*|__)(?=\S)([\s\S]*?\S)\6|~~(?=\S)([\s\S]*?\S)~~|<u>([\s\S]*?)<\/u>|\*(?=\S)([^*]*?[^\s*])\*(?!\*)|(?<![\w])_(?=\S)([^_]*?[^\s_])_(?![\w])/;

export function readInline(text: string, marks: readonly MarkName[] = [], link?: string): Piece[] {
  const out: Piece[] = [];
  const say = (part: string) => {
    if (part) out.push({ text: part, ...(marks.length ? { marks } : {}), ...(link ? { link } : {}) });
  };
  let rest = text;
  while (rest) {
    const found = inline.exec(rest);
    if (!found) break;
    say(rest.slice(0, found.index));
    const [all, plain, , code, label, href, , bold, strike, under, star, dash] = found;
    const inner = (part: string, mark: MarkName) => readInline(part, marks.includes(mark) ? marks : [...marks, mark], link);
    if (plain !== undefined) say(plain);
    else if (code !== undefined) out.push({ text: code.replace(/^ (?=.*[^ ])([\s\S]*) $/, "$1"), marks: [...marks, "code"], ...(link ? { link } : {}) });
    else if (href !== undefined) {
      const mention = /^mention:([^/]+)\/(.+)$/.exec(href);
      const name = (label ?? "").replace(/\\(.)/g, "$1");
      if (mention) out.push({ mention: { kind: decodeURIComponent(mention[1]!), id: decodeURIComponent(mention[2]!), label: name.replace(/^@/, "") } });
      else {
        const safe = normalizeLink(href);
        out.push(...readInline(label ?? "", marks, safe ?? link));
      }
    } else if (bold !== undefined) out.push(...inner(bold, "bold"));
    else if (strike !== undefined) out.push(...inner(strike, "strike"));
    else if (under !== undefined) out.push(...inner(under, "underline"));
    else out.push(...inner(star ?? dash ?? "", "italic"));
    rest = rest.slice(found.index + all.length);
  }
  say(rest);
  return tidyPieces(out);
}

export function fromMarkdown(source: string): Doc {
  const lines = source.replace(/\r\n?/g, "\n").replace(/\t/g, "  ").split("\n");
  const out: Block[] = [];
  let open: { type: BlockType; lines: string[]; rest: Partial<Block> } | null = null;
  const close = () => {
    if (open) out.push(makeBlock(open.type, readInline(open.lines.join("\n")), open.rest));
    open = null;
  };
  // 不同写法的缩进量不同，按出现过的宽度排层级
  let widths: number[] = [];
  const depthOf = (space: number) => {
    widths = widths.filter((width) => width < space);
    widths.push(space);
    return clamp(widths.length - 1, 0, maxIndent);
  };
  for (let at = 0; at < lines.length; at += 1) {
    const line = lines[at]!;
    const fence = /^\s*(`{3,}|~{3,})\s*([\w+#.-]*)\s*$/.exec(line);
    if (fence) {
      close();
      const body: string[] = [];
      at += 1;
      while (at < lines.length && !new RegExp(`^\\s*${fence[1]![0]}{${fence[1]!.length},}\\s*$`).test(lines[at]!)) body.push(lines[at++]!);
      const text = body.join("\n");
      out.push(makeBlock("code", text ? [{ text }] : [], fence[2] ? { language: fence[2] } : {}));
      continue;
    }
    if (!line.trim()) {
      close();
      continue;
    }
    const heading = /^(#{1,6})\s+(.*?)\s*#*$/.exec(line);
    if (heading) {
      close();
      widths = [];
      out.push(makeBlock(`heading${Math.min(3, heading[1]!.length)}` as BlockType, readInline(heading[2]!)));
      continue;
    }
    if (/^\s*([-*_])(?:\s*\1){2,}\s*$/.test(line)) {
      close();
      out.push(makeBlock("divider"));
      continue;
    }
    const picture = /^\s*!\[((?:\\.|[^\]\\])*)\]\(([^)\s]+)\)\s*$/.exec(line);
    if (picture && /^(?:https?:|data:image\/|blob:)/.test(picture[2]!)) {
      close();
      out.push(makeBlock("picture", [], { src: picture[2], alt: picture[1]!.replace(/\\(.)/g, "$1") }));
      continue;
    }
    const item = /^(\s*)(?:[-*+]|(\d+)[.)])\s+(?:\[([ xX])\]\s+)?(.*)$/.exec(line);
    if (item) {
      close();
      const type: BlockType = item[3] !== undefined ? "todo" : item[2] ? "number" : "bullet";
      open = { type, lines: [item[4]!], rest: { indent: depthOf(item[1]!.length), ...(type === "todo" ? { done: item[3] !== " " } : {}) } };
      continue;
    }
    const quote = /^\s*>\s?(.*)$/.exec(line);
    if (quote) {
      if (open?.type !== "quote") close();
      if (open) (open as { lines: string[] }).lines.push(quote[1]!);
      else open = { type: "quote", lines: [quote[1]!], rest: {} };
      continue;
    }
    // 接着上一行：列表项的续行去掉缩进
    if (open && (open.type === "paragraph" || isList(open.type))) open.lines.push(line.trimStart());
    else {
      close();
      widths = [];
      open = { type: "paragraph", lines: [line], rest: {} };
    }
  }
  close();
  return out.length ? out : emptyDoc();
}

/** 一段纯文字是不是写着 Markdown。只看行首的结构记号，免得把普通文字里的星号当真。 */
export function looksLikeMarkdown(text: string): boolean {
  const lines = text.split(/\r?\n/);
  return lines.some((line) => /^\s*(?:#{1,6}\s+\S|```|[-*+]\s+\[[ xX]\]\s|>\s+\S)/.test(line))
    || lines.filter((line) => /^\s*(?:[-*+]|\d+[.)])\s+\S/.test(line)).length > 1
    || /\[[^\]\n]+\]\(https?:\/\/[^)\s]+\)|\*\*[^*\n]+\*\*/.test(text);
}

/* ---------- HTML ---------- */

const safe = (text: string) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

function inlineHtml(pieces: readonly Piece[]): string {
  return pieces.map((piece) => {
    if (isMention(piece)) {
      const { kind, id, label } = piece.mention;
      return `<span data-mention-kind="${safe(kind)}" data-mention-id="${safe(id)}">@${safe(label)}</span>`;
    }
    let out = safe(piece.text).replace(/\n/g, "<br>");
    const marks = piece.marks ?? [];
    if (marks.includes("code")) out = `<code>${out}</code>`;
    if (marks.includes("strike")) out = `<s>${out}</s>`;
    if (marks.includes("underline")) out = `<u>${out}</u>`;
    if (marks.includes("italic")) out = `<em>${out}</em>`;
    if (marks.includes("bold")) out = `<strong>${out}</strong>`;
    return piece.link ? `<a href="${safe(piece.link)}">${out}</a>` : out;
  }).join("");
}

export function toHtml(doc: Doc): string {
  let out = "";
  const lists: string[] = [];
  const closeTo = (depth: number) => {
    while (lists.length > depth) out += `</li></${lists.pop()}>`;
  };
  for (const block of doc) {
    if (isList(block.type)) {
      const depth = (block.indent ?? 0) + 1;
      const tag = block.type === "number" ? "ol" : "ul";
      closeTo(depth);
      if (lists.length === depth && lists[depth - 1] !== tag) closeTo(depth - 1);
      if (lists.length === depth) out += "</li><li>";
      while (lists.length < depth) {
        out += `<${tag}><li>`;
        lists.push(tag);
      }
      if (block.type === "todo") out += `<input type="checkbox" disabled${block.done ? " checked" : ""}> `;
      out += inlineHtml(block.pieces);
      continue;
    }
    closeTo(0);
    const body = inlineHtml(block.pieces);
    if (block.type.startsWith("heading")) out += `<h${block.type.slice(-1)}>${body}</h${block.type.slice(-1)}>`;
    else if (block.type === "quote") out += `<blockquote>${body}</blockquote>`;
    else if (block.type === "code") {
      out += `<pre><code${block.language ? ` class="language-${safe(block.language)}"` : ""}>${safe(block.pieces.map((piece) => (piece as TextPiece).text).join(""))}</code></pre>`;
    } else if (block.type === "divider") out += "<hr>";
    else if (block.type === "picture") out += `<img src="${safe(block.src ?? "")}" alt="${safe(block.alt ?? "")}">`;
    else out += `<p>${body}</p>`;
  }
  closeTo(0);
  return out;
}

const markTags: Record<string, MarkName> = { B: "bold", STRONG: "bold", I: "italic", EM: "italic", U: "underline", INS: "underline", S: "strike", DEL: "strike", STRIKE: "strike", CODE: "code", KBD: "code", TT: "code", SAMP: "code" };
const boxTags = /^(?:P|DIV|SECTION|ARTICLE|HEADER|FOOTER|MAIN|ASIDE|NAV|FIGURE|FIGCAPTION|TABLE|TBODY|THEAD|TFOOT|TR|DL|DT|DD|ADDRESS|DETAILS|SUMMARY|FORM|FIELDSET)$/;
const skipTags = /^(?:STYLE|SCRIPT|NOSCRIPT|TEMPLATE|HEAD|META|LINK|TITLE|IFRAME|OBJECT|SVG|BUTTON|SELECT|TEXTAREA)$/i;

/** 从网页、文档里粘贴：只留结构和认得的样式，其余一律丢掉。解析用的是不会执行脚本、不会取图的空文档。 */
export function fromHtml(html: string): Doc {
  const { body } = new DOMParser().parseFromString(html, "text/html");
  const out: Block[] = [];
  let pieces: Piece[] = [];
  let kind: { type: BlockType; rest: Partial<Block> } = { type: "paragraph", rest: {} };
  let used = false;

  const flush = () => {
    const trimmed = tidyPieces(pieces);
    const first = trimmed[0];
    if (first && !isMention(first)) trimmed[0] = { ...first, text: first.text.trimStart() };
    const last = trimmed[trimmed.length - 1];
    if (last && !isMention(last)) trimmed[trimmed.length - 1] = { ...last, text: last.text.trimEnd() };
    const clean = tidyPieces(trimmed);
    if (clean.length) {
      // 一个列表项里的第二段接着算正文，不再多出一个圆点
      out.push(makeBlock(used && isList(kind.type) ? "paragraph" : kind.type, clean, kind.rest));
      used = true;
    }
    pieces = [];
  };
  const inside = (type: BlockType, rest: Partial<Block>, visit: () => void) => {
    flush();
    const outer = { kind, used };
    kind = { type, rest };
    used = false;
    visit();
    flush();
    ({ kind, used } = outer);
  };

  const visit = (node: Node, marks: readonly MarkName[], link: string | undefined, depth: number): void => {
    if (node.nodeType === Node.TEXT_NODE) {
      const raw = (node.textContent ?? "").replace(/[\s\u200b]+/g, (run) => (run.includes("\u00a0") ? run.replace(/[\n\r\t]/g, "").replace(/\u00a0/g, " ") : " ").replace(/\u200b/g, ""));
      const last = pieces[pieces.length - 1];
      const text = raw.startsWith(" ") && (!last || (!isMention(last) && /\s$/.test(last.text))) ? raw.trimStart() : raw;
      if (text) pieces.push({ text, ...(marks.length ? { marks } : {}), ...(link ? { link } : {}) });
      return;
    }
    if (!(node instanceof Element) && node.nodeType !== Node.ELEMENT_NODE) return;
    const element = node as HTMLElement;
    const tag = element.tagName.toUpperCase();
    if (skipTags.test(tag) || element.hidden || element.style?.display === "none") return;
    const children = (nextMarks = marks, nextLink = link, nextDepth = depth) => {
      for (const child of element.childNodes) visit(child, nextMarks, nextLink, nextDepth);
    };

    const mention: Partial<Mention> = { kind: element.dataset?.mentionKind, id: element.dataset?.mentionId };
    if (mention.kind && mention.id) {
      pieces.push({ mention: { kind: mention.kind, id: mention.id, label: (element.textContent ?? "").replace(/^@/, "") } });
      return;
    }
    if (tag === "BR") {
      pieces.push({ text: "\n" });
      return;
    }
    if (tag === "HR") {
      flush();
      out.push(makeBlock("divider"));
      return;
    }
    if (tag === "IMG") {
      const src = element.getAttribute("src") ?? "";
      if (/^(?:https?:|data:image\/)/.test(src)) {
        flush();
        out.push(makeBlock("picture", [], { src, alt: element.getAttribute("alt") ?? "" }));
      }
      return;
    }
    if (tag === "PRE") {
      flush();
      const text = (element.textContent ?? "").replace(/\n$/, "");
      const language = /language-([\w+#-]+)/.exec(element.querySelector("code")?.className ?? element.className)?.[1];
      out.push(makeBlock("code", text ? [{ text }] : [], language ? { language } : {}));
      return;
    }
    if (/^H[1-6]$/.test(tag)) return inside(`heading${Math.min(3, Number(tag[1]))}` as BlockType, {}, () => children(marks.filter((mark) => mark !== "bold")));
    if (tag === "BLOCKQUOTE") return inside("quote", {}, () => children());
    if (tag === "UL" || tag === "OL") {
      flush();
      return children(marks, link, depth + 1);
    }
    if (tag === "LI") {
      const box = element.querySelector<HTMLInputElement>(":scope > input[type=checkbox], :scope > label > input[type=checkbox], :scope > p > input[type=checkbox]");
      const type: BlockType = box ? "todo" : element.parentElement?.tagName === "OL" ? "number" : "bullet";
      return inside(type, { indent: clamp(depth - 1, 0, maxIndent), ...(box ? { done: box.checked } : {}) }, () => children());
    }
    if (tag === "TD" || tag === "TH") {
      if (element.previousElementSibling) pieces.push({ text: " | " });
      return children();
    }
    if (boxTags.test(tag)) {
      flush();
      children();
      flush();
      return;
    }
    // 行内：标签和写在 style 里的样式都认，style 可以否定标签（谷歌文档整篇包着 font-weight:normal 的 b）
    const next = new Set(marks);
    if (markTags[tag]) next.add(markTags[tag]);
    const { fontWeight = "", fontStyle = "", textDecorationLine = "", textDecoration = "" } = element.style ?? {};
    if (fontWeight) {
      if (fontWeight === "bold" || Number(fontWeight) >= 600) next.add("bold");
      else next.delete("bold");
    }
    if (fontStyle === "italic") next.add("italic");
    else if (fontStyle === "normal") next.delete("italic");
    const lines = textDecorationLine || textDecoration;
    if (lines.includes("line-through")) next.add("strike");
    if (lines.includes("underline") && tag !== "A") next.add("underline");
    children([...next], tag === "A" ? normalizeLink(element.getAttribute("href") ?? "") ?? link : link);
  };

  for (const child of body.childNodes) visit(child, [], undefined, 0);
  flush();
  return out.length ? out : emptyDoc();
}

export function docsAlike(a: Doc, b: Doc): boolean {
  const bare = (doc: Doc) => JSON.stringify(doc.map(({ id: _, ...rest }) => ({ ...rest, indent: rest.indent || undefined, done: rest.type === "todo" ? Boolean(rest.done) : undefined })));
  return bare(a) === bare(b);
}
