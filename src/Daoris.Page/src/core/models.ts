import type { AccountView, Cast, CastVerdict, Model, ProviderView, Row } from "../gen/views.ts";
import { agentName, agents } from "./branches.ts";
import type { Screen } from "./store.ts";

type Rows = Screen["rows"];

/// What was reported of one model. A field that is not there was not reported, and an empty list is an answer.
export type Facts = Omit<Model, "name" | "family">;
/// What holds whichever account runs it. `byAccount` has each account that says otherwise, and `accounts` those that can be asked for it where not all can.
export type Known = Facts & { byAccount?: Record<string, Facts>; accounts?: string[] };

// From light to deep, for the names makers share. A level with another name keeps the place its maker gave it.
const scale = ["none", "minimal", "low", "medium", "high", "xhigh", "max", "ultra"];
const ordered = (levels: readonly string[]) => levels.every(level => scale.includes(level)) ? [...levels].sort((a, b) => scale.indexOf(a) - scale.indexOf(b)) : [...levels];

/// Every level these models have, from light to deep. Where a model is lowered, this is the order it is lowered in.
export function levelsOf(models: Iterable<Facts>): string[] {
  const found = new Set<string>();
  for (const { efforts = [], byAccount = {} } of models as Iterable<Known>) for (const list of [efforts, ...Object.values(byAccount).map(one => one.efforts ?? [])]) for (const level of list) found.add(level);
  return [...scale.filter(level => found.has(level)), ...[...found].filter(level => !scale.includes(level))];
}

// What the account says of the model, with what its driver knows where the account is silent.
function factsOf(report?: Model, card?: Model): Facts {
  const own = (field: keyof Facts) => report?.[field] ?? card?.[field] ?? undefined, efforts = own("efforts") as string[] | undefined, usual = own("defaultEffort") as string | undefined;
  return { displayName: own("displayName") as string | undefined, description: own("description") as string | undefined, window: own("window") as number | undefined,
    maxWindow: own("maxWindow") as number | undefined, inputs: own("inputs") as string[] | undefined,
    features: own("features") as string[] | undefined, efforts: efforts && ordered(efforts), defaultEffort: usual !== undefined && (!efforts || efforts.includes(usual)) ? usual : undefined };
}

// What every account that spoke of it agrees on. The smallest window and the levels, inputs and abilities all of them have are safe to count on.
function shared(all: Facts[]): Facts {
  const said = <K extends keyof Facts>(field: K) => all.flatMap(one => one[field] === undefined ? [] : [one[field]!]);
  const both = (field: "efforts" | "inputs" | "features") => { const lists = said(field); return lists.length ? lists[0]!.filter(item => lists.every(list => list.includes(item))) : undefined; };
  const windows = said("window"), maxima = new Set(said("maxWindow")), usual = new Set(said("defaultEffort")), efforts = both("efforts"), [only] = usual;
  return { displayName: said("displayName")[0], description: said("description")[0], window: windows.length ? Math.min(...windows) : undefined,
    maxWindow: maxima.size === 1 ? [...maxima][0] : undefined, inputs: both("inputs"), features: both("features"),
    efforts, defaultEffort: usual.size === 1 && (!efforts || efforts.includes(only!)) ? only : undefined };
}

const read = new WeakMap<ProviderView, Map<string, Known>>();

/// Every model of a maker as its enabled accounts and its driver report it. An account that has yet to say what it runs may still be asked for any.
export function knownOf(maker: ProviderView): Map<string, Known> {
  const kept = read.get(maker);
  if (kept) return kept;
  const cards = new Map(maker.catalog?.map(one => [one.name, one])), usable = maker.accounts.filter(({ enabled }) => enabled);
  const reports = usable.map((account: AccountView) => ({ name: account.name, listed: account.models && new Set(account.models), catalog: new Map(account.catalog?.map(one => [one.name, one])) }));
  const names = new Set([...reports.flatMap(({ listed, catalog }) => [...listed ?? [], ...catalog.keys()]), ...cards.keys()]), found = new Map<string, Known>();
  for (const name of names) {
    const able = reports.filter(({ listed }) => !listed || listed.has(name)), each = able.map(one => [one.name, factsOf(one.catalog.get(name), cards.get(name))] as const);
    const all = each.length ? shared(each.map(([, facts]) => facts)) : factsOf(undefined, cards.get(name)), plain = JSON.stringify(all);
    const apart = each.filter(([, facts]) => JSON.stringify(facts) !== plain);
    found.set(name, { ...all, ...apart.length && { byAccount: Object.fromEntries(apart) }, ...able.length < reports.length && { accounts: able.map(one => one.name) } });
  }
  read.set(maker, found);
  return found;
}

