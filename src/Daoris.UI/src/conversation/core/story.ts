// How a list of entries is laid out as a conversation: where a day begins, who speaks, which question a thing answers, and which stretches are only the way to an answer.
import type { ConversationEntry, Given, Participant, ToolCallData } from "../types";
import { daysBetween, moment } from "./clock";

/** What was done and said on the way to an answer that is there to read. It is one line. */
export interface Trail {
  /** The first thing in it, so the name stays while it grows. */
  id: string;
  entries: ConversationEntry[];
  /** The conversation has gone on since. */
  past: boolean;
}

/** A stretch that goes back to something asked before what stands right above it: a reply came late, and this is what was made of it. */
export interface Late {
  /** The first thing in it. */
  id: string;
  /** What it answers, in the order it was asked: a question by the name it has in `ask`, or a part the person handed out themselves. */
  of: readonly string[];
}

/** `below`: what comes next goes on from it. `above`: it goes on from what stands above. */
export type Joined = "above" | "below" | "both";

export interface FlowRow {
  entry: ConversationEntry;
  /** A new day begins above it. */
  day?: number;
  /** The agent who speaks from here on. One that goes on after the person spoke is not named again. */
  head?: Participant;
  /** Whose words or work it is. */
  who?: Participant;
  unread?: boolean;
  /** `near`: it goes on from what stands above. */
  gap: "none" | "near" | "far";
  /** A person's words that are all in one bubble group, or an agent's that go on below. */
  joined?: Joined;
  /** It is itself something that was asked of the agents and reached them. */
  asking?: boolean;
  /** The one question it answers. Several sent one after another are one, named after the first; each of them carries that name too. Nothing, where nobody can tell. */
  ask?: string;
  /** The stretch it stands in, where that is not the one right after its question. */
  late?: Late;
  /** On the line that ends a turn: the stretch further down in which the same question is answered on. */
  later?: string;
  /** On what a reply came back to: the last one that was read. */
  reply?: string;
  trail?: Trail;
  /** On work whose changed files nothing else in its turn tells of: the reply has not handed them over yet. */
  files?: boolean;
  /** On work that is still the last thing in a turn under way. */
  going?: boolean;
  /** On the line that ends a turn: the answer it ended with, whose acts stand there. */
  ends?: Said;
  /** On that answer. */
  ended?: boolean;
  /** On the line that ends a turn: it ran on what the one before it did. */
  again?: boolean;
}

const speaker = (entry: ConversationEntry): Participant | undefined =>
  entry.kind === "message" ? entry.message.given ? undefined : entry.message.from : entry.kind === "reasoning" ? entry.reasoning.from : entry.kind === "work" ? entry.work.from : entry.kind === "custom" ? entry.from : undefined;

/** These stand on their own, so whoever speaks after one is named again, unless the word stayed with them. */
const apart = new Set<ConversationEntry["kind"]>(["handoff", "exchange", "review", "compare", "step"]);
/** These belong to the turn they stand in. */
const within = new Set<ConversationEntry["kind"]>(["reasoning", "work", "turn", "permission", "question"]);

type Said = Extract<ConversationEntry, { kind: "message" }>;
type Lent = Extract<ConversationEntry, { kind: "handoff" }>;
/** A part that one agent gave to another while it goes on itself. One that was accepted gave the word away with it. */
const isLent = (entry: ConversationEntry, by: Participant | undefined): entry is Lent => entry.kind === "handoff" && entry.handoff.state !== "accepted" && entry.handoff.from.id === by?.id;
/** The person gave a part to someone. Whoever they talk with here goes on afterwards, as after any words of theirs. */
const isSent = (entry: ConversationEntry): entry is Lent => entry.kind === "handoff" && entry.handoff.state !== "accepted" && entry.handoff.from.kind === "person";
/** A line about what the one who speaks did themselves, such as making room to go on. */
const isOwn = (entry: ConversationEntry, by: Participant | undefined) => entry.kind === "step" && entry.from !== undefined && entry.from.id === by?.id;
type ByPerson = Said & { message: { given?: undefined } };
type Brought = Said & { message: { given: Given } };
const isSaid = (entry: ConversationEntry | undefined): entry is Said => entry?.kind === "message";
export const byPerson = (entry: ConversationEntry | undefined): entry is ByPerson => isSaid(entry) && entry.message.from.kind === "person" && !entry.message.given;
/** Words that reached the agents from elsewhere: a brief, another conversation, whoever had the work before. */
const isGiven = (entry: ConversationEntry | undefined): entry is Brought => isSaid(entry) && !!entry.message.given;
/** Put to the agents and wanting an answer, by the person or from elsewhere. */
export const asks = (entry: ConversationEntry | undefined): entry is ByPerson | Brought => byPerson(entry) || isGiven(entry) && !!entry.message.given.asks;
/** Said by one of those who take part. */
export const answers = (entry: ConversationEntry | undefined): entry is Said => isSaid(entry) && !isGiven(entry) && entry.message.from.kind !== "person" && entry.message.from.kind !== "system";
/** Words that still wait in line, or never arrived, are not what is being answered. */
const arrived = ({ message: { state } }: Said) => state !== "queued" && state !== "failed" && state !== "stopped";
/** Whether a turn begins at these words, and whether they stand ahead of one that has yet to begin. */
export const startsTurn = (entry: ConversationEntry): entry is ByPerson | Brought => asks(entry) && arrived(entry);
export const isAhead = (entry: ConversationEntry): boolean => asks(entry) && !arrived(entry);

