// Where something that opens beside a control stands. It lives in the browser's top layer, so no scroll area cuts it off, and it keeps the theme of the place it was written in.
import { useLayoutEffect, useRef, type RefObject } from "react";
import { followAnchor, viewSize } from "../../foundation/layers.ts";
import { place, type Align, type Box } from "../../foundation/place.ts";
import { useLatest } from "./hooks";

export type { Align, Box };
export type Side = "top" | "bottom";
export interface Placing { side?: Side; align?: Align; gap?: number }

/** Give the ref to an element with `popover="manual"` that is drawn only while it is open. */
export function useFloating<T extends HTMLElement>(anchor: () => Box | undefined, placing: Placing = {}): RefObject<T | null> {
  const ref = useRef<T>(null), latest = useLatest({ anchor, placing });
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node) return;
    if (typeof node.showPopover === "function" && !node.matches(":popover-open")) node.showPopover();
    const put = () => {
      const box = latest.current.anchor();
      if (!box) return;
      const { left, top, side, room } = place(box, { width: node.offsetWidth, height: node.offsetHeight }, viewSize(), { align: "start", least: 120, ...latest.current.placing });
      node.style.left = `${left}px`;
      node.style.top = `${top}px`;
      node.style.setProperty("--du-conversation-room", `${room}px`);
      node.dataset.side = side;
    };
    put();
    return followAnchor(node, null, put);
  }, [latest]);
  return ref;
}
