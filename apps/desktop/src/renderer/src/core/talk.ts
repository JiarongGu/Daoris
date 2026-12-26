// What happened in a room, as one conversation. The person's words and what came of a turn are the room's own. How a turn went is
// in the conversation each one works in: that is put in where the room says who was asked. Longer ago than a conversation goes
// back, the room's words stand alone.
import type { Item, ItemBody } from "@daoris/refs/orca";
import type { ConversationEntry, HandoffData, Participant, ToolCallData } from "@daoris/ui/conversation";
import { isAskUserQuestionTool, isStructuredAgentSessionStopNote } from "@daoris/refs/orca-tools";
import { answerOf, callOf, gistOf, isCall, type CallItem } from "./calls.ts";
import type { People } from "./people.ts";
import type { Exchange, Line, Seat, State, Talk } from "./store.ts";
import type { Say } from "./words.ts";

type Row<Kind extends ItemBody["kind"]> = Item & { body: Extract<ItemBody, { kind: Kind }> };
const is = <Kind extends ItemBody["kind"]>(item: Item, kind: Kind): item is Row<Kind> => item.body.kind === kind;
/** Some of what one did, all of it in one turn. */
interface Stretch { at: number; entries: { at: number; entry: ConversationEntry }[] }
interface Turn { id: string; at: number; running: boolean; rows: Item[] }

export const lineId = (seq: number) => `said-${seq}`;
/** The room's own two tools. Each maker writes the server and the tool as one name in its own way. */
const own = (tool: string, item: Item) => (is(item, "tool-call") || is(item, "approval")) && /daoris/i.test(JSON.stringify(item.body)) && JSON.stringify(item.body).includes(tool);
const textOf = ({ body }: Row<"message">) => body.blocks.map(({ text }) => text ?? "").join("");

/** An entry is made again only when what it is made of is another. */
const made = new WeakMap<object, { of: readonly unknown[]; entry: ConversationEntry }>();
function once(key: object, of: readonly unknown[], make: () => ConversationEntry): ConversationEntry {
  const before = made.get(key);
  if (before && before.of.length === of.length && before.of.every((one, at) => one === of[at])) return before.entry;
  const entry = make();
  made.set(key, { of, entry });
  return entry;
}

function turnsIn(rows: readonly Item[]): { turns: Turn[]; loose: Item[] } {
  const turns = new Map<string, Turn>(), loose: Item[] = [];
  for (const item of rows) {
    const id = is(item, "turn") ? item.itemId : item.turnScope?.turnItemId;
    if (!id) { loose.push(item); continue; }
    const turn = turns.get(id) ?? { id, at: item.observedAt, running: false, rows: [] };
    turns.set(id, turn);
    if (is(item, "turn")) Object.assign(turn, { at: item.body.startedAt ?? turn.at, running: item.body.state === "running" });
    else turn.rows.push(item);
  }
  return { turns: [...turns.values()], loose };
}

function handoffOf(one: Exchange, from: Participant, to: Participant, folder: string, say: Say): HandoffData {
  const { seq, at, text, leave, passed, until } = one, title = gistOf(one, folder, say), answer = answerOf(one, say);
  return { id: `asked-${seq}`, from, to, title, asks: true, note: leave || title === text.trim() ? undefined : text, at, endedAt: until, actions: [],
    state: until === undefined ? "working" : passed ? "returned" : answer ? "returned" : "declined", outcome: passed ? [answer, say.talk.leftToYou].filter(Boolean).join("\n\n") : answer };
}

interface Asking extends Pick<State, "sessions" | "writing"> { talk: Talk; /** Where the work is. */ folder: string; person: number; people: People; say: Say }

