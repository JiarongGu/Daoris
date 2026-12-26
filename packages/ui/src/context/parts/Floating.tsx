import { createPortal } from "react-dom";
import type { AriaRole, ReactNode, RefObject } from "react";
import { useFloat } from "../../foundation/float.ts";
import { cx } from "../../foundation/utils.ts";
import "./parts.css";

export interface FloatingProps {
  anchor: RefObject<HTMLElement | null>;
  onClose: () => void;
  children: ReactNode;
  side?: "top" | "bottom";
  align?: "start" | "center" | "end";
  role?: AriaRole;
  label?: string;
  id?: string;
  className?: string;
  /** 打开时把焦点放进来。悬停出现的浮层不要。 */
  takeFocus?: boolean;
  /** 触发处在一段文字里时，把浮层挂到这块组件的末尾：段落里放不下别的块。 */
  detached?: boolean;
  onPointerEnter?: () => void;
  onPointerLeave?: () => void;
}

/** 浮层。DOM 位置不变，主题与 Tab 顺序都接得上。 */
export function Floating({ anchor, onClose, children, side, align, role = "dialog", label, id, className, takeFocus = true, detached, onPointerEnter, onPointerLeave }: FloatingProps) {
  const float = useFloat({ anchor: () => anchor.current, side, align, onClose, focus: takeFocus ? undefined : "none", sealed: true });
  const layer = (
    <div {...float} id={id} role={role} aria-label={label} className={cx(float.className, "du-context", "du-context-floating", className)} onPointerEnter={onPointerEnter} onPointerLeave={onPointerLeave}>
      {children}
    </div>
  );
  const host = detached && anchor.current?.closest<HTMLElement>(".du-context:not(.du-context-floating)");
  return host ? createPortal(layer, host) : layer;
}
