import { useLayoutEffect, type RefObject } from "react";
import { followAnchor } from "../../foundation/layers.ts";
import { clamp, useEvent } from "./react";

export type Side = "top" | "right" | "bottom" | "left";
export type Align = "start" | "center" | "end";
export interface Box { x: number; y: number; width: number; height: number }
export interface PlaceOptions { side?: Side; align?: Align; gap?: number; offset?: number; padding?: number }
export interface Placed { x: number; y: number; side: Side; width: number; height: number; tip: number }

const across: Record<Side, Side> = { top: "bottom", bottom: "top", left: "right", right: "left" };

/**
 * Where a panel goes beside its anchor. It turns to the other side only when that side has more room, slides along the edge to stay in
 * sight, and says how much room is left so the panel can scroll inside itself. `tip` is the anchor's middle along the panel's edge.
 */
export function place(anchor: Box, panel: { width: number; height: number }, bounds: Box,
  { side = "bottom", align = "start", gap = 6, offset = 0, padding = 8 }: PlaceOptions = {}): Placed {
  const right = bounds.x + bounds.width, bottom = bounds.y + bounds.height;
  const room: Record<Side, number> = {
    top: anchor.y - bounds.y - gap - padding,
    bottom: bottom - anchor.y - anchor.height - gap - padding,
    left: anchor.x - bounds.x - gap - padding,
    right: right - anchor.x - anchor.width - gap - padding,
  };
  const upright = side === "top" || side === "bottom", need = upright ? panel.height : panel.width;
  const used = need > room[side] && room[across[side]] > room[side] ? across[side] : side;
  const width = Math.max(upright ? bounds.width - padding * 2 : Math.max(room[used], bounds.width * .5), 0);
  const height = Math.max(upright ? Math.max(room[used], 96) : bounds.height - padding * 2, 0);
  const w = Math.min(panel.width, width), h = Math.min(panel.height, height);
  const along = (start: number, length: number, size: number) =>
    align === "start" ? start + offset : align === "end" ? start + length - size - offset : start + (length - size) / 2 + offset;
  const x = clamp(upright ? along(anchor.x, anchor.width, w) : used === "right" ? anchor.x + anchor.width + gap : anchor.x - gap - w,
    bounds.x + padding, right - padding - w);
  const y = clamp(upright ? used === "bottom" ? anchor.y + anchor.height + gap : anchor.y - gap - h : along(anchor.y, anchor.height, h),
    bounds.y + padding, bottom - padding - h);
  const middle = upright ? anchor.x + anchor.width / 2 - x : anchor.y + anchor.height / 2 - y;
  return { x, y, side: used, width, height, tip: clamp(middle, 14, (upright ? w : h) - 14) };
}

export type Anchor = Element | Box | null;
const boxOf = (anchor: Element | Box): Box => anchor instanceof Element ? anchor.getBoundingClientRect() : anchor;

/**
 * Keeps an open panel beside its anchor while either moves, scrolls or grows. It writes to the element itself: following a scroll must not
 * draw the page again.
 */
export function usePosition({ open, anchor, panel, matchWidth, ...options }:
  PlaceOptions & { open: boolean; anchor: () => Anchor; panel: RefObject<HTMLElement | null>; matchWidth?: boolean }) {
  const settle = useEvent(() => {
    const own = panel.current, from = anchor();
    if (!own || !from) return;
    const at = boxOf(from), bounds: Box = { x: 0, y: 0, width: innerWidth, height: innerHeight };
    if (matchWidth) own.style.minWidth = at.width + "px";
    // Its natural height is read from what scrolls inside, never by letting it grow: that would lose the reader's place.
    const inner = own.querySelector<HTMLElement>("[data-du-nav-scroll]") ?? own;
    const placed = place(at, { width: own.offsetWidth, height: own.offsetHeight + inner.scrollHeight - inner.clientHeight }, bounds, options);
    own.style.setProperty("--du-nav-room", Math.floor(placed.height) + "px");
    own.style.setProperty("--du-nav-tip", Math.round(placed.tip) + "px");
    own.style.left = Math.round(placed.x) + "px";
    own.style.top = Math.round(placed.y) + "px";
    own.dataset.side = placed.side;
    // An anchor scrolled out of the window leaves nothing to point at.
    const gone = at.y + at.height < 0 || at.y > bounds.height || at.x + at.width < 0 || at.x > bounds.width;
    own.toggleAttribute("data-detached", gone && from instanceof Element);
  });
  useLayoutEffect(() => {
    const own = panel.current;
    if (!open || !own) return;
    settle();
    const from = anchor();
    return followAnchor(own, from instanceof Element ? from : null, settle);
    // `anchor` is read afresh by `settle`.
  }, [open, panel, settle]);
  return settle;
}

/** Whether the pointer is on its way from where it left to the panel: inside the wedge between that point and the panel's near edge. */
export function heading(from: { x: number; y: number }, now: { x: number; y: number }, panel: Box): boolean {
  const near = panel.x >= from.x ? panel.x : panel.x + panel.width;
  if (Math.abs(near - from.x) < 1) return false;
  const part = (now.x - from.x) / (near - from.x);
  if (part < 0 || part > 1.05) return false;
  const slack = 6, top = from.y + (panel.y - from.y) * part - slack, bottom = from.y + (panel.y + panel.height - from.y) * part + slack;
  return now.y >= top && now.y <= bottom;
}
