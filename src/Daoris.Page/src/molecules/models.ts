import { useEffect, useMemo } from "react";
import { modelOn, type AccountOption, type AccountState, type EffortOption, type ModelFacts, type ModelMaker, type ModelOption, type RunChoice } from "@daoris/ui/prompt";
import type { AccountPhase, AccountView, Cast, CastVerdict, ProviderView, Row } from "../gen/views.ts";
import { agentName } from "../core/branches.ts";
import { readAccounts, sameModel } from "../core/choosing.ts";
import { accountTags, knownOf, levelsOf, offers, providersAt, recentAgents, type Facts, type Known } from "../core/models.ts";
import { groundOf } from "../core/handing.ts";
import { targetOf } from "../core/roles.ts";
import { useQuery } from "../core/query.ts";
import type { Rows, Store } from "../core/store.ts";
import { lang, say, ui } from "../core/translate.ts";
import { limitsOf } from "./account.tsx";

/// What the catalogue of models draws, wherever it opens: for the agents of a role and for a new direction of a conversation (note 191).

const kinds = ["image", "audio", "video", "file"] as const;
const capabilities = new Map<string, Parameters<typeof ui>[0]>([
  ["fast", "model.feature.fast"], ["adaptiveThinking", "model.feature.adaptive"], ["thinkingOff", "model.feature.optional"],
  ["web-search", "model.feature.search"],
]);
function capability(name: string) {
  const label = capabilities.get(name);
  return label ? ui(label) : name;
}
const facts = ({ description, window, maxWindow, inputs, features, efforts, defaultEffort }: Facts): ModelFacts =>
  ({ detail: description, context: window, maxContext: maxWindow, accepts: inputs && kinds.filter(kind => inputs.includes(kind)), features: features?.map(capability), efforts, defaultEffort });

/// An account keeps its maker in its id, since two makers can each have one of the same name.
export const accountId = (provider: string, name: string) => provider + "/" + name;
const phases: Record<AccountPhase, AccountState> = { unchecked: "unchecked", signedOut: "signed-out", signingIn: "signing-in", signedIn: "ready", expired: "expired", limited: "limited", noSignIn: "ready" };
const accountOf = (provider: string, account: AccountView): AccountOption => ({
  id: accountId(provider, account.name), name: account.name, maker: provider, state: account.busy && account.prompt ? "signing-in" : phases[account.phase], note: account.problem && say(account.problem),
  windows: limitsOf(account).map(({ id, label, used, value, resetsAt, readAt }) => ({ id, label, used, value, resets: resetsAt, readAt })),
});

const factsIn = (provider: string, { byAccount, accounts, ...all }: Known): Partial<ModelOption> => ({ ...facts(all),
  byAccount: byAccount && Object.fromEntries(Object.entries(byAccount).map(([name, own]) => [accountId(provider, name), facts(own)])), accounts: accounts?.map(name => accountId(provider, name)) });

export type Choices = { models: ModelOption[]; makers: ModelMaker[]; efforts: EffortOption[]; accounts: AccountOption[]; recent: string[] };

/// Everything one entry can be put on. `held` is the account the entry is held to where that is chosen beside the catalogue: its own maker's models are then what
/// that account says of them. Without it the accounts are chosen in the catalogue, for each maker that has several.
export function choicesOf(rows: Rows, entry: Cast, verdict?: CastVerdict, held?: { account?: string }, providers = rows.get("accounts")?.providers ?? []): Choices {
  const { models, makers } = offers(rows, entry, verdict, providers);
  const factsOn = (provider: string, known: Known): Partial<ModelOption> => {
    const { byAccount, accounts: _, ...all } = known;
    if (held?.account && provider === entry.provider) return facts(byAccount?.[held.account] ?? all);
    return { ...factsIn(provider, known), ...held && { accounts: undefined } };
  };
  return {
    models: models.map(({ id, provider, model, known, why, resets, reportedBy }): ModelOption => ({
      id, name: known.displayName || model, code: model, maker: provider, tags: accountTags(reportedBy), unavailable: why && say({ key: why }), caution: resets && ui("roles.elsewhere", { provider }), ...factsOn(provider, known) })),
    makers: makers.map(({ name, named, problem }) => ({ name, named, note: problem && say(problem) })),
    efforts: levelsOf(models.map(({ known }) => known)).map(id => ({ id, name: id })), recent: recentAgents(rows),
    accounts: held ? [] : providers.flatMap(({ provider, accounts }) => {
      const usable = accounts.filter(({ enabled }) => enabled);
      return usable.length > 1 ? usable.map(account => accountOf(provider, account)) : [];
    }),
  };
}

