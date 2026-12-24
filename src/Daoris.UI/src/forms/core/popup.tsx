import { useEffect, useLayoutEffect, useRef } from "react";
import type { AriaRole, CSSProperties, ReactNode, Ref, RefObject } from "react";
import { firstFocusable } from "../../foundation/focus.ts";
import { enterLayer, followAnchor, viewSize } from "../../foundation/layers.ts";
import { cx, useEvent, useMergedRef } from "./base.ts";
import { place } from "./placing.ts";
import type { Box, Placement } from "./placing.ts";

export type CloseReason = "escape" | "outside" | "tab";

export interface PopupProps {
  open: boolean;
  onClose: (reason: CloseReason) => void;
  /** 贴着谁：一个元素，或者一个随时能量出来的位置（光标） */
  anchor: RefObject<HTMLElement | null> | (() => Box | null);
  placement?: Placement;
  /** 宽度跟着锚点：equal 一样宽，least 至少一样宽 */
  width?: "equal" | "least" | number;
  maxHeight?: number;
  gap?: number;
  /** 打开时焦点去哪；none 时焦点留在原处（组合框、菜单贴着光标时） */
  focus?: "none" | "first" | "self";
  /** 位置除锚点外还随什么变 */
  follow?: unknown;
  id?: string;
  role?: AriaRole;
  label?: string;
  labelledBy?: string;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<HTMLDivElement>;
  children: ReactNode;
}

export { firstFocusable };

/**
 * 库里所有下拉、菜单、小表单共用的一层。用浏览器的顶层（popover）显示：
 * 不搬到 body 下，因此主题、上下文和弹窗里的焦点范围都跟着原处走，也不会被滚动容器裁掉。
 */
export function Popup(props: PopupProps) {
  return props.open ? <Layer {...props} /> : null;
}

function Layer({
  onClose, anchor, placement = "bottom-start", width, maxHeight = 340, gap = 6, focus = "none", follow,
  id, role, label, labelledBy, className, style, ref, children,
}: PopupProps) {
  const box = useRef<HTMLDivElement>(null);
  const merged = useMergedRef(box, ref);
  const close = useEvent(onClose);

  const measure = useEvent((): Box | null =>
    typeof anchor === "function" ? anchor() : anchor.current?.getBoundingClientRect() ?? null);

  const settle = useEvent(() => {
    const node = box.current;
    const at = measure();
    if (!node || !at) return;
    node.style.setProperty("--du-forms-anchor", `${Math.round(at.width)}px`);
    if (width === "equal") node.style.width = `${at.width}px`;
    else if (width === "least") node.style.minWidth = `${at.width}px`;
    else if (typeof width === "number") node.style.width = `${width}px`;
    node.style.setProperty("--du-forms-room", `${maxHeight}px`);
    const spot = place(at, { width: node.offsetWidth, height: node.offsetHeight }, viewSize(), placement, gap);
    node.style.setProperty("--du-forms-room", `${Math.min(maxHeight, spot.room)}px`);
    node.style.left = `${spot.left}px`;
    node.style.top = `${spot.top}px`;
    node.dataset.side = spot.side;
  });

  useLayoutEffect(() => {
    const node = box.current;
    if (!node) return;
    const before = document.activeElement as HTMLElement | null;
    if (typeof node.showPopover === "function" && !node.matches(":popover-open")) node.showPopover();
    settle();

    const element = () => typeof anchor === "function" ? null : anchor.current;
    const still = followAnchor(node, element(), settle);
    const leave = enterLayer({
      holds: (target) => node.contains(target) || !!element()?.contains(target),
      onEscape: () => close("escape"),
      onOutside: () => close("outside"),
    });
    if (focus === "first") (firstFocusable(node) ?? node).focus({ preventScroll: true });
    if (focus === "self") node.focus({ preventScroll: true });

    return () => {
      leave();
      still();
      // 焦点还在浮层里，或者随浮层一起没了，就还给打开它的人
      const active = document.activeElement;
      if (focus !== "none" && before?.isConnected && (!active || active === document.body || node.contains(active))) {
        before.focus({ preventScroll: true });
      }
    };
    // 开合各一次；位置的变化由上面的监听负责
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(settle, [follow, settle]);

  return (
    <div
      ref={merged}
      id={id}
      role={role}
      aria-label={label}
      aria-labelledby={labelledBy}
      popover="manual"
      tabIndex={focus === "self" ? -1 : undefined}
      className={cx("du-forms-popup", className)}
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
