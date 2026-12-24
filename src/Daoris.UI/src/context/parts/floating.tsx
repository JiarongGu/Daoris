import { createPortal } from "react-dom";
import { useEffect, useLayoutEffect, useRef, type AriaRole, type KeyboardEvent, type ReactNode, type RefObject, type SyntheticEvent } from "react";
import { firstFocusable } from "../../foundation/focus.ts";
import { useLatest } from "../../foundation/hooks.ts";
import { enterLayer, followAnchor, viewSize } from "../../foundation/layers.ts";
import { place } from "../../foundation/place.ts";
import { cx } from "../../foundation/utils.ts";

export interface FloatingProps {
  anchor: RefObject<HTMLElement | null>;
  onClose: () => void;
  children: ReactNode;
  side?: "top" | "bottom";
  align?: "start" | "center" | "end";
  matchWidth?: boolean;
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

const halt = (event: SyntheticEvent) => event.stopPropagation();

/**
 * 浮层。用原生 popover 进到最上层，不受父级裁切；DOM 位置不变，主题与 Tab 顺序都接得上。
 * 关掉时如果焦点还在里面，送回触发它的按钮。
 */
export function Floating({
  anchor, onClose, children, side = "bottom", align = "start", matchWidth, role = "dialog", label, id, className, takeFocus = true, detached, onPointerEnter, onPointerLeave,
}: FloatingProps) {
  const box = useRef<HTMLDivElement>(null);
  const close = useLatest(onClose);

  useLayoutEffect(() => {
    const node = box.current;
    if (!node) return;
    const settle = () => {
      const at = anchor.current?.getBoundingClientRect();
      if (!at) return;
      if (matchWidth) node.style.minWidth = `${at.width}px`;
      node.style.maxHeight = "";
      const spot = place(at, { width: node.offsetWidth, height: node.offsetHeight }, viewSize(), { side, align, least: 120 });
      if (node.offsetHeight > spot.room) node.style.maxHeight = `${spot.room}px`;
      node.style.left = `${spot.left}px`;
      node.style.top = `${spot.top}px`;
      node.dataset.side = spot.side;
    };
    node.showPopover();
    settle();

    const still = followAnchor(node, anchor.current, settle);
    const leave = enterLayer({
      holds: (target) => node.contains(target) || !!anchor.current?.contains(target),
      onEscape: () => close(),
      onOutside: () => close(),
    });
    return () => {
      leave();
      still();
      if (node.contains(document.activeElement)) anchor.current?.focus({ preventScroll: true });
      if (node.isConnected && node.matches(":popover-open")) node.hidePopover();
    };
  }, [anchor, align, close, matchWidth, side]);

  useEffect(() => {
    const node = box.current;
    if (!takeFocus || !node || node.contains(document.activeElement)) return;
    (node.querySelector<HTMLElement>("[data-first]") ?? firstFocusable(node) ?? node).focus({ preventScroll: true });
  }, [takeFocus]);

  const layer = (
    <div ref={box} popover="manual" id={id} role={role} aria-label={label} tabIndex={-1} className={cx("du-context", "du-context-floating", className)}
      onClick={halt} onPointerDown={halt} onDoubleClick={halt} onPointerEnter={onPointerEnter} onPointerLeave={onPointerLeave}
      onKeyDown={(event: KeyboardEvent) => { if (!event.ctrlKey && !event.metaKey) event.stopPropagation(); }}>
      {children}
    </div>
  );
  const host = detached && anchor.current?.closest<HTMLElement>(".du-context:not(.du-context-floating)");
  return host ? createPortal(layer, host) : layer;
}
