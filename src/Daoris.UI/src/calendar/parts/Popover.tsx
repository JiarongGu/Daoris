import { useId, useLayoutEffect, useRef, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { firstFocusable, loopFocus } from "../../foundation/focus.ts";
import { enterLayer, followAnchor, viewSize } from "../../foundation/layers.ts";
import { clamp } from "../../foundation/utils.ts";
import { isComposing, useLatest } from "./hooks.ts";

/** 函数形式用在锚点会重建的地方，例如拖动之后的日程块。按在锚点上不算按在外面。 */
export type Anchor = RefObject<HTMLElement | null> | (() => Element | null | undefined);
export type Placement = "bottom-start" | "bottom-end" | "right-start" | "center";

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

/**
 * 用浏览器自带的顶层显示，不搬动节点：主题小岛的颜色照样继承，也不会被外层裁掉。
 * 从下方弹出，放不下就翻到上方，再放不下就贴着边。
 */
export function Popover(props: PopoverProps) {
  return props.open ? <Panel {...props} /> : null;
}

function Panel({ anchor, onClose, label, children, placement = "bottom-start", takeFocus = true, matchWidth, role = "dialog", className = "" }: PopoverProps) {
  const ref = useRef<HTMLDivElement>(null);
  const latest = useLatest({ anchor, onClose });
  const id = useId();

  useLayoutEffect(() => {
    const panel = ref.current!;
    const before = document.activeElement as HTMLElement | null;
    const element = () => (typeof latest.current.anchor === "function" ? latest.current.anchor() : latest.current.anchor.current) ?? null;
    panel.showPopover();
    // 锚点可能先一步消失（收起的列表、被删掉的日程），那就停在原处。
    let known: DOMRect | null = null;

    const place = () => {
      const box: DOMRect | null = element()?.getBoundingClientRect() ?? known;
      known = box;
      const margin = 8;
      const gap = 6;
      const { width: innerWidth, height: innerHeight } = viewSize();
      if (matchWidth && box) panel.style.minWidth = `${box.width}px`;
      const width = panel.offsetWidth;
      const height = panel.offsetHeight;
      let left = (innerWidth - width) / 2;
      let top = (innerHeight - height) / 2;
      if (box && placement === "right-start") {
        left = box.right + gap;
        if (left + width > innerWidth - margin) left = box.left - gap - width;
        if (left < margin) left = box.left;
        top = box.top;
      } else if (box && placement !== "center") {
        left = placement === "bottom-end" ? box.right - width : box.left;
        top = box.bottom + gap;
        if (top + height > innerHeight - margin && box.top - gap - height >= margin) top = box.top - gap - height;
      }
      panel.style.left = `${clamp(left, margin, innerWidth - margin - width)}px`;
      panel.style.top = `${clamp(top, margin, innerHeight - margin - height)}px`;
    };
    place();

    if (takeFocus) (firstFocusable(panel) ?? panel).focus({ preventScroll: true });

    const still = followAnchor(panel, element(), place);
    // Escape 在下面自己接：里面的输入框可能先用它。
    const leave = enterLayer({
      holds: (target) => panel.contains(target) || !!element()?.contains(target),
      onOutside: () => {
        dismissedAt = performance.now();
        latest.current.onClose();
      },
    });
    return () => {
      still();
      leave();
      // 焦点还在里面才还回去；用户已经点到别处就不抢。
      const inside = panel.contains(document.activeElement);
      if (panel.matches(":popover-open")) panel.hidePopover();
      if (inside && before?.isConnected) before.focus({ preventScroll: true });
    };
  }, [latest, matchWidth, placement, takeFocus]);

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event)) return;
    if (event.key === "Escape" && !event.defaultPrevented) {
      event.preventDefault();
      event.stopPropagation();
      onClose();
    }
    if (event.key === "Tab" && takeFocus) {
      // 里层的浮层也在这棵树里，由离焦点最近的那一层处理。
      event.stopPropagation();
      loopFocus(event, event.currentTarget);
    }
  };

  return (
    <div ref={ref} id={id} popover="manual" role={role === "presentation" ? undefined : role} aria-label={role === "presentation" ? undefined : label}
      tabIndex={-1} className={`du-calendar-popover ${className}`} data-placement={placement} onKeyDown={onKeyDown}>
      {children}
    </div>
  );
}
