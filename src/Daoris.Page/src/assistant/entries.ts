import type { ReactNode } from "react";
import type { ActivityData, ActivityStep, ConversationEntry, Participant, PermissionData, RunState, ToolCallData, ToolKind, TurnData } from "@daoris/ui/conversation";
import type { ChatSeat, CompactionStage, Deed, KeptFile, PaneMaterial, PermissionReceipt, Row, SettingsView, Signal } from "../gen/views.ts";
import { calledIn, forSome, leadOf } from "../core/circle.ts";
import { asked } from "../core/asked.ts";
import { firstLine, wentOf } from "../core/context.ts";
import { keptAt } from "../core/files.ts";
import { askedIn, linesOf } from "../core/navigation.ts";
import { pictureOf, type Pictures } from "../core/pictures.ts";
import { askRow, unworded } from "../core/press.ts";
import type { Rows } from "../core/store.ts";
import { onlyAwaits } from "../core/team.ts";
import { isWay } from "../core/relaying.ts";
import { changing, seatRow, stands, strayed, wentOn } from "../core/running.ts";
import { turnsIn } from "../core/exchange.ts";
import { roomName } from "../core/handing.ts";
import { cast, instant, label, lang, listed, rule, say, scoped, ui } from "../core/translate.ts";
import { formOf } from "../molecules/draft.ts";
import { kept } from "../core/kept.ts";
import { Book, factsOf, handover, retuned, sentence, speaking, stateOf, told, tunes, turnName, undelivered, type Lines } from "./lines.ts";
import { runOf } from "./list.ts";
import { cardOf as gave, gaveIn, placeAt } from "./relay.ts";
import { answering, broughtBack, quoting } from "./sources.ts";
import { agent, companionIn, partner, person, seated, speaker, taker, voiceOf } from "../molecules/people.ts";

/// What the lines need besides the rows. Each of these stays the same object until what it says changes.
export type Around = {
  rows: Rows;
  receipts?: readonly PermissionReceipt[];
  /** The whole of one act, drawn when its line is opened. */
  detail?: (act: Row) => ReactNode;
  /** Where the pictures that went with a message are read, each once it comes into sight. */
  pictures?: Pictures;
  /** The files handed over, each with the line it came with. */
  handed?: readonly PaneMaterial[];
  /** What the person calls their companions now. */
  settings?: Pick<SettingsView, "companions">;
};

const kinds: Record<Deed, ToolKind> = {
  read: "read", list: "search", search: "search", write: "create", edit: "edit", delete: "delete", move: "tool", run: "command", fetch: "web",
  webSearch: "web", delegate: "agent", plan: "tool", other: "tool",
};
// An act that ended well says nothing of its state.
const ends: Record<string, ToolCallData["state"]> = {
  "status.failed": "failed", "status.refused": "refused", "status.notStarted": "stopped", "status.cutoff": "stopped",
};
const closes: Record<string, TurnData["state"]> = { "status.yielded": "done", "status.interrupted": "stopped", "status.notStarted": "stopped", "status.limited": "stopped" };

/// What an act was about: its file, or else the words it went by and where it looked. Without the place, one pattern looked for in two folders reads as one
/// search made twice, and a folder that was only listed has no name at all.
export const aboutOf = ({ did, text }: Row): string | undefined => did?.path ? did.path + (did.to ? " → " + did.to : "")
  : [did?.code ?? text, did?.within && ui("act.within", { place: did.within })].filter(Boolean).join(" ") || undefined;

/// One thing an agent did.
export function callOf(row: Row, detail?: Around["detail"]): ToolCallData {
  return kept(row, "call", [lang, detail], () => {
    const { did, delta } = row, state = row.ended ? ends[row.state?.key ?? ""] ?? "done" : "running", kind = kinds[did?.does ?? "other"];
    return {
      id: row.id, kind, state, name: kind === "tool" ? did?.tool ?? say(row.words) : undefined,
      target: aboutOf(row), line: did?.path ? did.line : undefined, files: did?.files,
      startedAt: row.since, endedAt: row.ended, delta, problem: state === "done" ? undefined : told(did?.excerpt, label(row.detail)) || undefined,
      output: detail && { type: "custom", render: () => detail(row) },
    };
  });
}

