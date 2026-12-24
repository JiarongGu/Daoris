type Edges = { top: number; bottom: number; left: number; right: number };
type Size = { width: number; height: number };
export type Side = "bottom" | "top";
export type Align = "start" | "end";

const gap = 4, margin = 8;

/// Where a panel stands beside the control that opened it: on the side asked for when it fits there, otherwise on the side with more room, slid in
/// from the window's edge, and never taller than the room it was given.
export function placed(anchor: Edges, panel: Size, view: Size, side: Side, align: Align) {
  const room = { top: anchor.top - gap - margin, bottom: view.height - anchor.bottom - gap - margin };
  const other = side === "top" ? "bottom" : "top";
  const at = panel.height <= room[side] || room[side] >= room[other] ? side : other;
  const height = Math.min(panel.height, Math.max(0, room[at]));
  const left = align === "start" ? anchor.left : anchor.right - panel.width;
  return {
    top: at === "bottom" ? anchor.bottom + gap : anchor.top - gap - height,
    left: Math.max(margin, Math.min(left, view.width - margin - panel.width)),
    room: Math.max(0, room[at]),
  };
}
