import type { Cast, Row } from "../gen/views.ts";
import { over } from "./branches.ts";
import { pinnedTo } from "./overview.ts";
import { controls, type Actions } from "./press.ts";
import type { Rows, Screen, Store } from "./store.ts";

/// Another model, effort or account for a conversation that is under way, picked by the person where it stands (note 195, and note 202 for how it is told). The host changes it only while nothing
/// runs, so a pick made before that waits here. It belongs to this window alone: a model never changes on the word of a window that has long been closed.

const key = "choose";
/// Which conversation the list of models stands over.
export const choosingAt = ({ actions }: Pick<Store, "actions">) => actions.draft(key).key;
export const openChoosing = ({ actions }: Pick<Store, "actions">, session: string) => actions.edit(key, { key: session });
export const closeChoosing = ({ actions }: Pick<Store, "actions">) => actions.edit(key);

/// Which conversation a window opened from this page is about: the page's own, or one of those who share its chat.
export function subjectAt(rows: Rows, page: string, at?: string) {
  return at && (at === page || rows.get(page)?.seats?.some(({ row }) => row === at)) ? rows.get(at) : undefined;
}

/// What a conversation works on, as the person could have picked it. An account that Daoris chose is none the person holds it to.
export function inUse(rows: Rows, row: Row): Cast {
  const { provider, model, effort } = row.evidence.resolved ?? {};
  return { provider, model, effort, account: pinnedTo(rows, row) };
}
export const sameModel = (one: Cast, other: Cast) => one.provider === other.provider && one.model === other.model;
const same = (one: Cast, other: Cast) => sameModel(one, other) && one.effort === other.effort && one.account === other.account;

/// What a pick waits for. The next message in the queue starts as soon as a turn is over, so those go first.
export const waitsFor = ({ queue, acts }: Row): "turn" | "queue" | "other" => queue?.length ? "queue" : acts.includes("interrupt") ? "turn" : "other";
/// Whether the conversation could go on with another model right now.
export const changes = ({ acts }: Row) => acts.includes("move");
/// Whether ending the turn under way is all that stands between a pick and its model.
export const canHurry = (row: Row, asks?: Parameters<typeof controls>[1]) => waitsFor(row) === "turn" && controls(row, asks).composer.includes("interrupt");

export type Picked = { cast: Cast; /** The version of the picture the host refused it over. Only a newer one is worth asking about again. */ refused?: number };

export function choiceActions(actions: Actions, screen: () => Screen, picked: Map<string, Picked>) {
  const put = (session: string, pick?: Picked) => {
    if (pick) picked.set(session, pick); else if (!picked.delete(session)) return;
    actions.paint();
  };
  /// The one the host is being asked for, until it has refused or the conversation tells of it. Checking an account can take it a while.
  const asking = (session: string): Cast | undefined => {
    const press = actions.operation(session, "move"), to = press?.request.payload as Cast | undefined;
    return press && to?.provider && (!press.reply || !press.reply.refusal && (screen().rows.get(session)?.version ?? 0) <= press.request.version) ? to : undefined;
  };
  return {
    /// The pick that still waits for this conversation.
    at: (session: string) => actions.note("choice/" + session, () => picked.get(session)?.cast),
    asking,
    /// Has the conversation go on with this, at once where it can. Picking what is at work already takes back a pick that waits.
    take(session: string, cast: Cast) {
      const { rows } = screen(), row = rows.get(session);
      if (row) put(session, same(cast, asking(session) ?? inUse(rows, row)) ? undefined : { cast });
    },
    drop: (session: string) => put(session),
    /// Asks for every pick whose conversation has come to rest. It runs with each picture, whichever page is open, and once a press has been answered.
    settle() {
      if (!picked.size) return;
      const { rows, status } = screen();
      for (const [session, { cast: wanted, refused }] of picked) {
        const row = rows.get(session), sent = actions.operation(session, "send");
        // It has ended, or whoever took over meanwhile is the one that was picked. Only its own page holds what tells the account.
        if (row && (over(row) || rows.has("place/" + (row.circle ?? session)) && !asking(session) && same(wanted, inUse(rows, row)))) { picked.delete(session); continue; }
        if (!row || !status?.ready || !changes(row) || refused !== undefined && row.version <= refused) continue;
        // Words on their way start a turn of their own, and nobody knows yet what became of an earlier press.
        if (actions.busy(session, "move") || asking(session) || sent && !sent.reply) continue;
        picked.delete(session);
        const { provider, model, effort, account } = wanted, cast = { provider, ...model && { model }, ...effort && { effort }, ...account && { account } };
        void actions.run(session, row.version, "move", cast, ({ refusal }) => {
          // The turn had begun before the press arrived. That is no failure yet, once. After that the person reads why.
          if (refusal?.words.key !== "views.moveRefused" || refused !== undefined || picked.has(session)) return;
          picked.set(session, { cast, refused: row.version });
          const asked = actions.operation(session, "move");
          if (asked) actions.dismiss(asked.request.operationId);
        });
      }
    },
  };
}

const waiting = (row?: Row) => row?.providers?.some(({ accounts }) => accounts.some(one => one.enabled && !one.busy && !one.problem && one.phase === "unchecked"));
/// Asks the accounts nobody has asked yet what they run. A list of models may be the first place in this window that needs to know, and only then is it read.
export async function readAccounts({ actions, read }: Pick<Store, "actions" | "read">) {
  const row = read().rows.get("accounts");
  if (row && waiting(row)) await actions.run(row.id, row.version, "inspect");
}
/// Whether accounts are still being asked, so a list that lacks a model may yet get it.
export const readingAccounts = ({ actions, read }: Pick<Store, "actions" | "read">) =>
  actions.busy("accounts", "inspect") || !!read().rows.get("accounts")?.providers?.some(({ accounts }) => accounts.some(one => one.enabled && one.busy && !one.models && !one.prompt));
