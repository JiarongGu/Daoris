import type { ConversationEntry, ConversationPlace, HandoffData, MessageData, Participant } from "@daoris/ui/conversation";
import type { Row } from "../gen/views.ts";
import { agentName } from "../core/branches.ts";
import { recordOf } from "../core/evidence.ts";
import { apart, wayOf, type Way } from "../core/relaying.ts";
import { effortOf, tuned, type Went } from "../core/running.ts";
import { amount, label, say, ui } from "../core/translate.ts";
import { agent } from "../molecules/people.ts";

/// A place of the record as a conversation is drawn: its entries, and the way back from each to the rows it came from.
export type Lines = {
  entries: ConversationEntry[];
  /** The entry each row of the record is drawn in. */
  at: ReadonlyMap<string, string>;
  /** The row behind each entry that has one of its own. */
  rows: ReadonlyMap<string, Row>;
  /** Where a hand-over leads: the task or conversation the work went to. */
  leads: ReadonlyMap<string, string>;
  /** The first entry the person has not read. */
  unread?: string;
  /** Lines above the first one are still with the host. */
  earlier: boolean;
};

/// The line of the record that an entry begins with. A card of what was handed on has no line of its own, so it goes by the one before it.
export function lineAt({ entries, at }: Pick<Lines, "entries" | "at">, entry?: string): string | undefined {
  const first = new Map([...at].reverse().map(([row, entry]) => [entry, row])), here = entries.findIndex(({ id }) => id === entry);
  for (let n = here; n >= 0; n--) if (first.has(entries[n]!.id)) return first.get(entries[n]!.id);
}

/// Collects a conversation in the order of the record.
export class Book {
  readonly entries: ConversationEntry[] = [];
  readonly at = new Map<string, string>();
  readonly rows = new Map<string, Row>();
  readonly leads = new Map<string, string>();
  unread?: string;
  earlier = false;
  private marked = false;

  put(entry: ConversationEntry, ...drawn: Row[]) {
    this.entries.push(entry);
    for (const row of drawn) this.at.set(row.id, entry.id);
    if (drawn.length === 1) this.rows.set(entry.id, drawn[0]!);
    if (this.marked) this.unread = entry.id;
    this.marked = false;
  }
  mark() { this.marked = true; }
}

const voiceIn = (entry: ConversationEntry): Participant | undefined => {
  const who = entry.kind === "message" ? entry.message.given ? undefined : entry.message.from : entry.kind === "work" ? entry.work.from : entry.kind === "reasoning" ? entry.reasoning.from
    : entry.kind === "handoff" && entry.handoff.state === "accepted" ? entry.handoff.to : undefined;
  return who?.kind === "agent" && who !== agent() ? who : undefined;
};
const asked = (entry: ConversationEntry) => entry.kind === "message" && (entry.message.from.kind === "person" || !!entry.message.given?.asks);

/// Which agent had the word at a place among the lines: the last one heard in that turn, or else the first one heard in it. The conversation itself knows only
/// who has it now, and that can be someone who took over since.
export function speaking(entries: readonly ConversationEntry[], at: number, now: Participant): Participant {
  for (let n = at - 1; n >= 0 && !asked(entries[n]!); n--) { const who = voiceIn(entries[n]!); if (who) return who; }
  for (let n = at; n < entries.length && !asked(entries[n]!); n++) { const who = voiceIn(entries[n]!); if (who) return who; }
  return now;
}

/// What a reply made stands under it once it is over. While it is still written, the files would move down with every word, and until then the column beside
/// the page has them.
export function settled(entries: ConversationEntry[], working: boolean): ConversationEntry[] {
  const last = working ? entries.findLastIndex(({ kind }) => kind === "custom") : -1;
  const over = entries.slice(last + 1).some(entry => entry.kind === "turn" || entry.kind === "message" && (entry.message.from.kind === "person" || entry.message.given?.asks));
  return last < 0 || over ? entries : entries.toSpliced(last, 1);
}

/// Where something was made: the very act in a stretch of work, the last of them where there were several, or else the entry as a whole.
export function madeAt(entries: readonly ConversationEntry[], id: string, acts: readonly string[]): ConversationPlace {
  const entry = entries.find(one => one.id === id), act = entry?.kind === "work" ? acts.findLast(act => entry.work.calls.some(call => call.id === act)) : undefined;
  return act === undefined ? { entry: id } : { entry: id, part: "call/" + act };
}

