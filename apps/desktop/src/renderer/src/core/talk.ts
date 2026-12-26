// What happened in a room, as one conversation. The person's words and what came of a turn are the room's own. How a turn went is
// in the conversation each one works in: that is put in where the room says who was asked. Longer ago than a conversation goes
// back, the room's words stand alone.
import type { Item, ItemBody } from "@daoris/refs/orca";
import { ownTool } from "../../../../../host/src/own-tools.ts";
import { isOutside } from "../../../../../host/src/own-turns.ts";
import { actWords, type ConversationEntry, type ConversationWords, type HandoffData, type Participant } from "@daoris/ui/conversation";
import { isAskUserQuestionTool, isStructuredAgentSessionStopNote, normalizeToolInput } from "@daoris/refs/orca-tools";
import { answerOf, briefly, callOf, gistOf, heldBy, isCall, leaveIn, type CallItem } from "./calls.ts";
import { attached } from "./files.ts";
import type { People } from "./people.ts";
import { keepsSteps } from "./steps.ts";
import type { Exchange, Line, Seat, State, Talk } from "./store.ts";
import type { Say } from "./words.ts";

type Row<Kind extends ItemBody["kind"]> = Item & { body: Extract<ItemBody, { kind: Kind }> };
const is = <Kind extends ItemBody["kind"]>(item: Item, kind: Kind): item is Row<Kind> => item.body.kind === kind;
interface Placed { at: number; entry: ConversationEntry }
/** Some of what one did, all of it in one turn. */
interface Stretch { at: number; entries: Placed[] }
interface Turn { id: string; at: number; running: boolean; rows: Item[] }

export const lineId = (seq: number) => `said-${seq}`;
/** Which of the room's own two tools a call is of, or a question is about: the one it names, or the one that was given just that. */
function ownOf(item: Item, rows: readonly Item[] = []): string | undefined {
  if (is(item, "tool-call")) return ownTool(item.body.name, normalizeToolInput(item.body.input));
  if (!is(item, "approval")) return undefined;
  const { toolName, title, detail } = item.body, given = JSON.stringify(normalizeToolInput(detail ?? undefined));
  return ownTool(toolName ?? title, normalizeToolInput(detail ?? undefined)) ?? (given && rows.map(row => is(row, "tool-call") && JSON.stringify(normalizeToolInput(row.body.input)) === given ? ownOf(row) : undefined).find(Boolean));
}
/** Looking for a tool of its own and writing its steps down is nothing anybody asked for, and a question stands for itself. */
const aside = ({ body }: CallItem) => body.kind === "tool-call" && (body.name === "ToolSearch" || keepsSteps(body.name) || isAskUserQuestionTool(body.name));
const textOf = ({ body }: Row<"message">) => body.blocks.map(({ text }) => text ?? "").join("");
const speaks = (item: Item): item is Row<"message"> => is(item, "message") && (item.body.role === "assistant" || item.body.role === "reasoning");

type Made = WeakMap<object, { of: readonly unknown[]; entry: ConversationEntry }>;
const entries: Made = new WeakMap(), ends: Made = new WeakMap();
/** An entry is made again only when what it is made of is another. Two that are made of the same thing are kept apart by `made`. */
function once(key: object, of: readonly unknown[], make: () => ConversationEntry, made = entries): ConversationEntry {
  const before = made.get(key);
  if (before && before.of.length === of.length && before.of.every((one, at) => one === of[at])) return before.entry;
  const entry = make();
  made.set(key, { of, entry });
  return entry;
}

function turnsIn(rows: readonly Item[]): { turns: Turn[]; loose: Item[] } {
  const turns = new Map<string, Turn>(), loose: Item[] = [];
  let last: Item | undefined, outside: string | undefined;
  for (const item of rows) {
    // What a helper did is its own, and is read where the helper is.
    if (item.agentId) continue;
    if (is(item, "turn")) { last = item; outside = undefined; }
    // What one did outside every turn is read up to its next words, so that it stands with what the room was told of it.
    const isOut = isOutside(item, last), id = is(item, "turn") ? item.itemId : isOut ? outside ??= `outside/${item.itemId}` : item.turnScope?.turnItemId;
    if (isOut && speaks(item) && item.body.role === "assistant") outside = undefined;
    if (!id) { loose.push(item); continue; }
    const turn = turns.get(id) ?? { id, at: item.observedAt, running: false, rows: [] };
    turns.set(id, turn);
    if (is(item, "turn")) Object.assign(turn, { at: item.body.startedAt ?? turn.at, running: item.body.state === "running" });
    else turn.rows.push(item);
  }
  return { turns: [...turns.values()], loose };
}

