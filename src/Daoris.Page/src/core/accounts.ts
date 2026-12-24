import type { AccountView, ProviderView } from "../gen/views.ts";
import { free } from "./names.ts";
import type { Store } from "./store.ts";
import { ui } from "./translate.ts";

/// One account as the settings write it.
export type Definition = { name: string; env: Record<string, string>; enabled?: boolean; site?: string };
/// Whose sign-in an account uses: the one the maker's program already has where it runs, one kept for this account alone, or whatever is in a folder the
/// person chose.
export type Keeping = "local" | "apart" | "chosen";

type Homes = Pick<ProviderView, "homeVariable" | "siteHome" | "homes" | "ignoreCase">;
const plain = (folder: string) => folder.replaceAll("\\", "/").replace(/\/+$/, "");

/// Settings reads account variables in ordinal key order, including aliases of the same name.
export const spelling = (provider: Pick<ProviderView, "ignoreCase"> | undefined, { env }: Definition, key: string) => provider?.ignoreCase
  ? Object.keys(env).sort().findLast(k => k.toUpperCase() === key.toUpperCase()) ?? key : key;

/// The account with one variable changed, or without it where the value is empty.
export function withVariable(provider: Pick<ProviderView, "ignoreCase"> | undefined, item: Definition, key: string, value = ""): Definition {
  const name = spelling(provider, item, key), env = { ...item.env, [name]: value };
  if (!value) delete env[name];
  return { ...item, env };
}

const homeOf = (provider: Homes, item: Definition) => provider.homeVariable ? item.env[spelling(provider, item, provider.homeVariable)] : undefined;
// At another system it stands beside the usual one, which that system knows how to open. Here Daoris has a folder for them.
const rootOf = ({ homes, siteHome }: Homes, site?: string) => site ? siteHome && siteHome + "-" : homes && homes + "/";

/// Whether an account can have a sign-in of its own there with nobody having to name a folder.
export const canKeepApart = (provider: Homes, site?: string) => !!provider.homeVariable && !!rootOf(provider, site);

export function keepingOf(provider: Homes, item: Definition): Keeping {
  const home = homeOf(provider, item), root = rootOf(provider, item.site);
  return !home || item.site && plain(home) === provider.siteHome ? "local" : root && plain(home).startsWith(root) ? "apart" : "chosen";
}

/// The same account with another sign-in. A folder of its own is a new one each time: a name used before never opens what was left there.
export const keep = (provider: Homes, item: Definition, keeping: Keeping) => !provider.homeVariable || keepingOf(provider, item) === keeping ? item
  : withVariable(provider, item, provider.homeVariable, keeping === "apart" ? rootOf(provider, item.site)! + crypto.randomUUID().slice(0, 8) : undefined);

/// The same account at another system. The home and the search path name folders of the system they were written for, and no folder of another.
export function moved(provider: Homes, item: Definition, site?: string): Definition {
  const apart = keepingOf(provider, item) === "apart";
  let there: Definition = { ...item, site: site || undefined };
  for (const key of [provider.homeVariable, "PATH"]) if (key) there = withVariable(provider, there, key);
  return apart && canKeepApart(provider, there.site) ? keep(provider, there, "apart") : there;
}

/// A new account as its form opens. The first of a maker uses the sign-in that is probably there already. Any further one is somebody else's, so it is kept apart.
export function begun(provider: Homes, items: readonly Definition[]): Definition {
  const name = free(new Set(items.map(item => item.name)), number => ui("accounts.nth", { number: String(items.length + number) }));
  const item: Definition = { name, env: {} };
  return items.length && canKeepApart(provider) ? keep(provider, item, "apart") : item;
}

/// Whether saving leaves an account with a folder nobody can have signed in to yet, so the sign-in is what comes next.
export const signsInNext = (provider: Homes, item: Definition, saved?: Definition) =>
  keepingOf(provider, item) === "apart" && (!saved || homeOf(provider, saved) !== homeOf(provider, item) || saved.site !== item.site);

/// An earlier account of the same maker with the same person signed in. An identity that names no person says nothing.
export const twinOf = ({ accounts }: Pick<ProviderView, "accounts">, item: AccountView) => !item.identity?.includes("@") ? undefined
  : accounts.slice(0, accounts.indexOf(item)).find(other => other.enabled && other.identity === item.identity);

/// Signed in, though perhaps at its limit.
export const isConnected = ({ phase }: Pick<AccountView, "phase">) => phase === "signedIn" || phase === "limited";
/// What it runs on is not there, so signing in would fail as the check did.
export const isAbsent = ({ problem }: Pick<AccountView, "problem">) => ["accounts.noProgram", "accounts.noSite", "accounts.siteUnread"].includes(problem?.key ?? "");

type Target = { provider: string; account: string; operation?: string; method?: string; address?: string };
export const pressAccount = ({ actions, read }: Store, verb: string, target?: Target) => actions.run("accounts", read().rows.get("accounts")?.version ?? 0, verb, target);

/// Saves the account in the open editor and goes straight on to its sign-in where that is what comes next. It is in force once the save has answered.
export async function saveAccount(store: Store, provider: ProviderView, index: number, saved?: Definition) {
  const item: Definition = JSON.parse(store.actions.draft("settings").text)[index];
  if (await store.editor.save() && item.enabled !== false && signsInNext(provider, item, saved))
    await pressAccount(store, "login", { provider: provider.provider, account: item.name });
}

/// The accounts that can be read again now.
export const refreshable = (providers: readonly ProviderView[] = []) => providers.flatMap(({ provider, accounts }) =>
  accounts.flatMap(({ name, enabled, canConnect, busy }) => enabled && canConnect && !busy ? [{ provider, account: name }] : []));
/// One press may be in flight, so each is asked about once the one before it has answered.
export async function refreshAll(store: Store) {
  for (const target of refreshable(store.read().rows.get("accounts")?.providers)) await pressAccount(store, "refresh", target);
}
