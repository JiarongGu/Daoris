// What an agent runs on: which model, how hard it thinks, what it may do, and how full the model is.
import { useMemo } from "react";
import type { Filling, Item } from "@daoris/refs/orca";
import type { ContextUsage } from "@daoris/ui/context";
import type { EffortOption, ModelMaker, ModelOption } from "@daoris/ui/prompt";
import { makerName, type Role } from "./people.ts";
import { useStore, type Choice, type Run } from "./store.ts";
import type { Say } from "./words.ts";

/** What is known of it. What is missing nobody has said yet. */
export interface Runs { maker: string; model?: string | undefined; effort?: string | undefined; permissions?: string | undefined }

/** As the person chose it for this conversation, or as its role says, or as its maker does by itself. */
export function runsOf(role: Pick<Role, "maker" | "model" | "permissions"> | undefined, choice: Choice | undefined, run?: Run): Runs {
  const maker = choice?.maker ?? role?.maker ?? "claude", as = role?.maker === maker ? role : undefined;
  return { maker, model: choice?.model ?? as?.model ?? run?.model, effort: choice?.effort ?? run?.effort, permissions: (choice?.permissions ?? as?.permissions ?? run?.permission) as string | undefined };
}

/** Models are told apart across makers. */
export const modelKey = (maker: string, model: string) => `${maker}/${model}`;
export const fromKey = (key: string) => { const at = key.indexOf("/"); return { maker: key.slice(0, at), model: key.slice(at + 1) }; };

/** Every model there is to choose from, of the makers that are signed in and of those already at work. */
export function useModels(own: readonly string[], say: Say) {
  const makers = useStore(state => state.makers), accounts = useStore(state => state.accounts), models = useStore(state => state.models), key = own.join();
  const offered = useMemo(() => [...new Set([...key.split(",").filter(Boolean), ...accounts.filter(({ accounts }) => accounts.some(({ needsSignIn }) => !needsSignIn)).map(({ agent }) => agent)])], [key, accounts]);
  return useMemo(() => {
    const efforts = new Map<string, EffortOption>();
    for (const agent of offered) for (const model of models[agent] ?? []) for (const { id, label, description } of model.efforts ?? []) efforts.set(id, { id, name: say.run.efforts[id] ?? label, description });
    return {
      offered, efforts: [...efforts.values()],
      models: offered.flatMap(agent => (models[agent] ?? []).map(({ id, label, description, efforts, defaultEffort }): ModelOption => ({ id: modelKey(agent, id), code: id, name: label, maker: makerName(makers, agent), description, efforts: efforts?.map(({ id }) => id), defaultEffort }))),
      makers: offered.map((agent): ModelMaker => ({ name: makerName(makers, agent), note: models[agent] ? undefined : say.run.reading })),
      /** What a maker takes where nobody names one. */
      usual: (agent: string) => models[agent]?.find(({ isDefault }) => isDefault)?.id,
      reading: (agent: string) => !models[agent],
    };
  }, [offered, models, makers, say]);
}

/** As the newest turn that was told of it says, or as it was when the conversation was opened. */
export function fillingOf(rows: readonly Item[] | undefined, run: Run | undefined, say: Say): ContextUsage | undefined {
  const told = rows?.flatMap(({ body, agentId }) => body.kind === "turn" && !agentId && body.contextUsage ? body.contextUsage : []) ?? [];
  const used = told.findLast(({ used }) => used)?.used ?? run?.filling?.used, window = told.findLast(({ window }) => window)?.window ?? run?.filling?.window;
  return usageOf(used, window?.tokens, say);
}

function usageOf(used: Filling["used"], limit: number | undefined, say: Say): ContextUsage | undefined {
  if (used?.kind === "estimate") { const { inputTokens, cacheCreationInputTokens, cacheReadInputTokens } = used.usage; return { shares: [], total: inputTokens + cacheCreationInputTokens + cacheReadInputTokens, limit, measured: "provider" }; }
  if (used?.kind !== "report") return undefined;
  const part = ({ id, name, tokens }: (typeof used.categories)[number]) => ({ id: id ?? name, label: say.run.parts[name.toLowerCase()] ?? name, tokens });
  // Claude counts what is free, and what it keeps free, among the rest.
  const free = /^free space$/i, held = /^autocompact buffer$/i, taken = used.categories.filter(({ name, tokens }) => tokens > 0 && !free.test(name) && !held.test(name));
  return { shares: taken.filter(({ deferred }) => !deferred).map(part), deferred: taken.filter(({ deferred }) => deferred).map(part), total: used.usedTokens, limit: used.windowTokens, reserved: used.categories.find(({ name }) => held.test(name))?.tokens, compactAt: used.autoCompactAtTokens, measured: "provider", split: "provider" };
}