// A stretch of work: what was done in between, with the thoughts where they came. It only grows at its end, so the parts keep their names. A thought its maker
// keeps to itself would cut one stretch in two and say nothing, so it goes with what is shown there. A stretch of nothing else is handed back. Turning to
// somebody else is told by its own card: whom, what for and what came of it.
function worked(book: Book, work: Row, session: Row, { rows, detail, settings }: Around, turns: Turns, by: Participant): Hidden | undefined {
  let acts: Row[] = [], part = 0;
  const hidden: Row[] = [], from = book.entries.length;
  const close = () => {
    const [first] = acts, own = acts;
    if (!first) return;
    const id = part++ ? work.id + "/" + part : work.id;
    book.put(kept(first, "work", [lang, id, by, detail, ...own], (): ConversationEntry =>
      ({ id, kind: "work", at: first.since, work: { id, from: by, calls: own.map(act => callOf(act, detail)) } })), ...own);
    acts = [];
  };
  for (const child of work.children) {
    const row = rows.get(child);
    if (!row) continue;
    const turn = turns.line.get(row.id);
    if (turn) {
      close();
      book.leads.set(row.id, turn.id);
      book.put(gave(row, { id: row.id, at: row.since, from: by, target: turn.id }, session, rows, settings), row);
    }
    else if (row.did) acts.push(row);
    else if (row.evidence.entry && !row.text) hidden.push(row);
    else {
      close();
      book.put(kept(row, "aside", [lang, by], (): ConversationEntry => row.evidence.entry
        ? { id: row.id, kind: "reasoning", at: row.since, reasoning: { id: row.id, from: by, text: row.text, state: "done", endedAt: row.since } }
        : { id: row.id, kind: "step", at: row.since, state: "failed", title: say(row.words) }), row);
    }
  }
  close();
  const shown = book.entries[from];
  if (!shown && hidden.length) return { work, by, rows: hidden, at: from };
  for (const row of hidden) book.at.set(row.id, shown!.id);
  if (!book.at.has(work.id)) book.at.set(work.id, work.id);
}
type Turns = ReturnType<typeof turnsIn>;
type Hidden = { work: Row; by: Participant; rows: Row[]; at: number };

/// Where a turn begins and where it is over.
const bounds = (entry: ConversationEntry) => entry.kind === "turn" || entry.kind === "message" && (entry.message.from.kind === "person" || !!entry.message.given?.asks);

/// That a thought was kept back is told only of a turn that shows nothing else, and not while it can still show something. Before every plain answer it would be
/// the line read most often.
function withheld({ entries, at: places }: Book, hidden: Hidden[], going: boolean) {
  for (const { work, by, rows, at } of hidden.toReversed()) {
    const from = entries.slice(0, at).findLastIndex(bounds) + 1, next = entries.findIndex((entry, i) => i >= at && bounds(entry)), to = next < 0 ? entries.length : next, first = rows[0]!;
    let shown = from < to ? entries[Math.min(at, to - 1)] : going && next < 0 ? entries[at - 1] : undefined;
    if (!shown) entries.splice(at, 0, shown = kept(first, "hidden", [lang, by], (): ConversationEntry =>
      ({ id: first.id, kind: "reasoning", at: first.since, reasoning: { id: first.id, from: by, state: "withheld" } })));
    for (const { id } of [work, ...rows]) places.set(id, shown.id);
  }
}

/// A turn that is over: what really ran, how long it took and why it ended. What was asked for never stands in for what was reported, and stands beside it only
/// where the maker says it ran at another effort. What launched, instructed or measured it is told in its fold.
function turned(row: Row, inside: Row[], from: Participant): ConversationEntry {
  const { ran, end, requested } = row.evidence, state = closes[row.state?.key ?? ""] ?? "failed";
  const facts = [...factsOf(row), ...inside.flatMap(part => [{ label: say(part.words), value: told(label(part.state), label(part.detail), label(part.wait), part.text) }, ...factsOf(part)])];
  return { id: row.id, kind: "turn", at: row.ended, turn: {
    id: row.id, from, state, startedAt: row.since, endedAt: row.ended, ran: ran && cast({ provider: ran.provider, model: ran.model, effort: ran.effort }), wanted: strayed(row.evidence) ? requested!.effort : undefined,
    facts, problem: state === "done" ? undefined : told(label(row.state), end && row.state?.key === "status.closed" && label(row.evidence.endReason, end.reason), end?.detail),
  } };
}

