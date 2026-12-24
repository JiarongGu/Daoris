import type { ConversationEntry, Quote } from "@daoris/ui/conversation";
import { groundOf } from "../core/handing.ts";
import type { turnsIn } from "../core/exchange.ts";
import { kept } from "../core/kept.ts";
import { unworded } from "../core/press.ts";
import type { Rows } from "../core/store.ts";
import type { Row } from "../gen/views.ts";
import type { Book } from "./lines.ts";
import { cardFor } from "./relay.ts";

/// What came of a part that was handed on, brought back by the team in a turn of its own.
export const broughtBack = ({ words }: Row) => words.key === "views.entry.service" && words.args?.name === "work";

type Said = Extract<ConversationEntry, { kind: "message" }>;
const asked = ({ message: { from, given } }: Said) => given ? !!given.asks : from.kind === "person";

// The part a reply came from. The host names it with the result. One that ended without a result comes with its own name and place, which can be those of several.
function partOf(reply: Row, talk: Row, rows: Rows): Row | undefined {
  if (reply.returned) return rows.get(reply.returned.task);
  const at = (row: Row) => { const { repository, workspace, room } = groundOf(row); return [row.text, row.groups?.role, repository, workspace, room].map(one => one ?? "").join("\n"); }, own = at(reply);
  const alike = talk.children.flatMap(id => rows.get(id) ?? []).filter(part => at(part) === own);
  return alike.length === 1 ? alike[0] : undefined;
}

/// Ties each reply to what it answers: the card of its part, or of the question somebody was asked. A reply nobody can place says so, unless there is only one
/// question it could belong to.
export function answering(book: Book, talk: Row, rows: Rows, turns: ReturnType<typeof turnsIn>) {
  let asks = 0;
  book.entries.forEach((entry, i) => {
    if (entry.kind !== "message") return;
    if (asked(entry)) return void asks++;
    const { given } = entry.message, row = given && book.rows.get(entry.id);
    if (!row) return;
    const back = broughtBack(row), part = back ? partOf(row, talk, rows) : turns.reply.get(row.id);
    if (!back && !part) return;
    const card = back && part ? cardFor(talk, part) : undefined, to = card ? book.leads.has(card) ? card : undefined : book.at.get(part?.exchange?.line ?? "");
    const answers = to ?? (book.earlier || asks > 1 ? null : undefined), about = part?.text !== entry.message.text ? part?.text : undefined;
    if (answers !== undefined || about) book.entries[i] = kept(entry, "answers", [answers, about], (): ConversationEntry =>
      ({ ...entry, message: { ...entry.message, given: { ...given, ...answers !== undefined && { answers }, ...about && { about } } } }));
  });
}

// The letters and numbers of a text. A passage is selected on the page or taken whole, so its marks, its breaks and the addresses in it can differ from what was written.
const lettersOf = (text: string) => text.replace(/^\s*\d+[.)]\s/gm, "").replace(/\]\([^)]*\)/g, "").replace(/[^\p{L}\p{N}]+/gu, "");
// A character of Chinese says about as much as two letters.
const weight = (letters: string) => [...letters].reduce((sum, one) => sum + (one > "\u2e7f" ? 2 : 1), 0);

/// Takes the passages the person answered out of their words again, and finds the one line each was said in. The host keeps only the words, so a passage that is
/// short, that stands in several lines, or that can as well stand in one that is not here, is shown without a way back.
export function quoting(book: Book) {
  const before: Said[] = [], plain = (entry: Said) => kept(entry, "letters", [], () => lettersOf(entry.message.text));
  book.entries.forEach((entry, i) => {
    if (entry.kind !== "message") return;
    const { from, given, text } = entry.message, cut = from.kind === "person" && !given ? unworded(text) : undefined;
    const sources = cut?.quotes.map(quote => {
      const wanted = lettersOf(quote), found = weight(wanted) >= (book.earlier ? 20 : 8) ? before.filter(one => plain(one).includes(wanted)) : [];
      return found.length === 1 ? found[0] : undefined;
    }) ?? [];
    const own = !cut ? entry : kept(entry, "quotes", sources, (): Said => {
      const quotes = cut.quotes.map((text, n): Quote => { const source = sources[n]; return source ? { text, from: source.message.from.name, message: source.message.id } : { text }; });
      return { ...entry, message: { ...entry.message, text: cut.text, quote: quotes.length === 1 ? quotes[0] : quotes } };
    });
    book.entries[i] = own;
    before.push(own);
  });
}
