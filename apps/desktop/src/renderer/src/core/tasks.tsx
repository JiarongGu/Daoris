// What goes on beside the turns of those in a room: the commands they left running, and the helpers they sent off. Each stands with
// the results, and goes on when the answer is there.
import type { ChildWork, Item } from "@daoris/refs/orca";
import { ConversationFlow, type ConversationWords } from "@daoris/ui/conversation";
import type { OutputItem, OutputState, OutputTurn } from "@daoris/ui/outputs";
import { briefly } from "./calls.ts";
import { doing, entriesFrom } from "./talk.ts";
import { call, now, type Seat, type State } from "./store.ts";
import type { Say } from "./words.ts";

interface Around { turns: readonly OutputTurn[]; folder: string; say: Say; words: ConversationWords }

const states: Record<ChildWork["state"], OutputState> = { working: "running", monitoring: "running", unverifiable: "running", waiting: "waiting", blocked: "waiting", done: "done", idle: "stopped" };
/** Claude says so in what the call gives back. */
const written = /Output is being written to: (.+?\.output)/;

const made = new WeakMap<ChildWork, { of: readonly unknown[]; item: OutputItem }>();

function itemOf(child: ChildWork, room: string, rows: readonly Item[], { turns, folder, say, words }: Around): OutputItem {
  const { invocationId } = child.invocation, own = rows.filter(({ agentId, providerParentRef }) => agentId && ([child.id, child.providerId, invocationId].includes(agentId) || providerParentRef === invocationId));
  const begun = rows.find(({ body }) => body.kind === "tool-call" && body.callId === invocationId), turn = turns.findLast(({ at }) => Number(at) <= child.firstObservedAt)?.id ?? "", of = [say, turn, begun, ...own], before = made.get(child);
  if (before && before.of.length === of.length && before.of.every((one, at) => one === of[at])) return before.item;
  const called = begun?.body.kind === "tool-call" ? begun.body : undefined, given = called?.input as { command?: string } | undefined, isCommand = child.kind === "command" || child.kind === "monitor";
  // What an agent says of its command is for whoever opens it. The line itself says what is running.
  const command = isCommand ? given?.command : undefined, name = command === undefined ? child.description ?? child.name ?? child.agentType ?? child.kind : briefly(command, folder), who = { id: child.id, name: child.agentType ?? child.name ?? name, model: child.model };
  const place = isCommand ? written.exec(called?.output?.head ?? "")?.[1] : undefined;
  const item: OutputItem = {
    id: `beside/${child.id}`, session: room, turn, entry: begun?.itemId, call: begun?.itemId, kind: isCommand ? "command" : "task", title: name, note: command === undefined || child.description === command ? undefined : child.description, background: true,
    state: child.outcome === "failed" ? "failed" : child.outcome === "cancelled" ? "stopped" : states[child.state], startedAt: child.firstObservedAt, endedAt: child.settledAt, command: given?.command,
    now: own.length ? doing(own, folder, say, words, true) : child.operation?.input ?? child.lastMessage, stoppable: child.stoppable ? undefined : false,
    place, revision: child.state, every: place === undefined ? undefined : 2000,
    content: own.length ? { type: "custom", render: () => <div className="helper"><ConversationFlow entries={entriesFrom(own, child.settledAt === undefined, who, folder).map(({ entry }) => entry)} /></div> } : isCommand ? place ? undefined : { type: "markdown", text: say.overview.silent } : child.lastMessage ? { type: "markdown", text: child.lastMessage } : undefined,
  };
  made.set(child, { of, item });
  return item;
}

export function tasksIn(room: string, seats: readonly Seat[], { besides, sessions }: Pick<State, "besides" | "sessions">, around: Around): OutputItem[] {
  return seats.flatMap(({ session = "" }) => {
    const { children = [], finishedRuns = [] } = besides[session] ?? {}, all = new Map([...finishedRuns, ...children].map(child => [child.id, child]));
    return [...all.values()].map(child => itemOf(child, room, sessions[session] ?? [], around));
  });
}

/** Ends one of them, and nobody's turn. */
export async function stopTask({ id }: OutputItem) {
  for (const [sessionId, beside] of Object.entries(now().besides)) {
    const taskId = beside?.children?.find(child => `beside/${child.id}` === id)?.providerId;
    if (taskId) await call("agentSession.stopTask", { sessionId, taskId });
  }
}
