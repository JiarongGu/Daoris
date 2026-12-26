import { toTime, type Moment } from "../../foundation/format.ts";
import { layersOf, pluginsOf, standsOf } from "./model.ts";
import type { PluginEntry, ServiceChange } from "./types.ts";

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

/** 宿主比出来的变化。 */
export interface ServiceLog {
  changes: readonly ServiceChange[];
  /** 从哪一刻的读数开始比。 */
  since: Moment;
  baseline: readonly PluginEntry[];
  /** 以现在这一份为起点重新比，已经看到的变化留着。 */
  mark: () => void;
}

/** 从起点到现在多拿到几件。比不出来就没有。 */
export function gained(baseline: readonly PluginEntry[] | undefined, plugin: string, layer: string, stand: string, had: number): number | undefined {
  const entry = baseline && pluginsOf(baseline).find((item) => item.name === plugin)?.now;
  const before = standsOf(layersOf(entry).find(([key]) => key === layer)?.[1]).find(([key]) => key === stand)?.[1].had;
  return before === undefined || had < before ? undefined : had - before;
}
