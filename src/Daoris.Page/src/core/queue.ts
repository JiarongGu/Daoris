import { useEffect, useState } from "react";
import type { PendingInput, PressReply, Row } from "../gen/views.ts";
import { definite, type Actions, type Operation } from "./press.ts";
import type { Store } from "./store.ts";

const acts = ["advance", "revise", "unsay"];

/// The words of a waiting message while the person changes them, apart from the ones in the editor.
export const formOf = (session: string, entry: number | "") => "queue/" + session + "/" + entry;

/// Whether a waiting message still takes an act, or any at all.
export const may = ({ acts }: PendingInput, name?: string) => name ? acts.includes(name) : acts.length > 0;

/// What the person can do with the messages an agent has not taken up yet. The runtime settles each against the agent's own reading, so a change
/// either reaches the message before the agent does or is refused, and never both.
export function queueActions(actions: Actions) {
  const about = (entry: number) => (op: Operation) =>
    acts.includes(op.request.verb) && (op.request.payload as { entry?: number } | undefined)?.entry === entry;

  async function run({ id, version }: Row, entry: number, verb: string, text?: string) {
    let reply: PressReply | undefined;
    await actions.run(id, version, verb, { entry, text }, settled => { reply = settled; }, "independent", { related: about(entry) });
    return !!reply && !reply.refusal;
  }

  const last = (session: string, entry: number) => actions.forRow(session).filter(about(entry)).at(-1);

  return {
    last,
    busy: (session: string, entry: number) => { const op = last(session, entry); return !!op && !definite(op.reply); },
    unsay: (session: Row, { number }: PendingInput) => run(session, number, "unsay"),
    advance: (session: Row, { number }: PendingInput) => run(session, number, "advance"),
    async revise(session: Row, { number }: PendingInput) {
      const form = formOf(session.id, number), draft = actions.draft(form);
      const changed = await run(session, number, "revise", draft.text);
      if (changed && draft === actions.draft(form)) actions.edit(form);
      return changed;
    },
    /// Ends what the agent is doing so that it reads this message next.
    async now(session: Row, item: PendingInput) {
      if (item.acts.includes("advance") && !await run(session, item.number, "advance")) return;
      await actions.run(session.id, session.version, "interrupt");
    },
  };
}

/// The waiting messages a person is changing. Their words are drafts, so a look at another conversation leaves them half changed as they were. Should the
/// agent start on one meanwhile, the changed words move to the conversation's editor, and `moved` says so until it is read.
export function useRevising({ actions, queue }: Store, session: string, waiting: readonly PendingInput[] = []) {
  const [moved, tell] = useState<string>(), forms = formOf(session, "");
  const open = actions.opened(forms).map(form => Number(form.slice(forms.length)));
  const still = waiting.filter(item => open.includes(item.number) && may(item, "revise"));
  // A change still on its way decides first whether the agent has these words already.
  const gone = open.filter(number => !still.some(item => item.number === number) && !queue.busy(session, number));
  useEffect(() => {
    for (const number of gone) {
      const form = formOf(session, number), { aside: [away] = [], ...now } = actions.draft(form), { text, initial } = away ?? now, last = queue.last(session, number);
      const arrived = !!last?.reply && !last.reply.refusal && (last.request.payload as { text?: string }).text === text;
      actions.edit(form);
      if (!text.trim() || text === initial || arrived) continue;
      actions.restore(session, { text });
      tell(session);
    }
  }, [session, gone.join()]);
  return {
    // Those the person put away wait in the queue as they were sent, until they are opened again.
    items: still.filter(({ number }) => actions.draft(formOf(session, number)).initial !== undefined), moved: moved === session, read: () => tell(undefined),
    begin({ number, text }: PendingInput) {
      const form = formOf(session, number), { initial, aside: [away] = [] } = actions.draft(form);
      if (initial === undefined) actions.hold(form, away ?? { text, initial: text });
    },
    putAway: ({ number }: PendingInput) => actions.putAway(formOf(session, number)),
    end: ({ number }: PendingInput) => actions.edit(formOf(session, number)),
  };
}
