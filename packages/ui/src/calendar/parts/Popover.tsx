import type { ReactNode, RefObject } from "react";
import { useFloat } from "../../foundation/float.ts";
import { cx } from "../../foundation/utils.ts";
import "../styles/base.css";

/** 函数形式用在锚点会重建的地方，例如拖动之后的日程块。按在锚点上不算按在外面。 */
export type Anchor = RefObject<HTMLElement | null> | (() => Element | null | undefined);
export type Placement = "bottom-start" | "bottom-end" | "right-start";

export type PopoverProps = {
  open: boolean;
  anchor: Anchor;
  onClose: () => void;
  label: string;
  children: ReactNode;
  placement?: Placement;
  /** 打开时把焦点放进去。候选列表这类焦点要留在输入框的，写 false */
  takeFocus?: boolean;
  /** 至少和锚点一样宽 */
  matchWidth?: boolean;
  role?: "dialog" | "listbox" | "presentation";
  className?: string;
};

let dismissedAt = -Infinity;
/** 刚才那一下按在浮层外面、已经用来关掉它了。能新建东西的画布据此忽略同一次按下。 */
export const dismissedJustNow = () => performance.now() - dismissedAt < 80;

/** 不搬动节点：主题小岛的颜色照样继承。里面的输入框先用 Escape。 */
export function Popover(props: PopoverProps) {
  return props.open ? <Panel {...props} /> : null;
}

function Panel({ anchor, onClose, label, children, placement = "bottom-start", takeFocus = true, matchWidth, role = "dialog", className }: PopoverProps) {
  const [side, align] = placement.split("-") as ["bottom" | "right", "start" | "end"];
  const float = useFloat({
    anchor: () => typeof anchor === "function" ? anchor() : anchor.current, side, align, width: matchWidth ? "least" : undefined,
    focus: takeFocus ? undefined : "none", loop: takeFocus, yields: true,
    onClose: (why) => { if (why === "outside") dismissedAt = performance.now(); onClose(); },
  });
  const quiet = role === "presentation";
  return <div {...float} role={quiet ? undefined : role} aria-label={quiet ? undefined : label} className={cx(float.className, "du-calendar-popover", className)} data-placement={placement}>{children}</div>;
}
