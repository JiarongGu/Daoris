import type { BranchEnd, Cast, Row } from "../gen/views.ts";
import { titled } from "./navigation.ts";
import { canTry } from "./settings.ts";
import { definite, worded, written, type Draft } from "./press.ts";
import type { Screen, Store } from "./store.ts";
import { placed, sameFolder } from "./where.ts";

type Rows = Screen["rows"];
export type Point = NonNullable<Draft["from"]>;

/// The words for a new direction have a draft of their own, so a message being written to the conversation itself is left alone.
export const draftOf = (session: string) => "branch/" + session;

/// What a conversation is called, wherever another one points to it.
export function nameOf(rows: Rows, place: string) {
  const row = rows.get(place);
  return row ? titled(row, rows) : "#" + place.slice(place.indexOf("/") + 1);
}

/// A line a new direction can leave from: words of the person or of an agent. Work between them goes along with the words after it.
export const canLeave = ({ kind, evidence: { entry }, state }: Row) => kind === "entry" && !!entry
  && ["brief", "message", "text", "partial"].includes(entry.kind) && state?.key !== "status.queued" && state?.key !== "status.offered" && state?.key !== "status.unsaid";

/// Whether the person said it, so it can be said another way.
export const own = ({ voice }: Row) => voice === "person";

/// The entry the conversation has come to.
export const lastLine = (entries: Row[]) => entries.findLast(canLeave)?.evidence.entry?.n;

/// A conversation that takes no more words. What it holds can still be taken on in a new one.
export const over = (row: Row) => row.section === "earlier" && !row.acts.includes("send");

const ended = (store: Store, session: string) => {
  const row = store.read().rows.get(session);
  return !!row && over(row);
};
// Whether the person wrote in the box, rather than only opening it on the words of a line.
const touched = ({ text, initial }: Draft) => text !== initial;

/// Opens the box for a new direction. Words already typed there stay when the person only picks another line, and a conversation that takes no more words
/// gives the ones that wait in it to the new one. Saying a message another way starts from the words as they were: what the person had written here
/// meanwhile goes to the conversation's own box.
export function begin(store: Store, session: string, from: Point, words?: string) {
  const { actions } = store, key = draftOf(session);
  if (definite(actions.operation(session, "branch")?.reply)) actions.forget(session, "branch");
  if (words !== undefined) {
    if (touched(actions.draft(key))) actions.carry(key, session);
    actions.edit(key, { from, text: words, initial: words });
    return;
  }
  actions.edit(key, { from });
  if (ended(store, session)) actions.carry(session, key);
}

/// Puts the box away with what was typed in it. Where nothing else takes words, they stay in sight in the conversation's own box.
export function setAside(store: Store, session: string) {
  const { actions } = store, key = draftOf(session);
  actions.edit(key, { from: undefined });
  if (ended(store, session) && touched(actions.draft(key))) actions.carry(key, session);
}

/// The directions that leave from each line of a conversation.
export function leaving(row: Row) {
  const lines = new Map<string, BranchEnd[]>();
  for (const end of row.branches ?? []) lines.set(end.line, [...lines.get(end.line) ?? [], end]);
  return lines;
}

/// Every conversation opened from one another, the first one on top and each under the one it left.
export function directions(rows: Rows, place: string): { row: Row; depth: number }[] {
  const seen = new Set<string>(), found: { row: Row; depth: number }[] = [];
  let top = rows.get(place);
  while (top?.from && rows.has(top.from.place) && !seen.has(top.id)) {
    seen.add(top.id);
    top = rows.get(top.from.place);
  }
  seen.clear();
  (function walk(row: Row | undefined, depth: number) {
    if (!row || seen.has(row.id)) return;
    seen.add(row.id);
    found.push({ row, depth });
    for (const { place: next } of row.branches ?? []) walk(rows.get(next), depth + 1);
  })(top, 0);
  return found;
}

/// The other directions out of the same conversation, and where this one stands among them.
export function beside(rows: Rows, row: Row) {
  const all = row.from && rows.get(row.from.place)?.branches;
  if (!all || all.length < 2) return;
  const at = all.findIndex(end => end.place === row.id), step = (by: number) => all[(at + by + all.length) % all.length]!.place;
  return { number: at + 1, total: all.length, prior: step(-1), next: step(1) };
}

