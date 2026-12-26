// 换人、换型号、换地方时带什么过去。装不下时先把次要的压成摘要，再不行才留下。
export type CarryWay = "whole" | "brief" | "leave";

export interface CarryItem {
  id: string;
  kind: "talk" | "file" | "decision" | "output" | "memory" | "rule";
  label: string;
  detail?: string;
  /** 原样带过去占多少字元。量不出就不写。 */
  size?: number;
  /** 压成摘要后占多少。不写就不能压。 */
  brief?: number;
  /** 必须原样带上，不能选。 */
  fixed?: boolean;
  /** 越大越要紧，装不下时最后才动它。默认 1。 */
  weight?: number;
}

export type CarryPlan = Readonly<Record<string, CarryWay>>;

export const wayOf = (item: CarryItem, plan: CarryPlan): CarryWay => {
  const way = item.fixed ? "whole" : plan[item.id] ?? "whole";
  return way === "brief" && item.brief === undefined ? "whole" : way;
};

export const sizeOf = (item: CarryItem, plan: CarryPlan): number => {
  const way = wayOf(item, plan);
  return way === "leave" ? 0 : way === "brief" ? item.brief! : item.size ?? 0;
};

export const carried = (items: readonly CarryItem[], plan: CarryPlan): number => items.reduce((sum, item) => sum + sizeOf(item, plan), 0);

/** 对方装得下多少：窗口减去它开工要留的余地。 */
export const roomOf = (target: { window?: number; reserve?: number }): number | undefined => target.window === undefined ? undefined : Math.max(0, target.window - (target.reserve ?? Math.round(target.window * 0.2)));

/**
 * 给一个装得下的带法。先都原样带，再从最不要紧、最占地方的开始压，最后才留下。
 * 连必须带的都装不下时，返回的带法仍然超出，由界面说明这个去处不合适。
 */
export function fitCarry(items: readonly CarryItem[], room: number): Record<string, CarryWay> {
  const plan: Record<string, CarryWay> = Object.fromEntries(items.map((item) => [item.id, "whole" as const]));
  const order = items.filter((item) => !item.fixed).sort((a, b) => (a.weight ?? 1) - (b.weight ?? 1) || (b.size ?? 0) - (a.size ?? 0));
  let total = carried(items, plan);
  for (const item of order) {
    if (total <= room) return plan;
    if (item.brief === undefined || item.brief >= (item.size ?? 0)) continue;
    plan[item.id] = "brief";
    total -= item.size! - item.brief;
  }
  for (const item of order) {
    if (total <= room) return plan;
    total -= sizeOf(item, plan);
    plan[item.id] = "leave";
  }
  return plan;
}
