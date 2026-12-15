import type { PointerEventHandler } from "react";
import "./resize-handle.css";

/// The native window and split panes can both start a resize at an edge.
export function ResizeHandle({ edge, onPointerDown }: {
  edge: "top" | "bottom" | "left" | "right";
  onPointerDown: PointerEventHandler<HTMLElement>;
}) {
  return <div aria-hidden="true" data-resize={edge} onPointerDown={onPointerDown} />;
}