/** What one did and said, row by row. `other` is asked first, for the rows that stand for something else, and says whether it took one. */
export function entriesFrom(rows: readonly Item[], running: boolean, from: Participant, folder: string, other: (item: Item, put: (item: Item, entry: ConversationEntry) => void, close: () => void) => boolean = () => false): Placed[] {
  const found: Placed[] = [], put = (item: Item, entry: ConversationEntry) => { found.push({ at: item.observedAt, entry }); };
  // What leave is still asked for has not begun, whatever its maker says.
  const under = rows.filter(isCall).filter(({ body }) => body.kind === "tool-call" && body.state === "running");
  const held = new Set(rows.map(item => is(item, "approval") && item.body.resolution.state === "pending" ? heldBy(item.body, under) : undefined));
  let calls: CallItem[] = [];
  const close = () => {
    const [first] = calls;
    if (first) put(first, once(first, [from, ...calls, ...calls.map(call => held.has(call))], () => ({ kind: "work", id: first.itemId, at: first.observedAt, work: { id: first.itemId, from, calls: calls.map(call => held.has(call) ? { ...callOf(call, folder), state: "queued" } : callOf(call, folder)) } })));
    calls = [];
  };
  for (const [at, item] of rows.entries()) {
    if (other(item, put, close)) continue;
    if (isCall(item)) { if (!aside(item)) calls.push(item); }
    else if (speaks(item)) {
      const text = textOf(item);
      if (!text.trim()) continue;
      close();
      const live = running && at === rows.length - 1;
      put(item, once(item, [from, live], () => item.body.role === "reasoning"
        ? { kind: "reasoning", id: item.itemId, at: item.observedAt, reasoning: { id: item.itemId, from, text, state: live ? "running" : "done", startedAt: item.observedAt, endedAt: item.body.completedAt } }
        : { kind: "message", id: item.itemId, at: item.observedAt, message: { id: item.itemId, from, text, at: item.observedAt, state: live ? "streaming" : undefined } }));
    } else if (is(item, "status") && !item.body.providerFrame && !item.body.failure && !isStructuredAgentSessionStopNote(item.itemId)) {
      close();
      put(item, once(item, [from], () => ({ kind: "step", id: item.itemId, at: item.observedAt, title: item.body.text, from })));
    }
  }
  close();
  return found;
}

function handoffOf(one: Exchange, from: Participant, to: Participant, folder: string, say: Say): HandoffData {
  const { seq, at, text, leave, passed, until } = one, title = gistOf(one, folder, say), answer = answerOf(one, say);
  return { id: `asked-${seq}`, from, to, title, asks: true, note: leave?.command !== undefined ? `\`\`\`\n${leave.command}\n\`\`\`` : leave || title === text.trim() ? undefined : text, at, endedAt: until, actions: [],
    state: until === undefined ? "working" : passed ? "returned" : answer ? "returned" : "declined", outcome: passed ? [answer, say.talk.leftToYou].filter(Boolean).join("\n\n") : answer };
}

/** Where the last of these lines stands that is not later than that, or -1. A long conversation is gone through at every word that is written. */
function lastUpTo(lines: readonly Line[], at: number): number {
  let from = 0, to = lines.length;
  while (from < to) { const middle = from + to >> 1; if (lines[middle]!.at <= at) from = middle + 1; else to = middle; }
  return from - 1;
}

interface Asking extends Pick<State, "sessions" | "writing"> { talk: Talk; /** Where the work is. */ folder: string; person: number; people: People; say: Say }

