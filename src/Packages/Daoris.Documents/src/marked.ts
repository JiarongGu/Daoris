import { contentOf, mentionText, plainText, worded, type Block, type DocumentContent, type Inline, type SpanType } from "./model.ts";
import { english, type Wording } from "./wording.ts";

/// A document's structure written back as Markdown: what a person copies, what two versions are compared by and what an agent is handed.
/// Read again the way it was written for (`parseMarkdown` with the same `basic`), it gives the same structure.
export interface WritingOptions {
  /** For words that are read as said: no HTML, no escapes for formulas or highlights, and a picture kept inside the file is told by its name. */
  basic?: boolean;
  /** The words for what a reader said in its own voice. */
  word?: Wording;
}

const wraps: Record<SpanType, [string, string]> = {
  strong: ["**", "**"], emphasis: ["*", "*"], strike: ["~~", "~~"], removed: ["~~", "~~"], mark: ["==", "=="], underline: ["<u>", "</u>"], added: ["<ins>", "</ins>"],
  superscript: ["<sup>", "</sup>"], subscript: ["<sub>", "</sub>"],
};
const plainly = new Set<SpanType>(["strong", "emphasis", "strike", "removed"]);

// A sign is escaped only where it would be read as one, so words handed on stay clean.
const signs = /[\\`*[\]]|~~|<(?=[a-z/!])|(?<![\p{L}\p{N}])_|_(?![\p{L}\p{N}])/giu;
const moreSigns = /[\\`*[\]]|~~|==|\$(?=\S)|&(?=#?[a-z\d]+;)|<(?=[a-z/!])|(?<![\p{L}\p{N}])_|_(?![\p{L}\p{N}])/giu;
const lead = (text: string): string =>
  text.replace(/^(\d{1,9})([.)])(?=\s)/gmu, "$1\\$2").replace(/^(?:>|(?:#{1,6}|[-+])(?=\s|$)|-(?=[- ]+$)|=(?==*$))/gmu, "\\$&");

const address = (href: string): string => /[\s()]/u.test(href) ? `<${href}>` : href;
const target = (href: string, title?: string): string => `(${address(href)}${title ? ` "${title.replace(/"/gu, '\\"')}"` : ""})`;
const flat = (text: string): string => text.replace(/\s*\\?\n\s*/gu, " ");
const quoted = (text: string): string => text.split("\n").map(line => line ? `> ${line}` : ">").join("\n");
const indented = (text: string, by: string, first: string): string => text.split("\n").map((line, at) => at ? line && by + line : first + line).join("\n");
const row = (cells: readonly string[]): string => `| ${cells.join(" | ")} |`;
const coded = (text: string): string => {
  const longest = Math.max(0, ...(text.match(/`+/gu) ?? []).map(run => run.length)), fence = "`".repeat(longest + 1);
  return longest ? `${fence} ${text} ${fence}` : fence + text + fence;
};

function writer(basic: boolean) {
  const escape = (text: string): string => text.replace(basic ? signs : moreSigns, found => [...found].map(char => "\\" + char).join(""));
  const pictured = (src: string, alt: string, title?: string): string =>
    basic && src.startsWith("data:") ? alt && `\\[${escape(alt)}\\]` : `![${escape(alt)}]${target(src, title)}`;
  const cell = (text: string): string => text.trim().replace(/[ \t]*\\?\n+/gu, basic ? " " : "<br>").replace(/\|/gu, "\\|");

  const inline = (inlines: readonly Inline[]): string => inlines.map((part): string => {
    switch (part.type) {
      case "text": return escape(part.text);
      case "label": return escape(plainText([part]));
      case "code": return coded(part.text);
      case "key": return basic ? coded(part.text) : `<kbd>${part.text}</kbd>`;
      case "math": return `$${part.text}$`;
      case "break": return basic ? "  \n" : "\\\n";
      case "link": return `[${inline(part.children)}]${target(part.href, part.title)}`;
      case "image": return pictured(part.src, part.alt, part.title);
      case "footnote": return `[^${part.id}]`;
      case "citation": return `[${part.ids.map(id => `@${id}`).join("; ")}]`;
      case "mention": return mentionText(part.label);
      default: {
        const inside = inline(part.children), [open, close] = wraps[part.type];
        // Marks stand against the words themselves; a space inside them would undo them.
        const [, before, core, after] = /^(\s*)([\s\S]*?)(\s*)$/u.exec(inside)!;
        return !core || (basic && !plainly.has(part.type)) ? inside : before + open + core + close + after;
      }
    }
  }).join("");

  function one(block: Block): string {
    switch (block.type) {
      case "heading": return `${"#".repeat(block.level)} ${flat(inline(block.children))}`;
      case "paragraph": return lead(inline(block.children));
      case "code": {
        const fence = "`".repeat(Math.max(2, ...(block.text.match(/`{3,}/gu) ?? []).map(run => run.length)) + 1);
        return `${fence}${block.language ?? ""}${block.title ? ` title="${block.title}"` : ""}\n${block.text}\n${fence}`;
      }
      case "math": return `$$\n${block.text}\n$$`;
      case "rule": return "---";
      case "custom": return block.text ?? "";
      case "figure": return pictured(block.src, block.alt, block.caption && plainText(block.caption));
      case "quote": return quoted(many(block.children) + (block.source ? `\n\n—— ${inline(block.source)}` : ""));
      case "callout": {
        const fold = block.fold === "closed" ? "-" : block.fold === "open" ? "+" : "";
        return quoted(`[!${block.tone.toUpperCase()}]${fold}${block.title ? ` ${flat(inline(block.title))}` : ""}\n${many(block.children)}`);
      }
      case "toggle": return basic ? `:::details ${flat(inline(block.summary))}\n${many(block.children)}\n:::`
        : `<details${block.open ? " open" : ""}>\n<summary>${inline(block.summary)}</summary>\n\n${many(block.children)}\n\n</details>`;
      case "list": return block.items.map((item, at) => {
        const mark = block.ordered ? `${(block.start ?? 1) + at}. ` : "- ", task = item.checked === undefined ? "" : item.checked ? "[x] " : "[ ] ";
        return indented(many(item.children, !block.loose), " ".repeat(mark.length), mark + task);
      }).join(block.loose ? "\n\n" : "\n");
      case "table": {
        const rule = block.head.map((_, column) => ({ left: ":--", center: ":-:", right: "--:", none: "---" })[block.align[column] ?? "none"]);
        return [row(block.head.map(head => cell(inline(head)))), row(rule), ...block.rows.map(cells => row(cells.map(inlines => cell(inline(inlines)))))].join("\n");
      }
      case "grid": {
        const wide = Math.max(1, ...block.rows.map(cells => cells.reduce((sum, { wide = 1 }) => sum + wide, 0)));
        const lines = block.rows.map(cells => {
          const line = cells.flatMap(({ children, wide = 1 }) => [cell(many(children)), ...new Array<string>(wide - 1).fill("")]);
          return row([...line, ...new Array<string>(wide - line.length).fill("")]);
        });
        return [lines[0] ?? row(new Array<string>(wide).fill("")), row(new Array<string>(wide).fill("---")), ...lines.slice(1)].join("\n");
      }
    }
  }

  // Blocks one under another. In a tight list, what may stand right under a passage does; anything else would be read as part of it.
  function many(blocks: readonly Block[], tight = false): string {
    let text = "", last: Block | undefined;
    for (const block of blocks) {
      const said = one(block);
      if (!said) continue;
      const cuts = block.type === "list" ? !block.ordered || block.start === undefined : block.type === "code" || block.type === "quote" || block.type === "heading";
      const close = tight && cuts && (last?.type === "paragraph" || last?.type === "heading");
      text += (last ? close ? "\n" : "\n\n" : "") + said;
      last = block;
    }
    return text;
  }
  return { inline, many };
}

export const inlineMarkdown = (inlines: readonly Inline[], { basic = false }: WritingOptions = {}): string => writer(basic).inline(inlines);

/// The whole document, its settings above and its notes below.
export function toMarkdown(value: DocumentContent | readonly Block[], { basic = false, word = english }: WritingOptions = {}): string {
  const { blocks, footnotes, meta } = worded(contentOf(value), word), { many } = writer(basic), parts: string[] = [];
  if (meta && Object.keys(meta).length > 0) parts.push(`---\n${Object.entries(meta).map(([key, said]) => `${key}: ${said}`).join("\n")}\n---`);
  parts.push(many(blocks));
  footnotes?.forEach(note => parts.push(indented(many(note.children), "    ", `[^${note.id}]: `)));
  return parts.filter(Boolean).join("\n\n") + "\n";
}
