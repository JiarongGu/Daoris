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
}

/** 浮层。留在原来的 DOM 位置，局部主题、密度和 Tab 顺序都保持不变。焦点先到里面写了 data-autofocus 的，没有就是第一个走得到的。 */
export function Floating({ open, ...rest }: FloatingProps) {
  return open ? <Layer {...rest} /> : null;
}

function Layer({ anchor, onClose, children, side, align, gap, matchWidth, id, role, label, className }: Omit<FloatingProps, "open">) {
  const float = useFloat({
    anchor: () => typeof anchor === "function" ? anchor() : anchor.current, side, align, gap, onClose, width: matchWidth ? "least" : undefined, sealed: true,
  });
  return (
    <div {...float} id={id} role={role} aria-label={label} className={cx(float.className, "du-workspace-root", "du-workspace-floating", className)}>
      {children}
    </div>
  );
}