export function entriesOf({ talk: { seats, said, asked }, folder, sessions, writing, person, people, say }: Asking): ConversationEntry[] {
  const who = new Map(seats.map(seat => [seat.id, people.seat(seat)]));
  const words = (line: Line, from: Participant): ConversationEntry => once(line, [from, who.size], () => ({
    kind: "message", id: lineId(line.seq), at: line.at, message: {
      id: lineId(line.seq), from, text: line.text, at: line.at, ...line.to?.length === 1 && who.size > 1 && { to: who.get(line.to[0]!) },
    },
  }));

  const went = new Map(seats.map(seat => [seat.id, turnsIn(sessions[seat.session ?? ""] ?? [])]));
  const during = ({ at, until = Infinity }: Exchange) => (turn: Turn) => at <= turn.at && turn.at <= until;

  function stretches(seat: Seat): Stretch[] {
    const from = who.get(seat.id)!, { turns, loose } = went.get(seat.id)!, own = said.filter(line => line.from === seat.id);
    const answers = asked.filter(({ to }) => to === seat.id), answering = answers.some(({ until }) => until === undefined);
    const mine = turns.filter(turn => !answers.some(one => during(one)(turn))), found: Stretch[] = [];
    let last = 0;
    for (const line of own) {
      const its = mine.filter(({ at }) => at > last && at <= line.at);
      // Why it failed is told at the end of the turn. Some makers also say it as if it were an answer.
      const drawn = its.map(turn => ({ at: turn.at, entries: entriesIn(turn, seat, from).filter(({ entry }) => !(line.failed && entry.kind === "message" && entry.message.text.trim() === line.text.trim())) })), told = drawn.some(({ entries }) => entries.some(({ entry }) => entry.kind === "message"));
      found.push(...drawn);
      const end: Stretch = { at: drawn.at(-1)?.at ?? line.at, entries: [] };
      if (line.text && !line.failed && !told) end.entries.push({ at: line.at, entry: words(line, from) });
      end.entries.push({ at: line.at, entry: once(line, [from, its[0]?.at, say], () => ({ kind: "turn", id: `turn-${line.seq}`, at: line.at,
        turn: { id: `turn-${line.seq}`, from, state: line.failed ? "failed" : line.stopped ? "stopped" : "done", startedAt: its[0]?.at, endedAt: line.at, ran: from.model, error: line.failed ? line.text : line.unheard?.length ? say.talk.unheard(line.unheard.length) : undefined } })) });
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

  function entriesIn({ rows, running }: Turn, seat: Seat, from: Participant): Stretch["entries"] {
    const found: Stretch["entries"] = [], put = (item: Item, entry: ConversationEntry) => { found.push({ at: item.observedAt, entry }); };
    const shown = new Set<number>();
    let calls: CallItem[] = [];
    const close = () => {
      const [first] = calls;
      if (first) put(first, once(first, [from, ...calls], () => ({ kind: "work", id: first.itemId, at: first.observedAt, work: { id: first.itemId, from, calls: calls.map(call => callOf(call, folder)) } })));
      calls = [];
    };
    /** What it asked a colleague stands where it asked, once, however often it asked on. Below it is what they did about it.
     *  Their words are the answer, which the line itself has. */
    const exchange = (item: Item, one: Exchange | undefined) => {
      if (!one || shown.has(one.seq)) return !!one;
      shown.add(one.seq);
      close();
      const to = who.get(one.to) ?? from, mate = seats.find(({ id }) => id === one.to);
      put(item, once(one, [from, to, say], () => ({ kind: "handoff", id: `asked-${one.seq}`, at: one.at, handoff: handoffOf(one, from, to, folder, say) })));
      if (mate) for (const turn of went.get(mate.id)!.turns.filter(during(one)))
        for (const { entry } of entriesIn(turn, mate, to)) if (entry.kind !== "message" && entry.kind !== "reasoning") put(item, entry);
      return true;
    };
    const askedHere = asked.filter(one => one.from === seat.id);
    for (const [at, item] of rows.entries()) {
      if (isCall(item)) {
        if (own("ask_colleague", item) && exchange(item, askedHere.find(({ text }) => JSON.stringify(item.body).includes(JSON.stringify(text).slice(1, -1))))) continue;
        // A question stands for itself.
        if (!is(item, "tool-call") || !isAskUserQuestionTool(item.body.name)) calls.push(item);
      } else if (is(item, "message") && item.body.role !== "user") {
        const text = textOf(item);
        if (!text.trim()) continue;
        close();
        const live = running && at === rows.length - 1;
        put(item, once(item, [from, live], () => item.body.role === "reasoning"
          ? { kind: "reasoning", id: item.itemId, at: item.observedAt, reasoning: { id: item.itemId, from, text, state: live ? "running" : "done", startedAt: item.observedAt, endedAt: item.body.completedAt } }
          : { kind: "message", id: item.itemId, at: item.observedAt, message: { id: item.itemId, from, text, at: item.observedAt, state: live ? "streaming" : undefined } }));
      } else if (is(item, "approval")) {
        if (own("ask_colleague", item) || own("remember", item)) continue;
        const { title, options, resolution: { state, selectedOptionId, feedback, resolvedAt } } = item.body;
        // A colleague decided it, or is about to. What still waits for the person stands over the box.
        const theirs = askedHere.find(one => one.text.startsWith(title) && Math.abs(one.at - item.observedAt) < 60_000 && !shown.has(one.seq));
        if (theirs) exchange(item, theirs);
        const choice = options.find(({ id }) => id === selectedOptionId);
        // Nobody answered one that was withdrawn. Where the agent was only cut off, it asks again.
        if (state === "pending" || !choice || theirs && !theirs.passed) continue;
        close();
        put(item, once(item, [from, say], () => ({ kind: "permission", id: item.itemId, at: item.observedAt, permission: { id: item.itemId, from, title: theirs ? gistOf(theirs, folder, say) : title,
          state: choice.intent?.startsWith("allow") ? "allowed" : "refused", answer: { label: say.leave.answers[choice.label] ?? choice.label, by: people.me.name, at: resolvedAt ?? undefined, note: feedback } } })));
      } else if (is(item, "question") && item.body.resolution.state !== "pending") {
        const { question, questions, options, resolution: { answers } } = item.body;
        for (const one of questions ?? [{ id: "q1", question, options }]) {
          const given = answers?.find(({ questionId }) => questionId === one.id), id = `${item.itemId}/${one.id}`;
          if (!given) continue;
          close();
          put(item, once(given, [from], () => ({ kind: "question", id, at: item.observedAt, question: { id, from, title: one.question, options: one.options.map(({ id, label }) => ({ id, label })), state: "answered", answer: { options: [...given.optionIds], text: given.other } } })));
        }
      } else if (is(item, "status") && !item.body.providerFrame && !item.body.failure && !isStructuredAgentSessionStopNote(item.itemId)) {
        close();
        put(item, once(item, [from], () => ({ kind: "step", id: item.itemId, at: item.observedAt, title: item.body.text, from })));
      }
    }
    close();
    return found;
  }

  const mine = said.filter(({ from }) => from === person);
  /** Behind which of the person's words something stands, for these can come in the middle of a turn. */
  const behind = (at: number) => mine.findLastIndex(line => line.at <= at);
  const parts = seats.flatMap(stretches).flatMap(({ at, entries }) => entries.map(one => ({ after: behind(one.at), at, one })));
  return [-1, ...mine.keys()].flatMap(n => [
    ...n < 0 ? [] : [words(mine[n]!, people.me)],
    ...parts.filter(({ after }) => after === n).sort((a, b) => a.at - b.at).map(({ one }) => one.entry),
  ]);
}

/** The call that is running now, for one who is at work. */
export function doing(rows: readonly Item[] | undefined, folder: string): ToolCallData | undefined {
  const item = rows?.findLast(item => is(item, "tool-call"));
  return item && isCall(item) && item.body.kind === "tool-call" && item.body.state === "running" ? callOf(item, folder) : undefined;
}
