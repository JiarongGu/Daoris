import type { ReactNode } from "react";
import "./scrim.css";

/// The veil over the window that a floating box stands on: a press on the veil itself (not on the box) is `onClose`.
export function Scrim({ onClose, children }: { onClose: () => void; children: ReactNode }) {
  return <div className="scrim" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose(); }}>{children}</div>;
}
