import type { Cast, Evidence, Moved, Row } from "../gen/views.ts";
import { over } from "./branches.ts";
import { sameModel } from "./choosing.ts";
import { audienceOf, leadOf } from "./circle.ts";
import { fillingOf } from "./context.ts";
import type { Rows, Screen, Store } from "./store.ts";
import { label, ui } from "./translate.ts";
import { readingOf } from "./usage.ts";

// What a conversation runs on, told from its record (note 202): what is at work, what comes, what really answered, and what a change of it cost. A change of effort
// alone is the same model going on, so it is never told as somebody taking over.

/// Whether nothing but the effort differs. Another account is another allowance and another program, so that is still a hand-over.
export const tuned = (from?: Cast, to?: Cast): boolean => !!from && !!to && sameModel(from, to) && from.account === to.account && from.effort !== to.effort;
export const effortOf = (cast?: Cast) => cast?.effort ?? ui("effort.usual");

/// One of a chat of several as a conversation of its own. The row of the chat tells how all of them stand, and its first member has no other row.
export function seatRow(rows: Rows, chat: Row, id: string): Row | undefined {
  const own = rows.get(id), seat = own?.seats?.find(({ row }) => row === id);
  return own && seat ? { ...own, seats: undefined, section: seat.section, signal: seat.signal, detail: seat.detail, until: seat.until, acts: seat.acts, who: seat.who, circle: chat.id } : own;
}

/// Whose model the box of a page is about: the conversation's own, or in a chat of several that of the one its words are for. For more than one there is none.
export function facing({ read, actions }: Pick<Store, "read" | "actions">, row: Row): Row | undefined {
  const { rows, settings } = read();
  if (!row.seats) return row;
  const { heard } = audienceOf({ rows, settings }, row, actions.draft(row.id).to), [only, ...others] = heard;
  return only?.seat && !others.length ? seatRow(rows, row, only.seat.row) : undefined;
}
/// Whether the model of a conversation can be picked at all. One that ended keeps the one it ended with.
export const picks = (row?: Row): row is Row => !!row?.evidence.request && !over(row);

/// The same for whatever page is open, for a key or a menu that stands over all of them.
export function facingHere(store: Pick<Store, "read" | "actions">): Row | undefined {
  const { rows, place } = store.read(), page = rows.get(place), row = page?.kind === "session" ? facing(store, page) : undefined;
  return picks(row) ? row : undefined;
}

const pageOf = (row: Row) => row.circle ?? row.id;
/// The lines of one conversation that its page holds. In a chat of several they stand among those of the others.
const linesIn = (rows: Rows, row: Row) => rows.get("place/" + pageOf(row))?.children.flatMap(id => id.startsWith(row.id + "/") ? rows.get(id) ?? [] : []) ?? [];

/// What a change came to: the program went on in the session it had, or it was given the conversation so far once more, which is `size` by the runtime's estimate.
export type Went = { how: "kept" | "read"; size?: number };

/// A live change carries the driver's answer. For a reopened conversation the first subsequent run tells how it opened.
export function wentOn(rows: Rows, row: Row, line: Row): Went | undefined {
  if (line.evidence.move?.inPlace) return { how: "kept" };
  const lines = linesIn(rows, row), at = lines.indexOf(line);
  let before: number | undefined;
  for (let i = 0; at >= 0 && i < lines.length; i++) {
    const one = lines[i]!;
    for (const { evidence: { opening } } of [one, ...one.children.flatMap(id => rows.get(id) ?? [])]) {
      if (!opening || opening.summary) continue;
      if (i >= at) return opening.how === "warm" ? { how: "kept" } : { how: "read", size: opening.fill || undefined };
      before = opening.run;
    }
    const run = i > at && one.kind === "turn" ? one.evidence.turn?.run ?? one.evidence.end?.run : undefined;
    if (run !== undefined) return run === before ? { how: "kept" } : undefined;
  }
}

/// What the last change of effort in this conversation came to, where the program has confirmed it.
export function lastWent(rows: Rows, row: Row): Went | undefined {
  for (const line of linesIn(rows, row).reverse()) {
    const { move } = line.evidence, went = move && !move.back && tuned(move.from, move.to) ? wentOn(rows, row, line) : undefined;
    if (went) return went;
  }
}

/// Whether a turn ran at another effort than was asked for, by its maker's own word. A maker that tells none has claimed nothing, and the default is no level.
export function strayed({ requested, ran }: Pick<Evidence, "requested" | "ran">): boolean {
  const asked = requested?.effort, told = ran?.effort?.trim();
  return !!asked && asked !== "default" && !!told && told.toLowerCase() !== asked.toLowerCase();
}

/// The last turn whose maker said what ran, with whether that is what is still asked for.
export function lastRan(rows: Rows, row: Row) {
  const last = linesIn(rows, row).findLast(({ kind, evidence }) => kind === "turn" && evidence.ran)?.evidence;
  if (!last?.ran) return;
  return { ran: last.ran, strayed: strayed(last) && last.requested!.effort === row.evidence.resolved?.effort };
}

const opens = "views.relay.";
/// The change under way in a conversation, while the next one is still being opened.
export const changing = (rows: Rows, row: Row): Moved | undefined => row.detail?.key.startsWith(opens) ? linesIn(rows, row).findLast(({ evidence }) => evidence.move)?.evidence.move : undefined;
/// The same where only the effort changes. The model stays at work, so its window does too.
export function tuning(rows: Rows, row: Row): Moved | undefined {
  const move = changing(rows, row);
  return move && tuned(move.from, move.to) ? move : undefined;
}

/// What comes next in a conversation and is not at work yet: the pick that waits for it, the one the host is asked for, or the one it is opening.
export function coming({ read, choosing }: Pick<Store, "read" | "choosing">, row: Row): { cast: Cast; waits: boolean } | undefined {
  const waiting = choosing.at(row.id), cast = waiting ?? choosing.asking(row.id) ?? changing(read().rows, row)?.to;
  return cast && { cast, waits: !!waiting };
}

/// How a conversation stands, in words. While only its effort changes nobody is waited for. A chat of several stands as the one who speaks for it.
export function stands(rows: Rows, row: Row): string | undefined {
  const lead = leadOf(row), move = tuning(rows, lead ? seatRow(rows, row, lead.row) ?? row : row);
  return move ? ui(move.back ? "tune.returning" : "tune.changing", { to: effortOf(move.to) }) : label(row.detail);
}

/// About how much the conversation holds, which another program is given before it can answer.
export const sizeOf = (rows: Rows, row: Row): number | undefined => fillingOf(readingOf(rows, row.id, pageOf(row)), undefined, row.compaction)?.total;