export function entriesOf({ talk: { seats, said, asked }, folder, sessions, writing, person, people, say }: Asking): ConversationEntry[] {
  const who = new Map(seats.map(seat => [seat.id, people.seat(seat)]));
  const words = (line: Line, from: Participant): ConversationEntry => once(line, [from, who.size], () => ({
    kind: "message", id: lineId(line.seq), at: line.at, message: {
      id: lineId(line.seq), from, text: line.text, at: line.at, ...line.to?.length === 1 && who.size > 1 && { to: who.get(line.to[0]!) }, ...line.files?.length && { attachments: line.files.map(attached) },
    },
  }));

  const went = new Map(seats.map(seat => [seat.id, turnsIn(sessions[seat.session ?? ""] ?? [])]));
  const during = ({ at, until = Infinity }: Exchange) => (turn: Turn) => at <= turn.at && turn.at <= until;

  function stretches(seat: Seat): Stretch[] {
    const from = who.get(seat.id)!, { turns, loose } = went.get(seat.id)!, own = said.filter(line => line.from === seat.id);
    const answers = asked.filter(({ to }) => to === seat.id), answering = answers.some(({ until }) => until === undefined);
    const mine = turns.filter(turn => !answers.some(one => during(one)(turn))), found: Stretch[] = [];
    let last = 0, before = "";
    for (const line of own) {
      // It is of the conversation before, of which nothing else is followed any more.
      if (line.ended) {
        const { ended } = line, what = once(line, [from, folder, say], () => ({ kind: "step", id: `ended-${line.seq}`, at: line.at, title: say.talk.ended(ended.map(one => briefly(one, folder))), from }), ends);
        found.push({ at: line.at, entries: [...line.text ? [{ at: line.at, entry: words(line, from) }] : [], { at: line.at, entry: what }] });
        continue;
      }
      const its = mine.filter(({ at }) => at > last && at <= line.at);
      // The room was told the rest of what it was still saying. That stands there whole already.
      if (!its.length && line.text && before.endsWith(line.text.trim())) { last = line.at; continue; }
      // Why it failed is told at the end of the turn. Some makers also say it as if it were an answer.
      const drawn = its.map(turn => ({ at: turn.at, entries: entriesIn(turn, seat, from).filter(({ entry }) => !(line.failed && entry.kind === "message" && entry.message.text.trim() === line.text.trim())) })), told = drawn.some(({ entries }) => entries.some(({ entry }) => entry.kind === "message"));
      found.push(...drawn);
      before = drawn.flatMap(({ entries }) => entries).reduce((text, { entry }) => entry.kind === "message" ? entry.message.text.trim() : text, "");
      const end: Stretch = { at: drawn.at(-1)?.at ?? line.at, entries: [] };
      if (line.text && !line.failed && !told) end.entries.push({ at: line.at, entry: words(line, from) });
      // A turn in which it only took note of something is no part of this one.
      const since = drawn.find(({ entries }) => entries.length)?.at ?? its.at(-1)?.at;
      end.entries.push({ at: line.at, entry: once(line, [from, since, say], () => ({ kind: "turn", id: `turn-${line.seq}`, at: line.at,
        turn: { id: `turn-${line.seq}`, from, state: line.failed ? "failed" : line.stopped ? "stopped" : "done", startedAt: since, endedAt: line.at, ran: from.model, error: line.failed ? line.text : line.unheard?.length ? say.talk.unheard(line.unheard.length) : undefined } }), ends) });
      found.push(end);
      last = line.at;
    }
    const going = mine.filter(({ at }) => at > last).map(turn => ({ at: turn.at, entries: entriesIn(turn, seat, from) }));
    found.push(...going);
    // The conversation it works in is not followed yet, or has not said as much.
    const text = writing[seat.id];
    if (seat.since !== undefined && text && !answering && !going.some(({ entries }) => entries.some(({ entry }) => entry.kind === "message")))
      found.push({ at: seat.since, entries: [{ at: seat.since, entry: { kind: "message", id: `writing-${seat.id}`, message: { id: `writing-${seat.id}`, from, text, state: "streaming" } } }] });
    // What the maker's side says beside any turn, such as that another account goes on.
    for (const item of loose) if (is(item, "status") && !item.body.providerFrame)
      found.push({ at: item.observedAt, entries: [{ at: item.observedAt, entry: once(item, [from], () => ({ kind: "step", id: item.itemId, at: item.observedAt, title: item.body.text, from })) }] });
    return found;
  }

  function entriesIn({ rows, running }: Turn, seat: Seat, from: Participant): Placed[] {
    const shown = new Set<number>(), askedHere = asked.filter(one => one.from === seat.id);
    return entriesFrom(rows, running, from, folder, (item, put, close) => {
      /** What it asked a colleague stands where it asked, once, however often it asked on. Below it is what they did about it.
       *  Their words are the answer, which the line itself has. */
      const exchange = (one: Exchange | undefined) => {
        if (!one || shown.has(one.seq)) return !!one;
        shown.add(one.seq);
        close();
        const to = who.get(one.to) ?? from, mate = seats.find(({ id }) => id === one.to);
        put(item, once(one, [from, to, say], () => ({ kind: "handoff", id: `asked-${one.seq}`, at: one.at, handoff: handoffOf(one, from, to, folder, say) })));
        if (mate) for (const turn of went.get(mate.id)!.turns.filter(during(one)))
          for (const { entry } of entriesIn(turn, mate, to)) if (entry.kind !== "message" && entry.kind !== "reasoning") put(item, entry);
        return true;
      };
      if (isCall(item)) {
        const own = ownOf(item);
        if (own === "ask_colleague" && exchange(askedHere.find(({ text }) => JSON.stringify(item.body).includes(JSON.stringify(text).slice(1, -1))))) return true;
        if (own !== "remember" || item.body.kind !== "tool-call") return false;
        const { text } = normalizeToolInput(item.body.input) as { text?: string };
        close();
        if (text && item.body.state === "completed") put(item, once(item, [from, say], () => ({ kind: "step", id: item.itemId, at: item.observedAt, title: say.talk.remembered(text), from })));
        return true;
      }
      if (is(item, "approval")) {
        if (ownOf(item, rows)) return true;
        const { title, options, resolution: { state, selectedOptionId, feedback, resolvedAt } } = item.body;
        // A colleague decided it, or is about to. What still waits for the person stands over the box.
        const theirs = askedHere.find(({ mark }) => mark === item.itemId);
        if (theirs) exchange(theirs);
        const choice = options.find(({ id }) => id === selectedOptionId);
        // Nobody answered one that was withdrawn. Where the agent was only cut off, it asks again.
        if (state === "pending" || !choice || theirs && !theirs.passed) return true;
        close();
        put(item, once(item, [from, say], () => ({ kind: "permission", id: item.itemId, at: item.observedAt, permission: { id: item.itemId, from, title: gistOf(theirs ?? { text: title, leave: leaveIn(item.body) }, folder, say),
          state: choice.intent?.startsWith("allow") ? "allowed" : "refused", answer: { label: say.leave.answers[choice.label] ?? choice.label, by: people.me.name, at: resolvedAt ?? undefined, note: feedback } } })));
        return true;
      }
      if (!is(item, "question")) return false;
      const { question, questions, options, resolution: { answers, state } } = item.body;
      if (state !== "pending") for (const one of questions ?? [{ id: "q1", question, options }]) {
        const given = answers?.find(({ questionId }) => questionId === one.id), id = `${item.itemId}/${one.id}`;
        if (!given) continue;
        close();
        put(item, once(given, [from], () => ({ kind: "question", id, at: item.observedAt, question: { id, from, title: one.question, options: one.options.map(({ id, label }) => ({ id, label })), state: "answered", answer: { options: [...given.optionIds], text: given.other } } })));
      }
      return true;
    });
  }

  const mine = said.filter(({ from }) => from === person);
  // Something stands behind the person's words it came after, for these can come in the middle of a turn.
  const parts: { at: number; one: Placed }[][] = [[], ...mine.map(() => [])];
  for (const { at, entries } of seats.flatMap(stretches)) for (const one of entries) parts[lastUpTo(mine, one.at) + 1]!.push({ at, one });
  return parts.flatMap((behind, n) => [...n ? [words(mine[n - 1]!, people.me)] : [], ...behind.sort((a, b) => a.at - b.at).map(({ one }) => one.entry)]);
}

/** What one who is at work does right now, in a few words. `helper` is given for the rows of a helper alone. */
export function doing(rows: readonly Item[] | undefined, folder: string, say: Say, words: ConversationWords, helper = false): string {
  const item = rows?.findLast(item => !!item.agentId === helper && (isCall(item) || speaks(item)));
  if (item && isCall(item) && item.body.kind === "tool-call" && item.body.state === "running" && !aside(item) && !ownOf(item)) {
    const call = callOf(item, folder);
    return [actWords(call, words), call.target?.split("\n")[0]].filter(Boolean).join(" ");
  }
  return item && speaks(item) && item.body.role === "assistant" && item.body.completedAt === undefined ? say.talk.writing : say.talk.thinking;
}