/// A file that was given, as a card under what was said. It is opened where the page reads it.
export const cardOf = (file: KeptFile, pictures?: Pictures) => {
  const picture = pictureOf(file);
  return { id: keptAt(file), name: file.name, size: file.bytes, kind: formOf(file), loadPreview: picture ? pictures?.small(picture) : undefined };
};

/// What neither the person nor an agent of this conversation said was given to it, and the host's word says as what. A turn begins at it, except where the agent
/// only goes on: with an answer it waited for, or with work it took over.
function givenAs(row: Row, direct: boolean, turns: Turns) {
  if (row.voice !== "other") return;
  // Another agent asked it, and here it is answered.
  if (turns.entry.get(row.id)?.exchange.help === false) return { as: say({ key: "views.entry.question" }), asks: true };
  // Nobody answered, and the runtime's words for that are for the agent. The host says it to the person, and why where there is more to know.
  const none = unanswered(row, turns);
  if (none) return { as: say(none.detail!), asks: false };
  const { answer, delivery } = row.evidence;
  // Work brings a conversation what came of the parts it handed on, in a turn of its own.
  if (direct && broughtBack(row)) return { as: ui("talk.returned"), asks: false };
  return { as: row.words.key === "views.entry.session" ? ui("talk.elsewhere") : handedOver.test(row.text ?? "") ? ui("talk.handover") : told(say(row.words), answer && label(delivery, answer.end)), asks: !goesOn.has(row.words.key) };
}
const unanswered = (row: Row, turns: Turns) => { const asked = turns.reply.get(row.id); return asked?.signal === "fail" && asked.detail ? asked : undefined; };
const goesOn = new Set(["answer", "continue", "reset", "result"].map(kind => "views.entry." + kind));
// The runtime words these for the agent that reads them. The line over them says it for the person already.
const handedOver = /^continue\n\nThe agent before you \([^\n]*\) handed this work over to you:\n/;
const framed: Record<string, RegExp> = { "views.entry.answer": /^(?:Answer to|Helper) [^\n]*\n/,
  "views.entry.continue": new RegExp(handedOver.source + "|^continue$") };
const wordsOf = (row: Row, end?: number) => (row.text ?? "").slice(0, end).replace(framed[row.voice === "other" ? row.words.key : ""] ?? "", "");

function said(row: Row, { rows, pictures, handed, settings }: Around, direct: boolean, turns: Turns, by?: Participant, to?: Participant): ConversationEntry {
  const { entry } = row.evidence, id = row.was ?? row.id, asker = rows.get(turns.entry.get(row.id)?.exchange.by ?? ""), answer = turns.reply.get(row.id), none = unanswered(row, turns);
  const { role, workspace, repository, room } = row.groups ?? {};
  const from = direct && role && broughtBack(row)
    ? { ...voiceOf(row, rows), name: told(role, room ? roomName({ workspace, name: room }) : repository || workspace) }
    : by ?? (asker ? partner(asker, settings) : answer ? taker(rows, answer, settings) : voiceOf(row, rows));
  // A file came along with the line itself. A text came inside its words, and only the host's list says which.
  const files = entry?.files ?? [], batch = handed?.filter(({ source }) => source === row.id) ?? [];
  const texts = batch.filter(({ file }) => !file), end = batch[0]?.messageEnd;
  const revisions = new Map(batch.flatMap(({ file, revision }) => file ? [[file.path, revision] as const] : []));
  const numbered = (revision?: number) => revision && (revision > 1 || entry?.kind === "question") ? revision : undefined;
  return kept(row, "said", [lang, from, to, none, pictures, end, ...batch], () => { const given = givenAs(row, direct, turns); return { id, kind: "message", at: row.since, message: {
    // A note left for whoever takes over is headed by what it is. The host names only the act it came with.
    id, from: given && handedOver.test(row.text ?? "") ? { ...from, name: given.as } : from, text: none ? none.latest ?? none.text ?? "" : wordsOf(row, end), given, to, at: row.since, state: stateOf(row), problem: label(row.state), edited: entry?.revised, attachments: [
      ...files.map(file => ({ ...cardOf(file, pictures), revision: numbered(revisions.get(file.path)) })),
      ...texts.map(({ name, revision }) => ({ id: name + "/" + revision, name, revision: numbered(revision), kind: "text" as const })),
    ],
  } }; });
}

