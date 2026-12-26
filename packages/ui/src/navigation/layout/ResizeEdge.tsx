import type { RootProps } from "../../foundation/utils.ts";
import { useRef, useState, type KeyboardEvent } from "react";
import { useLabels } from "../core/labels";
import { clamp, cx, useEvent } from "../core/react";
import "../core/tokens.css";
import { beginDrag } from "../../foundation/drag.ts";
import "./split.css";

export type EdgePhase = "start" | "move" | "end" | "cancel";

export interface ResizeEdgeProps extends RootProps {
  label: string;
  /** The line stands upright and moves sideways. */
  upright: boolean;
  value: number;
  min: number;
  max: number;
  /** -1 when moving on makes the thing smaller: the edge of a pane on the right. */
  way?: 1 | -1;
  controls?: string;
  /** Shows the line between two things that meet, and takes no room of its own. */
  line?: boolean;
  disabled?: boolean;
  onChange?: (value: number) => void;
  /** For a caller that works the sizes out itself: the distance from where the drag, or the key, began. */
  onMove?: (phase: EdgePhase, delta: number) => void;
  onReset?: () => void;
  /** Enter folds the pane beside it away and brings it back. */
  onToggle?: () => void;
}

/** A line that can be moved, by the pointer or by the arrows. */
export function ResizeEdge({ label, upright, value, min, max, way = 1, controls, className, line, disabled, onChange, onMove, onReset, onToggle, style, ref }: ResizeEdgeProps) {
  const labels = useLabels(), [dragging, setDragging] = useState(false), start = useRef(value);
  const move = useEvent((phase: EdgePhase, delta: number) => {
    if (phase === "start") start.current = value;
    onMove?.(phase, delta);
    if (phase !== "start" && phase !== "end") onChange?.(phase === "cancel" ? start.current : clamp(start.current + delta * way, min, max));
  });
  const nudge = (delta: number) => { move("start", 0); move("move", delta); move("end", delta); };
  const press = (event: KeyboardEvent) => {
    if (disabled || event.ctrlKey || event.metaKey || event.altKey) return;
    const step = event.shiftKey ? 64 : 16, back = upright ? "ArrowLeft" : "ArrowUp", on = upright ? "ArrowRight" : "ArrowDown";
    if (event.key === back) nudge(-step);
    else if (event.key === on) nudge(step);
    else if (event.key === "Home") nudge((min - value) * way);
    else if (event.key === "End") nudge((max - value) * way);
    else if (event.key === "Enter" && onToggle) onToggle();
    else return;
    event.preventDefault();
    event.stopPropagation();
  };
  return <div style={style} ref={ref} role="separator" tabIndex={disabled ? -1 : 0} aria-label={label} aria-orientation={upright ? "vertical" : "horizontal"} aria-controls={controls} aria-disabled={disabled || undefined}
    aria-valuenow={Math.round(value)} aria-valuemin={Math.round(min)} aria-valuemax={Math.round(Math.max(max, min))} title={dragging ? undefined : labels.resizeHint}
    className={cx("du-navigation-edge", className)} data-upright={upright ? "" : undefined} data-line={line ? "" : undefined} data-dragging={dragging ? "" : undefined}
    onKeyDown={press} onDoubleClick={onReset}
    onPointerDown={event => {
      if (disabled) return;
      beginDrag(event, {
        threshold: 2, cursor: upright ? "col" : "row",
        onStart: () => { setDragging(true); move("start", 0); },
        onMove: at => move("move", upright ? at.dx : at.dy),
        onEnd: (kept, at) => { setDragging(false); move(kept ? "end" : "cancel", upright ? at.dx : at.dy); },
      });
    }} />;
}
