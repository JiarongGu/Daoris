import type { ActivityData, ActivityStep, ConversationEntry, HandoffData, Participant } from "@daoris/ui/conversation";
import type { Row, SettingsView } from "../gen/views.ts";
import { firstLine } from "../core/context.ts";
import { givenBy } from "../core/exchange.ts";
import { keptAt } from "../core/files.ts";
import { overtakenOf } from "../core/outputs.ts";
import { accountOf, resultFile, tally } from "../core/handing.ts";
import type { Rows } from "../core/store.ts";
import { after, isOut, standOf, type Stand } from "../core/team.ts";
import { lang, listed, ui } from "../core/translate.ts";
import { kept } from "../core/kept.ts";
import { agent, markOf, partner, person, taker } from "../molecules/people.ts";
import { speaking, told, type Book } from "./lines.ts";

type Settings = Pick<SettingsView, "companions">;
/// `asks` is the part that waits for the person.
export type Away = ActivityData & { asks?: string };

const states: Record<Stand, HandoffData["state"]> = { you: "needs-you", busy: "working", held: "waiting", open: "offered", back: "returned", lost: "failed" };
const partsOf = (rows: Rows, { children }: Row) => children.flatMap(id => rows.get(id) ?? []);

/// The card of what somebody was given or asked: who has it, which project it went to and how far it has come, until what came back is in it. `lead` is the request
/// or the conversation it came from, and `target` the part or the question. What was asked on the way to an answer is listed in it.
export function cardOf(on: Row, { id, at, from, text, target }: { id: string; at: string; from: Participant; text?: string; target: string }, lead: Row, rows: Rows, settings?: Settings): ConversationEntry {
  const part = rows.get(target), account = part && accountOf(rows, part, lead, settings), holder = account?.who, asked = part?.exchange, inside = part && asked ? givenBy(rows, part) : [];
  const sender = lead.groups?.role || lead.task?.role, own = from.kind === "agent" ? from : lead.kind === "session" ? partner(lead, settings) : agent(lead.who);
  const to = part ? taker(rows, part, settings) : agent(ui("ask.someone"));
  return kept(on, "gave", [lang, id, from, own, to, part, holder, sender, account?.place, ...inside], (): ConversationEntry => {
    const { stand = "open", words, until, last, place } = account ?? {}, over = !isOut(stand), result = part?.task?.result;
    // Where the one who has it would be called the same as the one spoken to here, the duties tell them apart. Keep the actual makers and models for the details.
    const same = own.name === to.name, recipient = account?.role || asked?.help && ui("status.helper");
    return { id, kind: "handoff", at, handoff: {
      id, from: same && sender && from === own ? { ...from, name: sender } : from, to: same && recipient ? { ...to, name: recipient } : to, state: states[stand],
      title: told(text ?? part?.text ?? target, place), asks: !!asked && !asked.help || undefined,
      reason: over ? undefined : told(words, until, part?.task?.answers && ui("handout.returns")) || undefined, acts: asked ? asked.to ? ["open"] : [] : part ? ["open"] : [],
      // Work that ended without its result was stopped or given up, and its own words say which.
      outcome: !over ? undefined : stand === "lost" ? told(words, !result?.overtaken && result?.text || last) : [part && overtakenOf(part), result?.text].filter(Boolean).join("\n\n") || part?.latest,
      items: asked ? [
        ...(asked.sent ?? []).map(file => ({ id: keptAt(file), kind: "file" as const, label: file.name, detail: file.revision == null ? ui("handout.sentFiles") : `${ui("handout.sentFiles")} · ${ui("desk.version")} ${file.revision}` })),
        ...inside.map(one => ({ id: one.id, kind: "branch" as const, label: one.text ?? one.id, detail: told(taker(rows, one, settings).name, accountOf(rows, one, part, settings).words) })),
        ...(asked.returned ?? []).map(file => ({ id: keptAt(file), kind: "file" as const, label: file.name, detail: ui("handout.returnedFiles") })),
      ]
        : part && [{ id: target, kind: "branch", label: ui("attention.task") }, ...over ? result?.files?.map(({ name }) => ({ id: resultFile(part, name), kind: "file" as const, label: name })) ?? [] : []],
      at, endedAt: part?.ended ?? (over ? part?.at : undefined),
    } };
  });
}

