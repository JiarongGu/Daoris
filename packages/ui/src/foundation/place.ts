export type Side = "top" | "bottom" | "left" | "right";
export type Align = "start" | "center" | "end";

export interface Box { left: number; top: number; width: number; height: number }
export interface PlaceOptions {
  side?: Side | undefined;
  align?: Align | undefined;
  /** 与锚点之间的距离。 */
  gap?: number | undefined;
  /** 离窗口边缘至少这么远。 */
  margin?: number | undefined;
  /** 地方再小也给它这么高，里面自己滚。 */
  least?: number | undefined;
}
export interface Placement {
  left: number;
  top: number;
  side: Side;
  /** 这一侧最多能有多高。比它还高的内容限到这个高度，位置已经按限过的算。 */
  room: number;
}

const opposite: Record<Side, Side> = { top: "bottom", bottom: "top", left: "right", right: "left" };

/**
 * 浮层放在哪里。放不下就翻到对面，两边都放不下选宽裕的一边，最后沿另一轴推回窗口内。
 * 只做计算，不碰页面，提示、菜单、气泡都可以用。
 */
export function place(anchor: Box, size: { width: number; height: number }, view: { width: number; height: number }, options: PlaceOptions = {}): Placement {
  const { side = "bottom", align = "center", gap = 6, margin = 8, least = 96 } = options;
  const room: Record<Side, number> = {
    top: anchor.top - gap - margin,
    bottom: view.height - (anchor.top + anchor.height) - gap - margin,
    left: anchor.left - gap - margin,
    right: view.width - (anchor.left + anchor.width) - gap - margin,
  };
  const vertical = side === "top" || side === "bottom";
  const need = vertical ? size.height : size.width;
  const other = opposite[side];
  const chosen = room[side] >= need || room[side] >= room[other] ? side : other;

  const along = (start: number, extent: number, own: number) =>
    align === "start" ? start : align === "end" ? start + extent - own : start + (extent - own) / 2;
  const keep = (at: number, own: number, limit: number) => Math.max(margin, Math.min(at, limit - own - margin));

  const tallest = Math.max(vertical ? room[chosen] : view.height - margin * 2, least);
  const height = Math.min(size.height, tallest);

  const left = vertical
    ? keep(along(anchor.left, anchor.width, size.width), size.width, view.width)
    : keep(chosen === "left" ? anchor.left - gap - size.width : anchor.left + anchor.width + gap, size.width, view.width);
  const beside = chosen === "top" ? anchor.top - gap - height : anchor.top + anchor.height + gap;
  // 两边都没有起码的高度时宁可盖住锚点，也不伸到窗口外面。
  const top = vertical ? room[chosen] < least ? keep(beside, height, view.height) : beside
    : keep(along(anchor.top, anchor.height, height), height, view.height);
  return { left: Math.round(left), top: Math.round(top), side: chosen, room: Math.floor(tallest) };
}