export type Agent = { key: string; provider: string; model?: string; ready: boolean; reportedBy?: string[] };
const agentKey = ({ provider, model }: Cast) => [provider, model].filter(Boolean).join(" · ");

/// Every agent this computer can run, by maker and model. One whose maker has no account ready is still named, to say why it can't be chosen. An account that has
/// yet to report is taken to offer what its driver names.
export function agents(rows: Rows, providers = rows.get("accounts")?.providers ?? []): Agent[] {
  return providers.flatMap<Agent>(({ provider, accounts, catalog }) => {
    const usable = accounts.filter(account => account.enabled);
    const unlisted = usable.some(account => !account.models && canTry(account)), available = new Set<string>();
    // These are reports, not account requirements. An unchecked account may still offer the model.
    const models = new Map<string, string[]>();
    for (const account of usable) for (const model of new Set(account.models ?? catalog?.map(({ name }) => name))) {
      const names = models.get(model) ?? [];
      if (account.models) names.push(account.name);
      if (canTry(account)) available.add(model);
      models.set(model, names);
    }
    if (!models.size) return [{ key: agentKey({ provider }), provider, ready: usable.some(canTry) }];
    return [...models].map(([model, names]) => ({ key: agentKey({ provider, model }), provider, model,
      ready: unlisted || available.has(model), reportedBy: usable.length > 1 && names.length ? names : undefined }));
  });
}

/// Who goes on: the agent picked for it, else the one that was at work here.
export function agentOf(row: Row, draft: Draft): Cast {
  const { resolved } = row.evidence;
  return draft.provider ? { provider: draft.provider, model: draft.model, effort: draft.effort, account: draft.account }
    : { provider: resolved?.provider, model: resolved?.model, effort: resolved?.effort };
}

/// Has another agent go on, or the same one at another effort or on an account of its own. Nothing of the one before comes along, and the one that was at work
/// here, taken as it was, is no choice to keep.
export function goOnWith(store: Store, row: Row, { provider, model, effort, account }: Cast) {
  const usual = agentOf(row, { text: "" }), same = provider === usual.provider && model === usual.model && effort === usual.effort && !account;
  store.actions.edit(draftOf(row.id), same ? { provider: undefined, model: undefined, effort: undefined, account: undefined } : { provider, model, effort, account });
}
export const agentName = (cast: Cast) => agentKey(cast);

/// Whether it works in a folder that was made for its task and goes back when that ends. A task in a folder of the person's own holds a lease as well.
export const inCopy = ({ evidence: { request } }: Row) => !!request?.lease && request.folder.endsWith("/" + request.lease);

/// Where the new conversation works. The copy a task was given goes back when the task ends, so from there the person picks a folder.
export const folderOf = (row: Row, draft: Draft) => draft.folder ?? (inCopy(row) ? undefined : row.evidence.request?.folder);

/// Lets the person pick another folder in the system's own dialog.
export async function pickFolder(store: Store, session: string) {
  const { folder } = await store.actions.query("home", 0, "folder");
  if (folder) store.actions.edit(draftOf(session), { folder });
}

/// Whether the words can go: something to say, a folder to work in, and nothing still being read or sent.
export function ready(store: Store, row: Row) {
  const draft = store.actions.draft(draftOf(row.id));
  return !!draft.from && written(draft) && !!folderOf(row, draft) && !draft.reading && !store.actions.busy(row.id, "branch");
}

/// Opens the new conversation and goes there, unless the person has gone elsewhere by then. The words leave their box once they are on record, as every
/// message does, and a window that closes first asks what became of them.
export function open(store: Store, row: Row) {
  if (!ready(store, row)) return;
  const { actions } = store, key = draftOf(row.id), draft = actions.draft(key);
  const { role, place: first, folder: from } = row.evidence.request!;
  // Another folder is another place. The project of the first conversation stays there.
  const place = draft.folder && !sameFolder(draft.folder, from) ? placed(store.list("repository").flatMap(row => row.repository ?? []), draft.folder) : first;
  return actions.run(row.id, row.version, "branch", {
    at: draft.from!.entry, instead: draft.from!.instead, text: worded(draft), materials: draft.materials, role,
    workspace: place.workspace, repository: place.repository, room: place.room, folder: folderOf(row, draft), ...agentOf(row, draft),
  }, undefined, "independent", { navigate: true, own: true, box: key });
}
