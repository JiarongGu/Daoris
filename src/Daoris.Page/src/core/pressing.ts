import type { Permission, PressReply, Refusal, Row, Steer } from "../gen/views.ts";
import { askRow, canRetry, controls, definite, sessionEdits, type Actions, type Operation } from "./press.ts";
import { audienceOf, interrupt, seatsOf, several, speakerOf, tell } from "./circle.ts";
import type { Store } from "./store.ts";
import { changes, taskControls } from "./tasks.ts";
import { asking, nameOf, reach } from "./team.ts";
import { openChoosing } from "./choosing.ts";
import { say, ui } from "./translate.ts";

export const toldOf = ({ words, text }: Refusal) => [say(words), text].filter(Boolean).join(" ");
const same = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b);

type Press = { row: string; version: number; verb: string; payload?: unknown };

/// A press whose end is shown where it was made: it settles when the host has answered, and a refusal is thrown in the host's own words. While an earlier
/// press of the same act is unanswered, pressing again asks about that one. A different answer cannot overtake it.
export async function press(actions: Actions, { row, version, verb, payload }: Press, options?: Parameters<Actions["run"]>[6]): Promise<PressReply | undefined> {
  const prior = actions.operation(row, verb);
  let reply: PressReply | undefined;
  if (prior && !definite(prior.reply)) {
    if (!prior.reply || !same(prior.request.payload, payload)) throw new Error(ui("notConfirmed"));
    await actions.retry(prior.request.operationId);
    ({ reply } = prior);
  } else {
    await actions.run(row, version, verb, payload, settled => { reply = settled; }, "row", options);
    reply ??= actions.operation(row, verb)?.reply;
  }
  if (reply?.refusal) throw new Error(toldOf(reply.refusal));
  return reply;
}

/// An edit of a list entry: pinned, put away, read or named. The position says how far the person had read when they made it.
export function edit({ actions }: Store, { id, version, navigation: nav }: Row, verb: string, text?: string) {
  return text === undefined ? press(actions, { row: id, version: nav?.position ?? version, verb, payload: { mark: nav?.marked } })
    : press(actions, { row: id, version, verb, payload: { text } });
}

/// Asks something of a conversation. The control that asks says when that is refused, so it is not told a second time over the box. One nobody has
/// answered stays, where it can be asked about again.
export async function ask({ actions }: Store, { id, version }: Row, verb: string) {
  try { await press(actions, { row: id, version, verb }); } finally {
    const asked = actions.operation(id, verb);
    if (asked) actions.dismiss(asked.request.operationId);
  }
}
export const compact = (store: Store, row: Row) => ask(store, row, "compact");

/// Answers a live card with the choice the person picked. A reason goes with a refusal where the agent hears it. Where it does not, the words wait in the
/// conversation's own box, so nothing the person wrote is lost.
export async function answer({ actions }: Store, card: Permission, choice: number, note?: string) {
  const { key, args } = card.choices[choice]!, heard = key === "refuse" && card.deliversRefusalReason;
  await press(actions, { row: askRow(card), version: card.version, verb: "answer", payload: { answer: key, scope: args?.scope, text: heard && note || undefined } });
  if (note && !heard && card.session) actions.restore("session/" + card.session, { text: note });
}