const isReply = (entry: ConversationEntry): entry is Brought => isGiven(entry) && !asks(entry);
/** What can stand between two turns without either of them having begun. */
const between = (entry: ConversationEntry) => entry.kind === "step" || isSent(entry) || isAhead(entry);

/** What a thing answers. `of` is null where that is not known. */
interface Belongs { at: number; of: readonly string[] | null; late?: Late; later?: string; reply?: string; /** The question last asked when it came. */ after?: string; /** Handed out by the person. */ sent?: boolean }

/** What each thing in a conversation answers, in the order of the record. It answers the question above it, until a turn begins with replies: then it answers whatever
 * the parts they come from were handed out for. A reply that comes in the middle of a turn is read for the question of that turn. */
function attribute(entries: readonly ConversationEntry[]): Map<string, Belongs> {
  const all = new Map<string, Belongs>(), ended = new Map<string, string>();
  let of: Belongs["of"] = [], late: Late | undefined, after: string | undefined, asking = false, rests = true;
  const origin = (id: string): Belongs["of"] => {
    const from = all.get(id), last = from?.reply === undefined ? undefined : all.get(from.reply);
    if (!from) return null;
    // Sent on again after a reply, it can be for whatever was asked in between.
    if (last) return last.after === after ? last.of : null;
    // What the person handed out is a thing they asked for by itself, though that has to be told only once they asked for something else.
    return from.sent && from.after !== after ? [id] : from.of;
  };
  entries.forEach((entry, at) => {
    if (startsTurn(entry)) { if (!asking) { of = [after = entry.id]; late = undefined; } asking = true; rests = false; }
    else if (!isAhead(entry)) asking = false;
    if (rests && isReply(entry)) {
      const replies: Brought[] = [];
      for (let n = at; n < entries.length && (isReply(entries[n]!) || between(entries[n]!)); n++) { const one = entries[n]!; if (isReply(one)) replies.push(one); }
      const found = replies.map(({ message: { given: { answers } } }) => answers === undefined ? of : answers === null ? null : origin(answers));
      const next = found.includes(null) ? null : [...new Set(found.flatMap(one => one!))].sort((a, b) => all.get(a)!.at - all.get(b)!.at);
      if (!next || !of || next.join("\n") !== of.join("\n")) {
        of = next;
        late = next?.length ? { id: entry.id, of: next } : undefined;
        for (const one of late?.of ?? []) { const end = all.get(ended.get(one) ?? ""); if (end) end.later ??= entry.id; }
      }
    }
    all.set(entry.id, { at, of: isAhead(entry) ? [] : of, late: isAhead(entry) ? undefined : late, after, sent: isSent(entry) });
    const from = isReply(entry) && entry.message.given.answers ? all.get(entry.message.given.answers) : undefined;
    if (from) from.reply = entry.id;
    if (entry.kind === "turn") { rests = true; for (const one of of ?? []) ended.set(one, entry.id); }
    else if (!between(entry)) rests = false;
  });
  return all;
}

const told = new WeakMap<readonly ConversationEntry[], Map<string, Belongs>>();
function belonging(entries: readonly ConversationEntry[]) {
  let all = told.get(entries);
  if (!all) told.set(entries, all = attribute(entries));
  return all;
}

const going = ({ state }: ToolCallData) => state === "running" || state === "queued" || state === "needs-you";
const brief = 90;