const time = (moment: ConversationEntry["at"]) => typeof moment === "string" ? Date.parse(moment) : 0;
/// Where something of this moment stands among the lines, or nothing where it belongs with earlier ones that are not here yet.
export function placeAt({ entries, earlier }: Pick<Book, "entries" | "earlier">, moment?: string): number | undefined {
  const when = time(moment), after = moment ? entries.findLastIndex(({ at }) => time(at) <= when) : entries.length - 1;
  return after >= 0 || !earlier ? after + 1 : undefined;
}

/// The card of a part among the lines of the conversation that handed it on.
export const cardFor = (talk: Row, part: Row) => talk.id + "/gave/" + part.id;

/// What a conversation handed on, each part at the moment it was given. The host keeps the parts with the conversation and tells no line of its own for them.
/// A question has one: the act it was asked by.
export function gaveIn(book: Book, talk: Row, rows: Rows, settings?: Settings) {
  for (const part of partsOf(rows, talk)) {
    const at = placeAt(book, part.since);
    if (at === undefined) continue;
    const id = cardFor(talk, part);
    book.leads.set(id, part.id);
    // Several that went out in one moment keep the order they were given in: each finds the one before it already here.
    book.entries.splice(at, 0, cardOf(part, { id, at: part.since, from: part.voice === "person" ? person() : speaking(book.entries, at, partner(talk, settings)), target: part.id }, talk, rows, settings));
  }
}

/// What a task or a conversation gave to others and has not all back: each part and each open question, who has it, in which project and how it stands, with what
/// came out of it under it. It is said over the box, since the lines that tell it move out of sight: what waits for the person before all else, from the one who
/// asks it and not whoever is above them, then who is waited for or how much is back and, while nothing moves, what holds it up. Once nothing is out any more
/// there is nothing to say: the lines hold the results.
export function awayOf(lead: Row, rows: Rows, settings?: Settings): Away | undefined {
  const given = givenBy(rows, lead), open = given.filter(part => isOut(standOf(rows, part)));
  if (!open.length) return;
  // Everyone below is drawn too, so whatever changes there changes this.
  const below: (Row | undefined)[] = [], out: { part: Row; stand: Stand; words?: string; place?: string }[] = [];
  // A question that has its answer is over, and there can be many of them. The parts of the work are counted, so each of them stays.
  const steps = (from: Row, trail: readonly string[]): ActivityStep[] => givenBy(rows, from).filter(part => !trail.includes(part.id) && (part.task || isOut(standOf(rows, part)))).map(part => {
    const { stand, who, until, last, place, ...account } = accountOf(rows, part, from, settings), words = told(account.words, until);
    below.push(part, who);
    if (isOut(stand)) out.push({ part, stand, words, place });
    return { id: part.id, title: told(part.text ?? part.id, place), detail: told(words, last && firstLine(last)), state: markOf(stand), who: taker(rows, part, settings),
      startedAt: part.since, endedAt: isOut(stand) ? undefined : part.ended ?? part.at, children: steps(part, [...trail, part.id]) };
  });
  const list = steps(lead, [lead.id]), asks = out.find(({ part, stand }) => stand === "you" && !givenBy(rows, part).some(one => standOf(rows, one) === "you")), moves = out.some(({ stand }) => stand === "busy");
  // One that waits for another of them, or for this very task, is not what holds them up.
  const follows = (part: Row) => part.detail?.key === "views.now.parts" || part.detail?.key === "views.state.WaitingOnTeam" || after(rows, part).some(({ id }) => id === lead.id || out.some(other => other.part.id === id));
  const stuck = moves ? undefined : out.find(({ part }) => !follows(part)), [first] = open;
  // Where all of it is questions, whoever they went to say more than a count does.
  const only = given.every(({ exchange }) => exchange), alone = only && open.length === 1 && !asks ? out.find(({ part }) => part === first) : undefined;
  return kept(lead, "away", [lang, settings, ...below], () => ({ id: lead.id + "/away", asks: asks?.part.id, steps: list, state: asks ? "needs-you" : moves ? "running" : "waiting", who: alone && taker(rows, alone.part, settings),
    now: asks ? told(asks.part.text, asks.place, asks.words) : alone ? told(alone.part.text, alone.place, alone.words)
      : only ? told(ui("asked.waits", { who: listed([...new Set(open.map(part => taker(rows, part, settings).name))]) }), stuck?.words) : told(tally(rows, lead), stuck?.part.text, stuck?.words) }));
}