/// Who hears what is typed under a place, and how it goes. The words wait under `key`, so the same draft is there wherever the box stands.
export type Talk = { key: string; verb: string; hint: string; row: Row; running: boolean; send: () => void; stop?: () => void; /** Why the words cannot reach whoever they are for. */ blocked?: string; scope?: Steer | undefined; /** The conversation whose queue the words join. */ joins?: Row };
export function talkOf(store: Store, row: Row): Talk | undefined {
  const { rows, status, settings } = store.read(), { actions } = store;
  const to = row.task ? rows.get(asking(row) ?? "") : row;
  if (to) {
    const { composer } = controls(to, status?.asks), named = actions.draft(to.id).to, chat = several(to, named) ? audienceOf({ rows, settings }, to, named) : undefined;
    // Someone else can be asked in to go on with, also once the agent it began with takes no more words.
    if (!composer.includes("send") && !(chat?.heard.length && !status?.asks.some(card => "session/" + card.session === to.id))) return;
    const running = seatsOf(to).some(({ acts }) => acts.includes("interrupt"));
    // In a chat of several the box is about those the words are for. The question of another is answered where it stands.
    const busy = !chat || chat.heard.every(({ seat }) => seat?.acts.includes("interrupt")), hint = to.question !== undefined && (!chat || chat.heard.some(({ seat }) => seat?.section === "needsYou"))
      ? ui("team.waits", { who: speakerOf(to, settings) }) : ui(running && busy ? "composer.running" : "message");
    const blocked = !chat ? undefined : chat.blocked ? ui("chat.cannot", { who: chat.blocked.name, why: chat.blocked.why ?? "" }) : chat.heard.length ? undefined : ui("chat.nobody");
    return { key: to.id, verb: "send", row: to, joins: to, running, hint, blocked, send: () => void tell(actions, { rows, settings }, to), stop: running ? () => interrupt(store, to) : undefined };
  }
  if (changes(row)) {
    const now = reach(rows, row, "redirect", actions.draft(row.id).subtree);
    return { key: row.id, verb: "redirect", row, running: false, scope: row.children.length ? row.task?.steering.find(({ action }) => action === "redirect") : undefined,
      hint: now.length ? ui("team.hears", { who: now.map(nameOf).join(" · ") }) : ui("team.hearsLater"), send: () => void store.tasks.change(row) };
  }
}

export type Offer = { verb: string; next: boolean; danger: boolean; busy: boolean; /** It asks for more first, in a form beside its own page. */ opens?: boolean; run: () => void };

/// What the person can do with a place besides talking to it, as the host offers it: the acts that lead on first, then the rest. Starting an agent on a task is
/// one press, and so is what a conversation offers. Every other act on a task, and handing work on from either, says what it does, and what more it needs, in
/// its form in the column beside the page before anything happens. Going on with another model opens the list it is picked from.
export function offersOf(store: Store, row: Row): Offer[] {
  const { actions } = store, { status } = store.read();
  const offer = (verb: string, next: boolean, opens: boolean, press: () => unknown): Offer => ({ verb, next, opens, danger: ["stop", "abandon"].includes(verb), busy: actions.busy(row.id, verb),
    run() { if (store.tasks.begin(row, verb)) store.choosePane({ tab: "work" }); else void press(); } });
  if (!row.task) return controls(row, status?.asks).header.map(verb => offer(verb, false, verb === "split" || verb === "move", () => verb === "move" ? openChoosing(store, row.id) : actions.run(row.id, row.version, verb)));
  const { next, brakes, more } = taskControls(row);
  return [...next, ...brakes, ...more].map(verb => offer(verb, next.includes(verb), verb !== "claim", () => store.tasks.run(row.id, row.version, verb, {})));
}

/// Handing a part of this on to someone else, from a task or a conversation, where the host offers it. What is typed in its box goes along.
export const handOut = (store: Store, row: Row) => offersOf(store, row).find(({ verb }) => verb === "split");

/// The presses of a place that need the person: words that did not arrive and are shown nowhere else, and what was refused or has no answer so far. A folder
/// is asked for in a window of its own, which can be gone without a word, so it can be asked for again at once. An edit that was refused has said so where
/// it was made.
export const unsettled = (actions: Actions, row: string): Operation[] => [...new Set([...actions.returned(row), ...actions.forRow(row).filter(operation => {
  const { request, reply } = operation;
  return reply ? reply.refusal && !(definite(reply) && sessionEdits.includes(request.verb)) : canRetry(operation);
})])];

/// Why the words of a box cannot go right now: a file is still being read, or nobody knows yet what became of the last ones.
export function held(actions: Actions, box: string, verb: string, row = box) {
  if (actions.draft(box).reading) return ui("materials.reading");
  if (!actions.busy(row, verb)) return;
  const left = actions.departed(box), under = left && !definite(left.reply) ? left : actions.operation(row, verb);
  return ui(under?.reply ? "notConfirmed" : under?.request.rejoin ? "editor.checking" : "editor.sending");
}
