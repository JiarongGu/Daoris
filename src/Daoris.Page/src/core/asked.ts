import { parseInline, parseMarkdown, plainText, spoken, type Block, type Inline } from "@daoris/documents";
import { ui } from "./translate.ts";

export type Choice = { id: string; label: string; detail?: string; recommended?: boolean };
/// What an agent asked, without the choices it wrote out, and those choices.
export type Asked = { words: string; choices: Choice[] };
export type Answered = { options: readonly string[]; text?: string; delegated?: boolean };

// A digit picks one. An option longer than this is an account of something and no answer.
const most = 9, long = 200;
const mark = /^\s*(?:\*\*)?([A-I])(?:\*\*)?[.)、:：]\s*(?:\*\*(?=\s))?\s*(\S.*)$/;
const favoured = /\s*[（(]\s*(?:recommended|推荐|建议)\s*[)）]\s*/i;
const closing = /[?？]["”’）)*_]*$/, which = /\b(?:which|prefer|choose|pick|select|option|either|rather)\b|哪|选|还是/i;
const invites = /(?:^|[.!。！]\s*)(?:please\s+)?(?:choose|pick|select)\b|请选|选一|任选/i;

const flat = (text: string) => text.replace(/\s+/g, " ").trim();
const paragraph = (block?: Block) => block?.type === "paragraph" || block?.type === "heading" ? plainText(block.children).trim() : undefined;
const pictured = (body: readonly Inline[]): boolean => body.some(piece => piece.type === "image" || "children" in piece && pictured(piece.children));

/// Each block with the lines it was written in. What belongs to no block, such as a note, stays with the words before it.
type Piece = { block: Block; source: string };
function pieces(text: string): Piece[] {
  const lines = text.split(/\r\n?|\n/), { blocks } = parseMarkdown(text, spoken);
  return blocks.map((block, at) => ({ block, source: lines.slice(at ? block.line : 0, blocks[at + 1]?.line).join("\n").trimEnd() }));
}

/// An option in a line or two: what it is called, and what the agent says it means. Code, a table or a picture is something to read, not to press.
function choice(body: readonly Block[], id: string): Choice | undefined {
  const [first, ...rest] = body;
  if (first?.type !== "paragraph" || pictured(first.children)) return;
  const more = rest.map(block => block.type === "paragraph" ? plainText(block.children)
    : block.type === "list" && block.items.every(({ children }) => children.length === 1 && children[0]!.type === "paragraph") ? block.items.map(({ children }) => paragraph(children[0])).join(" · ") : undefined);
  if (more.includes(undefined)) return;
  const [name] = first.children, named = name?.type === "strong";
  const whole = plainText(first.children), cut = /\n|\s+[—–]\s+|——/.exec(whole), at = named ? plainText(name.children).length : cut?.index ?? whole.length;
  const about = flat([whole.slice(at), ...more].join(" ")), recommended = favoured.test(whole);
  const label = flat(whole.slice(0, at).replace(favoured, " ")).replace(/[:：]$/, ""), detail = about.replace(favoured, " ").replace(/^[\s:：,，—–-]+/, "").trim();
  return label && label.length <= long ? { id, label, detail: detail || undefined, recommended: recommended || undefined } : undefined;
}

// Lines that begin A, B, C are choices to whoever wrote them, though Markdown has no such list.
const lettered = (piece?: Piece) => {
  const lines = piece?.block.type === "paragraph" ? piece.source.split("\n").map(line => mark.exec(line)) : [];
  return lines.length && lines.every(line => line) ? lines.map(line => ({ letter: line![1]!, words: line![2]! })) : undefined;
};

/// The choices that end at one block, and the block they begin at. `sure` is a list whose items have names to pick them by.
function offered(parts: readonly Piece[], to: number): { from: number; sure: boolean; choices: Choice[] } | undefined {
  let from = to, bodies: Block[][] = [], sure = true;
  const block = parts[to]?.block;
  if (block?.type === "list" && block.items.every(({ checked }) => checked === undefined)) [bodies, sure] = [block.items.map(({ children }) => children), block.ordered];
  else if (lettered(parts[to])) {
    while (lettered(parts[from - 1])) from--;
    const lines = parts.slice(from, to + 1).flatMap(piece => lettered(piece)!);
    if (lines.every(({ letter }, i) => letter === String.fromCharCode(65 + i))) bodies = lines.map(({ words }, i) => [{ id: String(i), type: "paragraph", children: parseInline(words, spoken) }]);
  }
  const choices = bodies.flatMap((body, i) => choice(body, String(i)) ?? []);
  return choices.length > 1 && choices.length === bodies.length && choices.length <= most ? { from, sure, choices } : undefined;
}

/// Reads the choices out of an agent's question. They end it, under the words that ask, or stand named one by one right above the question that ends it. A list
/// that only tells something stays in the words: a choice that was missed can still be typed, one that was never offered misleads.
export function asked(text: string): Asked {
  const parts = pieces(text), last = parts.length - 1, said = (at: number) => paragraph(parts[at]?.block) ?? "";
  const asks = (at: number) => closing.test(said(at));
  const leads = (at: number) => /[:：]$/.test(said(at)) && (/[?？]/.test(said(at)) || asks(at - 1) || invites.test(said(at)));
  let found = offered(parts, last), to = last;
  if (found && !asks(found.from - 1) && !leads(found.from - 1)) return { words: text, choices: [] };
  if (!found && asks(last) && which.test(said(last))) [found, to] = [offered(parts, last - 1), last - 1];
  if (!found || to < last && !found.sure) return { words: text, choices: [] };
  return { words: parts.filter((_, at) => at < found.from || at > to).map(({ source }) => source).join("\n\n"), choices: found.choices };
}

/// The sentence that asks, for a line that has room for one.
export function gistOf(question: string): string {
  const lines = asked(question).words.split("\n").map(line => flat(plainText(parseInline(line.replace(/^\s*(?:#+|>|[-*+])\s+/, ""), spoken)))).filter(Boolean);
  return lines.findLast(line => closing.test(line)) ?? lines[0] ?? "";
}

/// What the agent hears: the choices in its own words, then what the person wrote themselves. Leaving it to the agent is said in a sentence too.
export const answerWords = (choices: readonly Choice[], { options, text, delegated }: Answered) => delegated ? ui("attention.decideWords")
  : [...choices.filter(({ id }) => options.includes(id)).map(({ label }) => label), text?.trim()].filter(Boolean).join("\n");