/// The room the person asked for, on one line from the asking to what came of it. The summary the agent goes on from stands first in its fold, and then what
/// was opened and run to write it.
function compacted(row: Row, inside: Row[], from: Participant): ConversationEntry {
  const { stage, state, failed } = row.compaction!, summary = inside.findLast(({ evidence }) => evidence.entry?.kind === "summary"), rest = inside.filter(part => !part.evidence.entry);
  return { id: row.id, kind: "step", at: row.since, from, state: compactions[stage], title: told(say(state), wentOf(row.compaction!)), problem: failed, facts: [
    ...summary?.text ? [{ label: say(summary.words), value: summary.text }] : [], ...factsOf(row), ...rest.flatMap(factsOf)] };
}
const compactions: Record<CompactionStage, RunState | undefined> = { turn: "waiting", limit: "waiting", running: "running", done: "done", nothing: undefined, failed: "failed", stopped: "stopped" };

const steps: Record<string, RunState> = { hit: "stopped", waiting: "waiting" };

/// How a card ended, in the place where it was asked.
function answered(receipt: PermissionReceipt, from: Participant): ConversationEntry {
  const { card, choice, author, text, outcome } = receipt, id = askRow(card), at = receipt.answeredAt ?? receipt.decidedAt ?? receipt.endedAt;
  return kept(receipt, "receipt", [lang, from], () => ({ id, kind: "permission", at, permission: {
    id, from, title: say(card.action), state: receipt.state,
    outcome: told(say(outcome), receipt.grant && scoped(receipt.grant), receipt.late !== undefined && ui("late") + " #" + receipt.late, !choice && text),
    answer: choice ? { label: scoped(choice), by: author && speaker(author).name, at, note: text } : undefined,
  } }));
}

// Several names in the words of the reader's language. Whoever is told apart by a colour is one alone.
const together = (people: Participant[]): Participant | undefined => people.length < 2 ? people[0] : { id: people.map(({ id }) => id).join("+"), kind: "agent", name: listed(people.map(({ name }) => name)) };

/// Where the person has said something else since, an answer says which of their words it is to. That stands once for each answer, on the first of its lines.
function late(book: Book) {
  let last: string | undefined;
  const told = new Set<string>();
  book.entries.forEach((entry, i) => {
    if (entry.kind !== "message") return;
    const { from, given } = entry.message, row = book.rows.get(entry.id);
    if (from.kind === "person" && !given) return void (last = entry.id);
    const to = row?.replies, asks = to && book.at.get(to), words = asks && asks !== last ? book.rows.get(asks) : undefined, key = [from.id, to, last].join();
    if (given || !words || told.has(key)) return;
    told.add(key);
    book.entries[i] = kept(entry, "late", [words], (): ConversationEntry => ({ ...entry, message: { ...entry.message,
      quote: { text: firstLine(unworded(words.text ?? "")?.text ?? words.text ?? ""), from: person().name, message: asks } } }));
  });
}

