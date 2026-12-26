// 换人、换型号、换地方时带什么过去，各占多少。
export type CarryWay = "whole" | "brief" | "leave";

export interface CarryItem {
  id: string;
  kind: "talk" | "file" | "decision" | "output" | "memory" | "rule";
  label: string;
  description?: string;
  /** 原样带过去占多少字元。量不出就不写。 */
  size?: number;
  /** 压成摘要后占多少。不写就不能压。 */
  brief?: number;
  /** 必须原样带上，不能选。 */
  fixed?: boolean;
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