/// The model an entry is on, as the catalogue has it.
export const modelOf = ({ models }: Choices, entry: Cast) => entry.model ? models.find(({ id }) => id === agentName(entry)) : undefined;

/// The catalogue for a conversation that is under way. What it works on stands first where no account lists it: a program that names no model is still the one at
/// work. `cast` turns a choice made in it back into what the host takes. `also` are others to be found in it, such as one that waits.
export function catalogueOf(rows: Rows, now: Cast, also?: Cast, providers?: ProviderView[]) {
  // Keep the current maker in reach on narrow screens. Drivers with no choices yet stay searchable after the live ones.
  const rank = (maker: ProviderView) => maker.provider === now.provider ? 0 : maker.accounts.some(a => a.enabled) ? 1 : 2;
  const ordered = (providers ?? rows.get("accounts")?.providers ?? []).toSorted((a, b) => rank(a) - rank(b));
  const listed = choicesOf(rows, now, undefined, undefined, ordered), models = [...listed.models];
  for (const one of [also, now]) {
    const id = agentName(one ?? {});
    if (one && id && !models.some(model => model.id === id)) models.unshift({ id, name: id, code: one.model, maker: one.provider });
  }
  const accounts = [now, ...also ? [also] : []];
  const choiceOf = ({ provider, model, effort, account }: Cast): RunChoice => ({ model: agentName({ provider, model }), effort, account: provider && account ? accountId(provider, account) : null });
  // An account that was turned off since is in no list, and is held to until another is picked.
  const named = (id?: string | null) => id == null ? undefined : listed.accounts.find(one => one.id === id)?.name ?? accounts.find(one => choiceOf(one).account === id)?.account;
  return { ...listed, models, value: choiceOf(now), choiceOf,
    cast({ model: id, effort, account }: RunChoice, written?: Pick<Cast, "provider" | "model">): Cast {
      const own = models.find(one => one.id === id);
      return { provider: written ? written.provider : own?.maker, model: written ? written.model : own?.code, effort, account: named(account) };
    } };
}

/// A maker on the far side of a switch can use a different login here too. Ask once for the makers together, in the role and place of the conversation.
/// Only take the accounts that differ. The machine's row keeps supplying all others as their readings arrive.
export function useProviders(store: Store, session: Row, open = true) {
  const { rows, status } = store.read(), accounts = rows.get("accounts"), providers = accounts?.providers;
  const { scope, workspace } = targetOf(groundOf(session)), role = session.evidence.request?.role;
  const version = open && status?.ready ? accounts?.version : undefined;
  const scoped = useQuery(() => {
    const [cast, ...next] = providers?.filter(p => p.accounts.length).map(({ provider }) => ({ provider })) ?? [];
    if (!cast || version === undefined) return;
    const asked = [cast, ...next];
    return store.editor.casting(version, scope, workspace, { role, cast, next }).then(answer =>
      new Map(asked.map(({ provider }, i) => [provider, answer?.[i]?.scopedAccounts])));
  }, [scope, workspace, role, status?.stream, open, rows.get("settings")?.version], { revalidate: version });
  return useMemo(() => providers && scoped ? providersAt(providers, name => scoped.get(name)) : providers, [providers, scoped]);
}

/// The same for a part of the page, made again only when the accounts, the choice or what was used last change. Whoever draws it needs the accounts read.
export function useCatalogue(store: Store, row: Row, now: Cast, also?: Cast) {
  const { rows, status } = store.read(), providers = useProviders(store, row), recent = store.glean("agents/recent", ({ rows }) => recentAgents(rows)).join("\n");
  useEffect(() => void readAccounts(store), [store, status?.stream]);
  const { provider, model, effort, account } = now;
  return useMemo(() => catalogueOf(rows, now, also, providers), [rows, providers, recent, lang, provider, model, effort, account, also]);
}

/// What is known of one model, without making the whole list: enough to tell its name and the efforts it can be put on.
export function optionOf(rows: Rows, { provider = "", model, account }: Cast, providers = rows.get("accounts")?.providers): ModelOption {
  const maker = providers?.find(one => one.provider === provider), known = maker && model ? knownOf(maker).get(model) ?? {} : {};
  return modelOn({ id: agentName({ provider, model }), name: known.displayName || model || provider, maker: provider, ...factsIn(provider, known) }, account && accountId(provider, account));
}

/// A pick in a few words: the model, then the effort and the account where the person chose them. Beside the same model, the default effort is named as well.
export const pickName = (rows: Rows, cast: Cast, beside: Cast) => [optionOf(rows, cast).name, cast.effort ?? (sameModel(cast, beside) && ui("effort.usual")), cast.account].filter(Boolean).join(" · ");