/// A conversation line by line. What waits to be taken up stands with the box, not here, and a question the agent waits on is answered where it was asked. What a
/// companion says is theirs, whatever model it ran on, and in a chat of several each line is said by whoever said it, and the words that wait for one of them stand where the person said them.
export function entriesOf(session: Row, around: Around): Lines {
  const { rows, receipts = [], settings } = around, book = new Book(), { seats } = session, lead = leadOf(session), turns = turnsIn(rows);
  const lines = linesOf(rows, session), queued = new Set(seats ? [] : session.queue?.map(({ number }) => number));
  const line = askedIn(rows, session), seatOf = (id?: string) => seats?.find(({ row }) => row === id);
  const by = (row: Row) => { const seat = seatOf(row.seat); return seat ? seated(seat, settings, row.who) : companionIn(session, settings, row.who) ?? agent(row.who); };
  const whole = companionIn(session, settings) ?? agent(session.who);
  const question = (id: string, on: Row) => kept(on, "question", [lang, session.question, whole, lead], (): ConversationEntry => {
    const from = lead ? seated(lead, settings, on.who) : by(on.who ? on : session), { words, choices } = asked(session.question!);
    return { id, kind: "question", at: on.since, question: { id, from, title: ui("attention.asks", { who: from.name }), detail: words, options: choices, open: true,
      delegable: true, state: "waiting" } };
  });
  const hidden: Hidden[] = [];
  for (const row of lines) {
    const { entry } = row.evidence;
    if (row.kind === "earlier") book.earlier = true;
    else if (row.kind === "new") book.mark();
    else if (row.kind === "work") { const alone = worked(book, row, session, around, turns, by(row)); if (alone) hidden.push(alone); }
    else if (row.kind === "turn") {
      const inside = row.children.flatMap(id => rows.get(id) ?? []);
      if (row.ended) book.put(kept(row, "turn", [lang, by(row), ...inside], () => turned(row, inside, by(row))), row);
    }
    else if (row === line) book.put(question(row.was ?? row.id, row), row);
    else if (entry || row.kind === "stream") {
      if (entry && queued.has(entry.n)) continue;
      // Told to go on and nothing more, there are no words to show, only that it did.
      if (row.voice === "other" && !wordsOf(row) && !entry?.files?.length) { book.put(kept(row, "on", [lang], () => ({ id: row.id, kind: "step", at: row.since, title: say(row.words) })), row); continue; }
      const waits = !!seats && row.voice === "person" && ["status.queued", "status.offered"].includes(row.state?.key ?? "");
      const message = said(row, around, !session.within, turns, row.voice === "agent" ? by(row) : undefined, together(forSome(rows, session, row).map(seat => seated(seat, settings))));
      book.put(waits && message.kind === "message" ? kept(message, "waits", [], () => ({ ...message, message: { ...message.message, state: "queued", problem: undefined } })) : message, row);
      if (undelivered(row)) book.put(kept(row, "undelivered", [lang], () => ({ id: row.id + "/state", kind: "step", at: row.since, state: "stopped", title: say(row.state!) })));
    }
    // A wait for a limit already names who may go on once it is over. Nobody has been asked yet, so that is told as the wait it is.
    else if (isWay(row.detail)) {
      const own = seatRow(rows, session, row.seat ?? session.id) ?? session, went = wentOn(rows, own, row), opening = changing(rows, own) === row.evidence.move && !!row.evidence.move;
      book.put(kept(row, "move", [lang, whole, row.seat, went?.how, went?.size, opening], (): ConversationEntry => tunes(row) ? retuned(row, by(row), { went, opening, next: true })
        : { id: row.id, kind: "handoff", at: row.since, handoff: handover(row, say(row.words), who => by({ ...row, who }), went) }), row);
    }
    else if (row.compaction) {
      const inside = row.children.flatMap(id => rows.get(id) ?? []), from = row.seat ? by(row) : speaking(book.entries, book.entries.length, whole);
      book.put(kept(row, "compaction", [lang, from, ...inside], () => compacted(row, inside, from)), row);
    }
    else if (row.kind === "branch") book.put(kept(row, "branch", [lang, rows.get(session.from?.place ?? "")], () => ({ id: row.id, kind: "step", at: row.since,
      title: session.evidence.request?.colleague ? ui("branch.follow") : ui("branch.divider", { title: rows.get(session.from?.place ?? "")?.text ?? session.from?.place ?? "" }) })), row);
    else {
      // Room that is made on the way is made by the one at work, who goes on after it.
      const from = seatOf(row.seat) ? by(row) : row.words.key === "views.compaction" ? speaking(book.entries, book.entries.length, whole) : undefined;
      book.put(kept(row, "step", [lang, from], () => {
        const { exit, cause, exitReason, waiting } = row.evidence;
        const causeText = exit && label(cause), reasonText = exit && label(exitReason, exit.reason);
        return { id: row.id, kind: "step", at: row.since, from, state: steps[row.words.key.split(".").at(-1)!] ?? (exit ? "failed" : undefined),
          title: told(sentence(row), causeText, reasonText !== causeText && reasonText, row.until && instant(row.until), waiting?.onReset && ui("relay.then", { to: cast(waiting.onReset.to) })),
          problem: exit?.lastLines?.join("\n") || undefined, facts: [...row.text ? [{ label: say(row.words), value: row.text }] : [], ...factsOf(row)] };
      }), row);
    }
  }
  withheld(book, hidden, lines.some(({ kind, ended }) => kind === "turn" && !ended));
  if (session.question !== undefined && !line) book.put(question(session.id + "/question", session));
  for (const receipt of receipts) {
    const seat = seatOf("session/" + receipt.card.session);
    if (!seat && session.evidence.request?.session !== receipt.card.session) continue;
    // One that came without its moment stands at the end: nothing says it is older than what is here.
    const at = placeAt(book, receipt.card.askedAt ?? receipt.decidedAt ?? receipt.endedAt);
    // One asked before the first line that is here belongs with the lines that are not.
    if (at !== undefined) book.entries.splice(at, 0, answered(receipt, seat ? seated(seat, settings) : session.who ? whole : agent(receipt.card.role)));
  }
  gaveIn(book, session, rows, settings);
  answering(book, session, rows, turns);
  quoting(book);
  if (seats) late(book);
  return book;
}