/// Work that went on with another model, in the words the host has for it: from which to which, and whoever it is all along. `by` names them by the model one of
/// their lines ran on. Where the next one could not take it, the reason is what came of it. `went` is how the next one came to know the conversation.
export function handover(row: Row, title: string, by: (who?: string) => Participant = agent, went?: Went): HandoffData {
  const { move } = row.evidence, way = wayOf(row.detail), [left, asked] = way.state === "failed" ? [move?.to, move?.from] : [move?.from, move?.to];
  const from = by(way.from ?? (agentName(left ?? {}) || undefined)), to = by(way.to ?? (agentName(asked ?? {}) || undefined));
  // The same model on another account or at another effort: only that tells the two apart.
  const [before, after] = apart(left, asked), on = (who: Participant, more: string[]) => more.length ? { ...who, model: [who.model, ...more].filter(Boolean).join(" · ") } : who;
  return { id: row.id, title, relay: true, from: on(from, before), to: on(to, after), state: states[way.state],
    reason: move?.failed, outcome: way.state === "failed" ? label(row.detail) : undefined, note: row.text ?? (went && (went.how === "kept" ? ui("relay.took.kept") : went.size ? ui("relay.took.read", { size: amount(went.size) }) : undefined)), acts: [], at: row.since, endedAt: row.ended };
}

/// Everything the record keeps of a line, for the fold under it.
export const factsOf = (row: Row) => recordOf(row).map(([label, value]) => ({ label, value }));

/// Whether a line tells that only the effort changed. That is no hand-over (note 202).
export const tunes = ({ evidence: { move } }: Row) => tuned(move?.from, move?.to);

/// The same model at another effort, on one line: from which level to which, and whether the conversation had to be read again for it. Whoever it is goes on, so
/// they are not named anew. A change that did not come off is told in the direction it was asked for, with the level that stays.
export function retuned(row: Row, by: Participant, { went, opening, next }: { went?: Went; /** It is being changed right now. */ opening?: boolean; /** It stands where it was changed, before the reply it is for. */ next?: boolean } = {}): ConversationEntry {
  const { move } = row.evidence, failed = wayOf(row.detail).state === "failed", [left, asked] = failed ? [move!.to, move!.from] : [move!.from, move!.to];
  const ends = { from: effortOf(left), to: effortOf(asked) };
  const after = opening ? ui("tune.changing", ends) : !went ? next && ui("tune.next") : went.how === "kept" ? ui("tune.kept") : went.size ? ui("tune.read", { size: amount(went.size) }) : ui("tune.readAll");
  return { id: row.id, kind: "step", at: row.since, from: by, state: failed ? "failed" : opening ? "running" : undefined, facts: factsOf(row),
    // The person knows what they did themselves. What a limit or an agent did is said first.
    title: failed ? ui("tune.failed", ends) : told(!move!.byPerson && say(row.words), opening ? after : ui("tune.line", ends), !opening && after),
    problem: failed ? move!.back ?? label(row.detail) : move!.failed };
}
const states: Record<Way["state"], HandoffData["state"]> = { opening: "offered", done: "accepted", failed: "failed" };

/// A message the agent never got, or may not have got. Its words can go back into the box.
const lost: Record<string, NonNullable<MessageData["state"]>> = { "status.notDelivered": "failed", "status.unsaid": "stopped", "status.unconfirmed": "done" };
export const undelivered = ({ state }: Row) => (state?.key ?? "") in lost;
export const stateOf = ({ state, kind, evidence }: Row): MessageData["state"] =>
  kind === "stream" ? "streaming" : evidence.entry?.kind === "partial" ? "stopped" : lost[state?.key ?? ""] ?? "done";

/// A line of its own for what happened between the words.
export const told = (...parts: (string | false | undefined)[]) => parts.filter(Boolean).join(" · ");
export const sentence = (row: Row) => told(say(row.words), label(row.detail), label(row.state), label(row.wait));
export const turnName = (number: number) => ui("views.turn", { number: String(number) });
