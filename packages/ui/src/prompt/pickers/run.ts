/* 模型、力度、速度、账号之间的搭配。只算，不决定。 */
import type { AccountOption, EffortOption, ModelFacts, ModelOption, RunChoice, RunReport } from "../types.ts";

/** 在这个账号上它是什么样。没有指定账号时，是各账号都算数的那一份。 */
export function modelOn(model: ModelOption, account: string | null | undefined): ModelOption {
  const own = account == null ? undefined : model.byAccount?.[account];
  if (!own) return model;
  const { description = model.description, context, maxContext, accepts, features, efforts, defaultEffort } = own;
  return { ...model, description, context, maxContext, accepts, features, efforts, defaultEffort, byAccount: undefined };
}

/** 各账号对这一项说得不一样。没有报告的不算不同。 */
export const varies = (model: ModelOption | undefined, fact: keyof ModelFacts) =>
  Object.values(model?.byAccount ?? {}).some(own => own[fact] !== undefined && JSON.stringify(own[fact]) !== JSON.stringify(model![fact]));

/** 能调的几档，照模型自己的次序。undefined 是没有报告，空的是不能调。 */
export const effortsOf = (model: ModelOption | undefined, efforts: readonly EffortOption[]): readonly EffortOption[] | undefined =>
  model?.efforts?.map(id => efforts.find(effort => effort.id === id) ?? { id, name: id });

/** 能用来跑它的账号。模型自己写明了哪些，就只看它写的。 */
export const accountsOf = (model: Pick<ModelOption, "maker" | "accounts">, accounts: readonly AccountOption[]) =>
  accounts.filter(({ id, maker }) => model.accounts ? model.accounts.includes(id) : !maker || !model.maker || maker === model.maker);

/**
 * 换了模型以后，原来的力度可能不支持。往下找最近的一档，下面没有再往上；排不进次序的名字去掉，回到默认。
 * efforts 要按从轻到重排。没有报告有哪几档时照旧，明确不能调时去掉这一项，账号对不上时回到自动。
 * 给了 accounts，别家的账号也算对不上。
 */
export function fitRun(choice: RunChoice, models: readonly ModelOption[], efforts: readonly EffortOption[], accounts: readonly AccountOption[] = []): RunChoice {
  const model = models.find(item => item.id === choice.model);
  if (!model) return choice;
  const { effort, account, ...rest } = choice;
  const owner = accounts.find(item => item.id === account)?.maker, fits = model.accounts ? model.accounts.includes(account ?? "") : !owner || !model.maker || owner === model.maker;
  const kept = account != null && !fits ? null : account;
  const allowed = effortsOf(modelOn(model, kept), efforts);
  let next = effort;
  if (effort !== undefined && allowed && !allowed.some(item => item.id === effort)) {
    // 程序列出的“default”没有深浅，排在末尾也不能转成最深的一档。
    const ranked = allowed.filter(item => item.id !== "default");
    const rank = (id: string) => efforts.findIndex(item => item.id === id), at = effort === "default" ? -1 : rank(effort);
    next = at < 0 ? undefined : (ranked.findLast(({ id }) => rank(id) >= 0 && rank(id) < at) ?? ranked[0])?.id;
  }
  return { ...rest, ...(next === undefined ? {} : { effort: next }), ...(kept === undefined ? {} : { account: kept }) };
}

export type RunField = "model" | "effort" | "account" | "tier";
export interface RunDifference { field: RunField; wanted?: string; ran?: string; differs: boolean }

/** 想要的与实际的逐项对照。没有报告的不算不同，也不算相同。 */
export function compareRun(wanted: RunChoice, ran: RunReport): RunDifference[] {
  const row = (field: RunField, asked: string | null | undefined, got: string | undefined): RunDifference => ({
    field, ...(asked == null ? {} : { wanted: asked }), ...(got === undefined ? {} : { ran: got }), differs: asked != null && got !== undefined && asked !== got,
  });
  return [row("model", wanted.model, ran.model), row("effort", wanted.effort, ran.effort), row("account", wanted.account, ran.account), row("tier", wanted.tier, ran.tier)];
}