const doing: Partial<Record<Signal, ActivityData["state"]>> = { live: "running", you: "needs-you", move: "waiting", rest: "waiting" };

/// The step in hand stands apart from the rest: the lines of the conversation tell it too, and it is said beside the box only while those are out of sight.
export type Doing = ActivityData & { step?: string };

/// What the conversation is at, while it is under way. The clock runs from the turn that runs. What others have of it stands on a line of its own (`awayOf`), which
/// says all there is while it only waits for them. In a chat of several it is who is still to answer, and each of them behind it.
export function activityOf(session: Row, rows: Rows, settings?: Around["settings"]): Doing | undefined {
  if (session.seats) return busyIn(session, rows, settings);
  const state = session.section === "earlier" ? undefined : doing[session.signal ?? "person"];
  if (!state) return;
  const lines = linesOf(rows, session), turn = lines.findLast(row => row.kind === "turn" && !row.ended);
  const act = lines.at(-1)?.children.map(id => rows.get(id)).findLast(row => row?.did && !row.ended) ?? lines.findLast(row => row.kind === "work")?.children.map(id => rows.get(id)).findLast(row => row?.did && !row.ended);
  if (!session.queue?.length && onlyAwaits(rows, session)) return;
  const who = companionIn(session, settings) ?? agent(session.who);
  const now = stands(rows, session);
  return kept(session, "activity", [lang, who, turn, act, now], () => ({
    id: session.id, who, state, startedAt: turn?.since, queued: session.queue?.length, now: now ?? "",
    step: act && told(say(act.words) + " " + (aboutOf(act) ?? "")),
  }));
}

function busyIn(session: Row, rows: Rows, settings: Around["settings"]): Doing | undefined {
  const seats = session.seats!, busy = seats.filter(({ section, signal }) => section !== "earlier" && doing[signal ?? "person"]);
  const [first, ...others] = busy;
  if (!first) return;
  const started = linesOf(rows, session).findLast(row => row.kind === "turn" && !row.ended && busy.some(seat => seat.row === row.seat));
  const says = new Map(seats.map(({ row, detail, until }) => { const own = seatRow(rows, session, row); return [row, told(own ? stands(rows, own) : label(detail), until && instant(until))]; }));
  return kept(session, "activity", [lang, settings, started, ...says.values()], () => {
    const states = busy.map(({ signal }) => doing[signal ?? "person"]!), detail = ({ row }: ChatSeat) => says.get(row)!;
    // Whoever waits for the person is named before those who only go on.
    const asks = busy[states.indexOf("needs-you")] ?? (others.length ? undefined : first);
    return { id: session.id, who: asks && seated(asks, settings), state: states.find(state => state === "needs-you") ?? states.find(state => state === "running") ?? "waiting", startedAt: started?.since,
      now: asks ? detail(asks) : ui("chat.answering", { who: listed(busy.map(seat => calledIn(seat, settings))) }),
      steps: seats.map((seat): ActivityStep => ({ id: seat.row, title: calledIn(seat, settings), state: runOf(seat), detail: detail(seat) || undefined })) };
  });
}

export { person, turnName };
