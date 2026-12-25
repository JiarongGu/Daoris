import { Person } from "../../foundation/person.tsx";
import { useRef, useState, type PointerEvent } from "react";
import type { Actor } from "../types.ts";
import { cx, Avatar, type AvatarSize } from "./foundation.ts";
import "./parts.css";
import "../browser/browser.css";

/* ---------- 时间与人 ---------- */

/** 小头像加名字。nameless 时名字只给读屏。 */
export const Byline = ({ actor, nameless, size = "xs" }: { actor: Actor; nameless?: boolean | undefined; size?: AvatarSize | undefined }) =>
  <Person name={actor.name} nameless={nameless} avatar={actor.avatar ?? <Avatar decorative kind={actor.kind === "agent" ? "agent" : "person"} name={actor.name} size={size} />} />;

/* ---------- 空、提醒、进度 ---------- */

export interface ResizerProps {
  label: string;
  /** 当前宽度，像素。 */
  value: number;
  min: number;
  max: number;
  /** 被改大小的那块在分隔的哪一边。 */
  side: "left" | "right" | "top" | "bottom";
  onChange: (value: number) => void;
  /** 双击回到的大小。 */
  initial?: number | undefined;
}

/** 分隔线：拖动、方向键（按住 Shift 走大步）、Home 与 End、双击复原。 */
export function Resizer({ label, value, min, max, side, onChange, initial }: ResizerProps) {
  const from = useRef<{ at: number; value: number }>(undefined);
  const [dragging, setDragging] = useState(false);
  const across = side === "left" || side === "right";
  const sign = side === "left" || side === "top" ? 1 : -1;
  const set = (next: number) => onChange(Math.round(Math.max(min, Math.min(max, next))));
  const at = (event: PointerEvent) => (across ? event.clientX : event.clientY);
  const stop = () => { from.current = undefined; setDragging(false); };
  return (
    <div role="separator" tabIndex={0} aria-label={label} aria-orientation={across ? "vertical" : "horizontal"} aria-valuenow={value} aria-valuemin={min} aria-valuemax={max}
      className={cx("du-artifacts-resizer", across ? "du-artifacts-resizer-across" : "du-artifacts-resizer-down")} data-dragging={dragging || undefined}
      onPointerDown={(event) => {
        if (event.button !== 0) return;
        event.preventDefault();
        event.currentTarget.setPointerCapture(event.pointerId);
        event.currentTarget.focus();
        from.current = { at: at(event), value };
        setDragging(true);
      }}
      onPointerMove={(event) => { if (from.current) set(from.current.value + (at(event) - from.current.at) * sign); }}
      onPointerUp={stop} onPointerCancel={stop} onLostPointerCapture={stop}
      onDoubleClick={() => { if (initial !== undefined) set(initial); }}
      onKeyDown={(event) => {
        const step = event.shiftKey ? 64 : 16;
        const grow = across ? "ArrowRight" : "ArrowDown";
        const shrink = across ? "ArrowLeft" : "ArrowUp";
        if (event.key === grow) set(value + step * sign);
        else if (event.key === shrink) set(value - step * sign);
        else if (event.key === "Home") set(min);
        else if (event.key === "End") set(max);
        else return;
        event.preventDefault();
      }} />
  );
}

