import type { AriaRole, CSSProperties, ReactNode, Ref, RefObject } from "react";
import { useFloat, type FloatClose } from "../../foundation/float.ts";
import type { Align, Box, Side } from "../../foundation/place.ts";
import { cx, useMergedRef } from "./base.ts";
import "../styles/base.css";

/** 一个词写清楚在哪一边、怎么对齐。 */
export type Placement = "bottom-start" | "bottom-end" | "bottom" | "top-start" | "top-end" | "top";

export interface PopupProps {
  open: boolean;
  onClose: (reason: FloatClose) => void;
  /** 贴着谁：一个元素，或者一个随时能量出来的位置（光标） */
  anchor: RefObject<HTMLElement | null> | (() => Box | null);
  placement?: Placement;
  /** 宽度跟着锚点：equal 一样宽，least 至少一样宽 */
  width?: "equal" | "least" | number;
  maxHeight?: number;
  gap?: number;
  /** 打开时焦点去哪；none 时焦点留在原处（组合框、菜单贴着光标时） */
  focus?: "none" | "first";
  id?: string;
  role?: AriaRole;
  label?: string;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<HTMLDivElement>;
  children: ReactNode;
}

/** 库里所有下拉、小表单共用的一层。不搬到 body 下，因此主题、上下文和弹窗里的焦点范围都跟着原处走。 */
export function Popup(props: PopupProps) {
  return props.open ? <Layer {...props} /> : null;
}

function Layer({ onClose, anchor, placement = "bottom-start", width, maxHeight = 340, gap, focus = "none", id, role, label, className, style, ref, children }: PopupProps) {
  const [side, align = "center"] = placement.split("-") as [Side, Align?];
  const float = useFloat({
    anchor: typeof anchor === "function" ? anchor : () => anchor.current, side, align, gap, width, limit: maxHeight, onClose, focus: focus === "none" ? "none" : undefined,
    // 默认的最大宽度要让开比它还宽的锚点。
    lay: (node, at) => { if (at) node.style.setProperty("--du-forms-anchor", `${Math.round(at.width)}px`); },
  });
  const merged = useMergedRef(float.ref, ref);
  return (
    <div
      {...float}
      ref={merged}
      id={id}
      role={role}
      aria-label={label}
      className={cx(float.className, "du-forms-popup", className)}
      style={style}
      // 焦点留在输入框的浮层：点空白、拖滚动条都不该让输入框失焦
      onMouseDown={(event) => {
        if (focus === "none" && !(event.target as HTMLElement).closest("input,textarea,[contenteditable=true]")) event.preventDefault();
      }}
    >
      {children}
    </div>
  );
}