/// A model an entry of a cast can be put on. `why` names what keeps it from running, `resets` says that the entry's account and effort stay behind.
export type Offer = { id: string; provider: string; model: string; known: Known; reportedBy?: string[]; why?: string; resets?: true };
/// A maker of the catalogue. `named` takes a model by its name where not every account has reported what it runs.
export type Maker = { name: string; named: boolean; problem?: ProviderView["problem"] };

/// A project can bind the same account name to a different login. Read its phase, names and capabilities as a unit.
export function providersAt(providers: ProviderView[], lookup: (name: string) => CastVerdict["scopedAccounts"]) {
  return providers.map(maker => {
    const scoped = lookup(maker.provider);
    if (!scoped) return maker;
    return { ...maker, accounts: maker.accounts.map(account => {
      const { name, enabled, site, canConnect, local } = account, here = Object.hasOwn(scoped, name) && scoped[name];
      // An identity, pending sign-in and quota belong only to the login that reported them.
      return here ? { name, enabled, site, canConnect, local, ...here, models: here.catalog?.map(model => model.name), busy: false, usage: [] } : account;
    }) };
  });
}

/// Everything one entry can be put on: what Runtime said of the maker it has, and what the accounts of every other maker report. Runtime judges those once
/// they are chosen.
export function offers(rows: Rows, entry: Cast, verdict?: CastVerdict, source = rows.get("accounts")?.providers ?? []): { models: Offer[]; makers: Maker[] } {
  const providers = verdict?.scopedAccounts ? providersAt(source, name => name === entry.provider ? verdict.scopedAccounts : undefined) : source;
  const all = agents(rows, providers), kept = !!(entry.account || entry.effort);
  const reports = new Map(all.map(one => [one.key, one.reportedBy])), facts = new Map(providers.map(one => [one.provider, knownOf(one)]));
  const names = [...new Set([...providers.map(({ provider }) => provider), ...entry.provider ? [entry.provider] : []])];
  const models = names.flatMap((provider): Offer[] => {
    const own = provider === entry.provider, offer = (model: string, why?: string): Offer => {
      const id = agentName({ provider, model });
      return { id, provider, model, why, known: facts.get(provider)?.get(model) ?? {}, reportedBy: reports.get(id), resets: !own && !!entry.provider && kept || undefined };
    };
    const reported = all.flatMap(agent => agent.provider === provider && agent.model ? offer(agent.model, agent.ready ? undefined : "accounts.noneReady") : []);
    if (!own) return reported;
    const judged = verdict ? verdict.models.map(({ name, unavailable }) => offer(name, name === entry.model ? verdict.problem : unavailable)) : reported;
    return !entry.model || judged.some(({ model }) => model === entry.model) ? judged : [offer(entry.model, verdict?.problem), ...judged];
  });
  const makers = names.map((name): Maker => {
    const found = providers.find(({ provider }) => provider === name), usable = found?.accounts.filter(({ enabled }) => enabled) ?? [];
    return { name, problem: found?.problem, named: name === entry.provider && verdict ? !verdict.discovered : !found?.problem && !(usable.length && usable.every(({ models }) => models)) };
  });
  return { models, makers };
}

/// One quiet, searchable tag for the accounts that actually listed this model on a maker with several accounts.
export const accountTags = (names?: string[]) => names?.length ? [names.join(" · ")] : undefined;

/// The agents that worked in the conversations this window holds, the latest first.
export function recentAgents(rows: Rows, most = 5): string[] {
  const last = new Map<string, string>();
  for (const { kind, at, evidence: { resolved } } of rows.values()) {
    if (kind !== "session" || !resolved?.provider || !resolved.model) continue;
    const key = agentName(resolved), before = last.get(key);
    if (!before || before < at) last.set(key, at);
  }
  return [...last].sort(([, a], [, b]) => a < b ? 1 : a > b ? -1 : 0).slice(0, most).map(([key]) => key);
}
