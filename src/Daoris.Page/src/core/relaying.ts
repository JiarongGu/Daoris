import type { AccountView, Cast, Relayed, Row, SettingsView, Words } from "../gen/views.ts";
import { over } from "./branches.ts";
import { changes, sameModel } from "./choosing.ts";
import { controls } from "./press.ts";
import { stands } from "./running.ts";
import { canTry } from "./settings.ts";
import type { Rows, Store } from "./store.ts";
import { say, ui } from "./translate.ts";

// The same companion, or the same role, going on with another model in one conversation (note 173): the order its role names, and how the record tells of every
// change. A model the person picks themselves is in `choosing.ts`. Who may take over and in which order is the role's setting, and only the host knows who can once
// it asks them. What is told here is what the settings, the accounts and the record say already.

const key = "relay";
/// Which conversation the window about its model stands over. It belongs to this window alone and is never kept.
export const relayingAt = ({ actions }: Pick<Store, "actions">) => actions.draft(key).key;
export const openRelay = ({ actions }: Pick<Store, "actions">, session: string) => actions.edit(key, { key: session });
export const closeRelay = ({ actions }: Pick<Store, "actions">) => actions.edit(key);

export type Way = { state: "opening" | "done" | "failed"; from?: string; to?: string };
const states: Record<string, Way["state"]> = { "views.move.opening": "opening", "views.move.ran": "done", "views.move.back": "failed", "views.move.unfit": "failed" };

/// From which model to which. The record tells a relay that came back by who could not take it and who goes on. It was asked for the other way round, and that is
/// how the person knows it.
export function wayOf({ key = "", args = {} }: Partial<Words> = {}): Way {
  const state = states[key] ?? "done";
  return state === "failed" ? { state, from: args.to, to: args.from } : { state, from: args.from, to: args.to };
}
export const isWay = (words?: Words) => !!words && words.key in states;

/// What tells the two ends of a change apart where the model is the same: the account, the effort, or both. Two models need nothing more.
export function apart(left?: Cast, asked?: Cast): [left: string[], asked: string[]] {
  if (!left || !asked || !sameModel(left, asked)) return [[], []];
  const accounts = left.account !== asked.account, efforts = left.effort !== asked.effort;
  const told = ({ account, effort }: Cast) => [...accounts && account ? [account] : [], ...efforts ? [effort ?? ui("effort.usual")] : []];
  return [told(left), told(asked)];
}

/// Every relay of one conversation, the latest first, also those whose lines the page has not read back to.
export const relaysOf = (rows: Rows, page: string, session: string): Relayed[] =>
  (rows.get("place/" + page)?.relays ?? []).filter(({ line }) => line.startsWith(session + "/")).reverse();

/// One a role names to go on, and what is known of it before it is asked. `account` is the one that tells why it cannot, or that it can.
export type Follower = { cast: Cast; state: "ready" | "same" | "off" | "unknown"; account?: AccountView };

/// Those the role names, in the order they are asked. The settings are read at the place the conversation works in. On the maker the role is pinned to an account
/// of, that account holds for them too.
export function followersOf({ casts }: Pick<SettingsView, "casts">, rows: Rows, { evidence: { request, resolved } }: Row): Follower[] {
  const own = casts.find(({ role }) => role === request?.role) ?? casts.find(({ role }) => !role), makers = rows.get("accounts")?.providers;
  return (own?.next ?? []).map((cast): Follower => {
    const named = cast.account ?? (cast.provider === own!.cast.provider ? own!.cast.account : undefined);
    if (cast.provider === resolved?.provider && cast.model === resolved?.model && (!named || named === resolved?.account)) return { cast, state: "same" };
    const maker = makers?.find(({ provider }) => provider === cast.provider);
    if (!maker) return { cast, state: "unknown" };
    const usable = maker.accounts.filter(({ name, enabled }) => named ? name === named : enabled), ready = usable.find(canTry);
    return { cast, state: ready ? "ready" : "off", account: ready ?? usable[0] };
  });
}

/// Why the next model cannot be asked right now, as the conversation stands. Only one at work can be made to stop for it.
export function heldFrom(store: Store, row: Row): { why: string; running?: boolean } | undefined {
  const { rows, status } = store.read(), { composer } = controls(row, status?.asks), { detail, evidence: { request, resolved } } = row;
  if (!status?.ready) return { why: ui("views.unavailable") };
  if (store.actions.busy(row.id, "move")) return { why: ui("views.pending") };
  if (changes(row)) return;
  if (detail?.key.startsWith("views.relay.")) return { why: stands(rows, row) ?? say(detail) };
  if (status.asks.some(({ session }) => session === request?.session)) return { why: ui("relay.held.ask") };
  if (composer.includes("interrupt")) return { why: ui("relay.held.running"), running: true };
  return { why: ui(over(row) ? "relay.held.over" : resolved ? "relay.held.now" : "relay.held.unmet") };
}
