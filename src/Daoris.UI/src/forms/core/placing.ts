import { place as settle, type Align, type Box, type Side } from "../../foundation/place.ts";

export type { Box };
/** 一个词写清楚在哪一边、怎么对齐。 */
export type Placement = "bottom-start" | "bottom-end" | "bottom" | "top-start" | "top-end" | "top";

export interface Placed {
  left: number;
  top: number;
  /** 浮层最多能有多高 */
  room: number;
  side: "top" | "bottom";
}

export function place(
  anchor: Box,
  content: { width: number; height: number },
  view: { width: number; height: number },
  placement: Placement = "bottom-start",
  gap = 6,
  edge = 8,
): Placed {
  const [side, align = "center"] = placement.split("-") as [Side, Align?];
  const spot = settle(anchor, content, view, { side, align, gap, margin: edge, least: 80 });
  return { ...spot, side: spot.side === "top" ? "top" : "bottom" };
}
