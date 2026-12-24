import type { Tone } from "../../foundation/utils.ts";

/** 1 到 8 取共用的分类色；也可以直接给一个 CSS 颜色。 */
export type DataColor = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | "muted" | (string & {});

/* 相邻两类要一眼分开，所以不按色相顺序取。 */
const order = [1, 5, 2, 4, 7, 3, 6, 8] as const;

export function colorOf(color: DataColor | undefined, index = 0): string {
  if (color === undefined) return `var(--du-hue-${order[index % order.length]})`;
  if (color === "muted") return "var(--du-line-strong)";
  return typeof color === "number" ? `var(--du-hue-${color})` : color;
}

export function toneColor(tone: Tone | undefined): string {
  return tone === undefined || tone === "neutral" ? "var(--du-subtle)" : `var(--du-${tone})`;
}

/** 由浅到深的单色阶。share 为 0 到 1，返回能直接用的颜色。 */
export function shade(share: number, color = "var(--du-accent)"): string {
  const amount = Math.round(12 + Math.min(1, Math.max(0, share)) * 88);
  return `color-mix(in oklab, ${color} ${amount}%, var(--du-surface))`;
}