const lengthOf = (entry: ConversationEntry) => isSaid(entry) ? entry.message.text.trim().length : 0;
/** Words an agent went on from. They are put away once something worth as much came after them. With only a short word after it, a report is still what there is to read. */
const outlived = (said: number, later: number) => later > 0 && said <= Math.max(brief, later * 2);
/** Nobody has answered it yet as far as the words tell, so it stays in sight. */
const wonders = (entry: Said) => /[?？]["”』」)）*_\s]*$/.test(entry.message.text);
const carries = ({ message: { attachments, quote, version } }: Said) => !!attachments?.length || !!quote || !!version;

/** What each thing in a stretch that is over was: something on the way, or something to read. `later` is the length of the longest answer the same agent gave after it.
 * `late`: what comes back in it was asked for before, so the answer above that is the one to this question and not a word on how far things were. */
function onTheWay(turn: FlowRow[], late: boolean): boolean[] {
  const arrival = late ? turn.findIndex(({ entry }) => isGiven(entry) && !asks(entry)) : -1;
  let later = 0;
  const way = turn.map(() => false);
  for (let n = turn.length - 1; n >= 0; n--) {
    const { entry, head, who } = turn[n]!, next = turn[n + 1];
    if (entry.kind === "reasoning" || entry.kind === "work") way[n] = true;
    else if (entry.kind === "permission") way[n] = entry.permission.state !== "waiting";
    else if (isLent(entry, who)) way[n] = later > 0 && entry.handoff.state === "returned";
    // An answer that was only how far things were, and what came back after it.
    else if (entry.kind === "turn") way[n] = later > 0 && entry.turn.state === "done" && !entry.turn.changes?.length;
    else if (isGiven(entry)) way[n] = later > 0 && !entry.message.given.asks && (entry.message.state ?? "done") === "done";
    else if (answers(entry)) {
      const said = lengthOf(entry), over = next?.entry.kind === "turn";
      // The last words before someone else takes over are for the reader.
      way[n] = way[n + 1] === true && !next!.head && outlived(said, later) && (entry.message.state ?? "done") === "done" && !carries(entry) && !(over && wonders(entry));
      later = Math.max(later, said);
    }
    if (head || n === arrival || isSent(entry)) later = 0;
  }
  // The line that ends a turn holds the acts of its answer, so the two stay together.
  turn.forEach(({ entry }, n) => {
    if (entry.kind !== "turn" || !way[n]) return;
    const said = answerOf(turn, n);
    if (said >= 0 && !way[said]) way[n] = false;
  });
  return way;
}

/** Cut off, with something to say of it: nobody knows what it did, so it is not put away with what went well. */
const unknown = ({ state, problem }: ToolCallData) => state === "stopped" && !!problem;
const quiet = (entry: ConversationEntry) => entry.kind === "reasoning" ? entry.reasoning.state !== "running" : entry.kind === "work" ? !entry.work.calls.some(call => going(call) || unknown(call)) : true;
const worthReading = (entry: ConversationEntry) => isSaid(entry) || entry.kind === "custom" || entry.kind === "question" || apart.has(entry.kind) && entry.kind !== "step";

/** `record`: everything there is, where only some of it is shown. What answers what is read there. `together`: several agents hear the person, so whoever answers is named again
    each time the person has spoken. */
export function layOut(entries: ConversationEntry[], unreadFrom?: string, record = entries, together = false): FlowRow[] {
  let speaking: Participant | undefined, voice: Participant | undefined, last: number | undefined, before: ConversationEntry | undefined, ran: string | undefined;
  const belongs = belonging(record), rows = entries.map(entry => {
    const { of, late, later, reply } = belongs.get(entry.id)!, at = moment(entry.at), who = speaker(entry), row: FlowRow = { entry, gap: "far", ask: of?.length === 1 ? of[0] : undefined, late, later, reply };
    if (at !== undefined) {
      if (last === undefined || daysBetween(last, at) !== 0) { row.day = at; voice = undefined; }
      last = at;
    }
    // A part that is handed out, and what only comes back to it, do not take the word from an agent.
    if (isLent(entry, voice) || isSent(entry) || isGiven(entry) && !asks(entry)) speaking = voice;
    else if (isOwn(entry, voice)) speaking = undefined;
    else if (apart.has(entry.kind) || isGiven(entry)) speaking = voice = undefined;
    else if (who) {
      const agent = who.kind !== "person" && who.kind !== "system";
      if (agent && who.id !== voice?.id) row.head = who;
      // The person's words begin something new, so they keep their distance from the work above them and from what answers them.
      else if (who.id === speaking?.id) row.gap = "near";
      speaking = who;
      if (agent) voice = who; else if (together) voice = undefined;
    } else if (before && within.has(entry.kind)) row.gap = "near";
    if (startsTurn(entry)) row.asking = true; else if (!asks(entry)) row.who = who ?? speaking;
    if (entry.kind === "turn" && entry.turn.ran) { row.again = entry.turn.ran === ran; ran = entry.turn.ran; }
    if (entry.id === unreadFrom) row.unread = true;
    if (!before) row.gap = "none";
    before = entry;
    return row;
  });
  join(rows);
  follow(rows);
  close(rows);
  return rows;
}

const whole = (row: FlowRow | undefined) => row !== undefined && row.day === undefined && !row.unread;

function join(rows: FlowRow[]) {
  rows.forEach((row, n) => {
    const next = rows[n + 1], above = rows[n - 1];
    if (!isSaid(row.entry) || isGiven(row.entry)) return;
    const from = row.entry.message.from, same = (other: FlowRow | undefined) => isSaid(other?.entry) && !isGiven(other.entry) && other.entry.message.from.id === from.id;
    if (from.kind === "person") {
      const up = same(above) && whole(row), down = same(next) && whole(next);
      row.joined = up && down ? "both" : up ? "above" : down ? "below" : undefined;
    } else if (row.entry.message.text.length <= brief * 2 && next?.gap === "near" && whole(next) && (next.entry.kind === "work" || next.entry.kind === "reasoning" || same(next))) row.joined = "below";
  });
}

/** The answer a turn ended with, above whatever the host drew for what it handed over. */
function answerOf(rows: FlowRow[], turn: number): number {
  let at = turn - 1;
  while (rows[at]?.entry.kind === "custom") at--;
  return answers(rows[at]?.entry) ? at : -1;
}

/** Whether an agent is at it again after a turn that ended, because something it waited for came back. */
const goesOn = ({ entry }: FlowRow) => entry.kind === "work" || entry.kind === "reasoning" || entry.kind === "permission" || answers(entry) || isGiven(entry);

/** Whether a stretch that goes back to something asked before begins here. */
export const goesBack = ({ entry, late }: FlowRow) => late?.id === entry.id;

/** Finds what was on the way to each answer. What answers one question can take several turns: it begins at what was asked, or at the first of several sent one after another,
 * and again where a late reply goes back to it. */
function follow(rows: FlowRow[]) {
  const starts = rows.flatMap((row, n) => row.asking && !rows[n - 1]?.asking || goesBack(row) ? [n] : []);
  if (starts[0] !== 0) starts.unshift(0);
  let out = false;
  starts.forEach((start, n) => {
    const end = starts[n + 1] ?? rows.length, asked = end < rows.length, all = rows.slice(start, end), closed = all.findLastIndex(({ entry }) => entry.kind === "turn"), again = !asked && all.slice(closed + 1).some(goesOn);
    const told = all.some(({ entry }) => entry.kind === "custom" || entry.kind === "turn" && !!entry.turn.changes?.length), front = asked || closed >= 0 && !again ? undefined : all.findLast(({ entry }) => !asks(entry));
    const sends = all.some(({ entry }) => entry.kind === "handoff" && entry.handoff.state !== "accepted"), late = out && !sends && !goesBack(rows[start]!);
    out ||= sends;
    for (const row of all) if (row.entry.kind === "work") { row.files = !told; row.going = row === front; }
    // While the next turn is under way, what stands above it stays as it was when the last one ended.
    const turn = asked || !again ? all : all.slice(0, closed + 1), closing = all[closed]?.entry;
    if (!asked && closed < 0 || closing?.kind === "turn" && closing.turn.state !== "done") return;
    const way = onTheWay(turn, late), lastRead = turn.findLastIndex(({ entry }) => worthReading(entry) && !byPerson(entry) && !isGiven(entry));
    for (let from = 0; from < turn.length;) {
      let to = from;
      while (way[to] && (to === from || !turn[to]!.head && whole(turn[to]))) to++;
      const inside = turn.slice(from, to);
      if (inside.length > 1 && lastRead >= to && inside.every(({ entry }) => quiet(entry))) {
        const trail: Trail = { id: inside[0]!.entry.id, entries: inside.map(({ entry }) => entry), past: asked || again };
        for (const row of inside) row.trail = trail;
      }
      from = Math.max(to, from + 1);
    }
  });
}

/** The trails as one line each. What the reader saw in the open is not among it yet, and what is left alone is no way to anywhere. */
export function putAway(rows: FlowRow[], open: ReadonlySet<string>): (Trail | undefined)[] {
  const away = rows.map((): Trail | undefined => undefined);
  for (let from = 0; from < rows.length;) {
    const trail = rows[from]!.trail;
    let to = from;
    while (trail && rows[to]?.trail === trail && !open.has(rows[to]!.entry.id)) to++;
    if (to - from > 1) {
      const entries = rows.slice(from, to).map(({ entry }) => entry);
      away.fill(entries.length === trail!.entries.length ? trail : { ...trail!, id: entries[0]!.id, entries }, from, to);
    }
    from = Math.max(to, from + 1);
  }
  return away;
}

/** What can be done with an answer stands at the end of its turn, once, under whatever the host drew for what it handed over. A turn that went wrong has a line to itself. */
function close(rows: FlowRow[]) {
  rows.forEach((row, n) => {
    if (row.entry.kind !== "turn" || row.entry.turn.state !== "done") return;
    const answer = rows[answerOf(rows, n)];
    if (!answers(answer?.entry) || (answer.entry.message.state ?? "done") !== "done") return;
    row.ends = answer.entry;
    answer.ended = true;
  });
}

/** A place to stop at on the way up or down: a question, or a stretch that goes back to one. */
export interface Stop extends Late { /** The row it begins at. */ at: number }
export const stopsOf = (rows: FlowRow[]): Stop[] => rows.flatMap((row, at) => goesBack(row) ? [{ ...row.late!, at }] : row.asking && row.ask === row.entry.id ? [{ id: row.ask, of: [row.ask], at }] : []);
/** The stop before or after the one that is being read. From inside it, the way up leads first to where it begins. */
export function nextStop(stops: readonly Stop[], id: string | undefined, by: 1 | -1, inside: boolean): Stop | undefined {
  const here = stops.findIndex(stop => stop.id === id);
  return here < 0 ? by < 0 ? undefined : stops[0] : by < 0 && inside ? stops[here] : stops[here + by];
}

const nameOf = ({ of, late }: Belongs) => late ? late.id : of?.[0];
/** The stretch something stands in, by its question or by what it begins with where it goes back to one. */
export const stretchOf = (entries: ConversationEntry[], id: string): string | undefined => { const own = belonging(entries).get(id); return own && nameOf(own); };
/** The things that answer in one stretch. It can be named by anything in it. */
export function inStretch(entries: ConversationEntry[], id: string | undefined): ConversationEntry[] {
  const belongs = belonging(entries), name = id === undefined ? undefined : stretchOf(entries, id);
  return name === undefined ? [] : entries.filter(entry => !asks(entry) && nameOf(belongs.get(entry.id)!) === name);
}

/** A stretch that begins with a reply, and the words it ended on so far. `of` is null where nobody can tell what it answers. */
export interface Replied { id: string; of: Belongs["of"]; said?: Said }
export function repliedIn(entries: ConversationEntry[]): Replied[] {
  const belongs = belonging(entries), found: Replied[] = [];
  let own: Replied | undefined;
  for (const entry of entries) {
    const { of, late } = belongs.get(entry.id)!;
    if (isAhead(entry)) continue;
    if (of && !late) { own = undefined; continue; }
    if (!own || late && late.id !== own.id || !late && own.of) found.push(own = { id: late?.id ?? entry.id, of });
    if (answers(entry)) own.said = entry;
  }
  return found;
}

/** What still has to be seen when only the words are asked for: what waits for the person, and what went wrong. */
export function spoken(entry: ConversationEntry): boolean {
  switch (entry.kind) {
    case "reasoning": case "exchange": case "work": return false;
    case "step": return entry.state === "failed";
    case "turn": return entry.turn.state !== "done";
    case "permission": return entry.permission.state === "waiting";
    default: return true;
  }
}

/** What waits for the person: the last thing that cannot go on without an answer. */
export const waitsFor = (entries: ConversationEntry[]): ConversationEntry | undefined =>
  entries.findLast(entry => entry.kind === "permission" ? entry.permission.state === "waiting" : entry.kind === "question" && entry.question.state === "waiting");
