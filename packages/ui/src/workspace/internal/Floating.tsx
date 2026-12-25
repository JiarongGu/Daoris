import type { AriaRole, ReactNode, RefObject } from "react";
import { useFloat, type FloatClose } from "../../foundation/float.ts";
import { cx } from "./util.ts";
import "../styles/base.css";

export type FloatingAnchor = RefObject<HTMLElement | null> | (() => DOMRect | null);

export interface FloatingProps {
  open: boolean;
  anchor: FloatingAnchor;
  onClose: (reason: FloatClose) => void;
  children: ReactNode;
  side?: "bottom" | "top";
  align?: "start" | "end" | "center";
  gap?: number;
  /** 至少和锚点一样宽。 */
  matchWidth?: boolean;
  id?: string;
  role?: AriaRole;
  label?: string;
  className?: string;
  /** 按下时不抢走正文里的选区。 */
  keepSelection?: boolean;
}

/** 浮层。留在原来的 DOM 位置，局部主题、密度和 Tab 顺序都保持不变。焦点由里面的内容自己放。 */
export function Floating({ open, ...rest }: FloatingProps) {
  return open ? <Layer {...rest} /> : null;
}

function Layer({ anchor, onClose, children, side, align, gap, matchWidth, id, role, label, className, keepSelection }: Omit<FloatingProps, "open">) {
  const float = useFloat({
    anchor: () => typeof anchor === "function" ? anchor() : anchor.current, side, align, gap, onClose, width: matchWidth ? "least" : undefined, focus: "none", sealed: true,
  });
  return (
    <div {...float} id={id} role={role} aria-label={label} className={cx(float.className, "du-workspace-root", "du-workspace-floating", className)}
      onMouseDown={keepSelection ? (event) => event.preventDefault() : undefined}>
      {children}
    </div>
  );
}
