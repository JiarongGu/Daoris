import { useCallback, useEffect, useRef, useState } from "react";
import { toTime, type Moment } from "../../foundation/format.ts";
import { useLatestRef } from "../../foundation/hooks.ts";
import { newId } from "../../foundation/utils.ts";
import { isWatched, layersOf, phaseOf, pluginsOf, standsOf } from "./model.ts";
import type { PluginEntry, ServiceChange, ServiceStand } from "./types.ts";

type Draft = ServiceChange extends infer Change ? Change extends ServiceChange ? Omit<Change, "id" | "at"> : never : never;

/** 本次启动以来的件数只会增加。变小就说明换了一次启动，前后的数不能相减。 */
function startedAgain(before: readonly PluginEntry[], after: readonly PluginEntry[]): boolean {
  const known = new Map(before.flatMap((entry) => layersOf(entry).flatMap(([layer, item]) =>
    standsOf(item).map(([stand, { had }]): [string, number] => [JSON.stringify([entry.name, layer, stand]), had]))));
  return after.some((entry) => layersOf(entry).some(([layer, item]) =>
    standsOf(item).some(([stand, { had }]) => had < (known.get(JSON.stringify([entry.name, layer, stand])) ?? 0))));
}

/**
 * 两份读数差在哪里。只说得出前后各是什么样：两次之间来了又走的看不见，手上的一件少了，也不知道是办完、拒绝还是退回。
 * 有一边没有读数时，那一层不作比较。
 */
export function compareServices(before: readonly PluginEntry[], after: readonly PluginEntry[], at: Moment): ServiceChange[] {
  const changes: ServiceChange[] = [];
  const add = (change: Draft) => { changes.push({ ...change, id: newId("change"), at } as ServiceChange); };
  const past = new Map(pluginsOf(before).map((plugin) => [plugin.name, plugin])), present = pluginsOf(after);
  const watchedBefore = isWatched(before), watchedNow = isWatched(after), again = startedAgain(before, after);
  if (watchedBefore && watchedNow === false) add({ what: "unwatched" });
  if (watchedBefore === false && watchedNow) add({ what: "watched" });
  if (again) add({ what: "recounted" });

  for (const plugin of present) {
    const old = past.get(plugin.name), to = phaseOf(plugin);
    past.delete(plugin.name);
    if (!old) { add({ what: "listed", target: { plugin: plugin.name }, phase: to }); continue; }
    const from = phaseOf(old);
    if (from !== to) add({ what: "phase", target: { plugin: plugin.name }, from, to, text: plugin.now?.problem });
    const layers = new Map(layersOf(old.now));
    for (const [layer, item] of layersOf(plugin.now)) {
      const target = { plugin: plugin.name, layer }, prior = layers.get(layer);
      if (!prior) continue;
      if (item.says && item.says !== prior.says) add({ what: "said", target, text: item.says });
      if (!item.now || !prior.now) continue;
      if (item.now.attached !== prior.now.attached) add({ what: item.now.attached ? "attached" : "detached", target });
      if (!again && (item.now.turns ?? 0) !== (prior.now.turns ?? 0)) add({ what: "turns", target, from: prior.now.turns ?? 0, to: item.now.turns ?? 0 });
      const places = new Map<string, ServiceStand>(standsOf(prior));
      for (const [stand, { does, kinds, had, inHand, waiting }] of standsOf(item)) {
        const was = places.get(stand), spot = { ...target, stand };
        places.delete(stand);
        if (!was) add({ what: "stood", target: spot, does, kinds });
        else if (!again && (had !== was.had || inHand !== was.inHand || waiting !== was.waiting)) {
          add({ what: "moved", target: spot, does, kinds, had: had - was.had, inHand: [was.inHand, inHand], waiting: [was.waiting, waiting], looks: 1 });
        }
      }
      // 连接没有了，它站的地方自然都空了，不用一处处再说。
      if (item.now.attached) for (const [stand, { does, kinds }] of places) add({ what: "left", target: { ...target, stand }, does, kinds });
    }
  }
  for (const plugin of past.keys()) add({ what: "unlisted", target: { plugin } });
  return changes;
}

/** 新的在前，同一刻的也按后来的在前。连着几次件数变化，同一处合成一条，长时间开着也看得清。 */
export function arrangeChanges(changes: readonly ServiceChange[]): ServiceChange[] {
  const lines: ServiceChange[] = [], run = new Map<string, Extract<ServiceChange, { what: "moved" }>>();
  const settle = () => { lines.push(...run.values()); run.clear(); };
  for (const change of [...changes].sort((a, b) => toTime(a.at) - toTime(b.at))) {
    if (change.what !== "moved") { settle(); lines.push(change); continue; }
    const key = JSON.stringify(change.target), first = run.get(key);
    // 合进来就排到最后，时间写的是最近一次。
    run.delete(key);
    run.set(key, first ? { ...change, id: first.id, had: first.had + change.had, inHand: [first.inHand[0], change.inHand[1]], waiting: [first.waiting[0], change.waiting[1]], looks: first.looks + change.looks } : change);
  }
  settle();
  return lines.reverse();
}

export interface ServiceLog {
  changes: readonly ServiceChange[];
  /** 从哪一刻的读数开始比。 */
  since: Moment;
  baseline: readonly PluginEntry[];
  /** 以现在这一份为起点重新比，已经看到的变化留着。 */
  mark: () => void;
}

export interface ServiceLogOptions {
  /** 这一份读数的时刻。不给就用收到它的时刻。 */
  at?: Moment;
  /** 最多留多少条，默认 300。 */
  limit?: number;
}

/** 把陆续到来的读数前后比较，攒成变化。只在内存里，组件卸下就没有了。 */
export function useServiceLog(plugins: readonly PluginEntry[], { at, limit = 300 }: ServiceLogOptions = {}): ServiceLog {
  const last = useRef(plugins), time = useLatestRef(at);
  const [changes, setChanges] = useState<readonly ServiceChange[]>([]);
  const [start, setStart] = useState(() => ({ since: at ?? Date.now(), baseline: plugins }));
  useEffect(() => {
    if (last.current === plugins) return;
    const now = time.current ?? Date.now(), found = compareServices(last.current, plugins, now);
    last.current = plugins;
    if (!found.length) return;
    setChanges((old) => [...old, ...found].slice(-limit));
    // 换了一次启动，或刚有读数，此前的数都不能当起点。
    if (found.some(({ what }) => what === "recounted" || what === "watched")) setStart({ since: now, baseline: plugins });
  }, [plugins, limit, time]);
  const mark = useCallback(() => setStart({ since: time.current ?? Date.now(), baseline: last.current }), [time]);
  return { changes, ...start, mark };
}

/** 从起点到现在多拿到几件。比不出来就没有。 */
export function gained(baseline: readonly PluginEntry[] | undefined, plugin: string, layer: string, stand: string, had: number): number | undefined {
  const entry = baseline && pluginsOf(baseline).find((item) => item.name === plugin)?.now;
  const before = standsOf(layersOf(entry).find(([key]) => key === layer)?.[1]).find(([key]) => key === stand)?.[1].had;
  return before === undefined || had < before ? undefined : had - before;
}
