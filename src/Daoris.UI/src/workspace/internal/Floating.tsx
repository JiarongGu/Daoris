import { useLayoutEffect, useRef } from "react";
import type { AriaRole, ReactNode, RefObject, SyntheticEvent } from "react";
import { enterLayer, followAnchor, viewSize } from "../../foundation/layers.ts";
import { place } from "../../foundation/place.ts";
import { useLatest } from "./hooks.ts";
import { cx } from "./util.ts";

export type FloatingAnchor = RefObject<HTMLElement | null> | (() => DOMRect | null);
export type CloseReason = "escape" | "outside";

export interface FloatingProps {
  open: boolean;
  anchor: FloatingAnchor;
  onClose: (reason: CloseReason) => void;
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

/**
 * 浮层。用原生 popover 进入顶层：不受父级 overflow 裁切，又留在原来的 DOM 位置，
 * 所以局部主题、密度和 Tab 顺序都保持不变。
 * 浮层里的初始聚焦要放在 useEffect，layout 阶段它还没有显示。
 */
export function Floating({ open, ...rest }: FloatingProps) {
  return open ? <Layer {...rest} /> : null;
}

function halt(event: SyntheticEvent) {
  event.stopPropagation();
}

function Layer({
  anchor, onClose, children, side = "bottom", align = "start", gap = 6, matchWidth = false,
  id, role, label, className, keepSelection = false,
}: Omit<FloatingProps, "open">) {
  const box = useRef<HTMLDivElement>(null);
  const latest = useLatest({ anchor, onClose });

  useLayoutEffect(() => {
    const el = box.current;
    if (!el) return;

    const settle = () => {
      const source = latest.current.anchor;
      const rect = typeof source === "function" ? source() : source.current?.getBoundingClientRect();
      if (!rect) return;
      if (matchWidth) el.style.minWidth = `${rect.width}px`;
      el.style.maxHeight = "";
      const spot = place(rect, { width: el.offsetWidth, height: el.offsetHeight }, viewSize(), { side, align, gap });
      if (el.offsetHeight > spot.room) el.style.maxHeight = `${spot.room}px`;
      el.style.left = `${spot.left}px`;
      el.style.top = `${spot.top}px`;
    };

    if (!el.matches(":popover-open")) el.showPopover();
    settle();

    const element = () => { const source = latest.current.anchor; return typeof source === "function" ? null : source.current; };
    const still = followAnchor(el, element(), settle);
    const leave = enterLayer({
      holds: (target) => el.contains(target) || !!element()?.contains(target),
      onEscape: () => latest.current.onClose("escape"),
      onOutside: () => latest.current.onClose("outside"),
    });
    return () => {
      leave();
      still();
      if (el.isConnected && el.matches(":popover-open")) el.hidePopover();
    };
  }, [align, gap, latest, matchWidth, side]);

  return (
    <div
      ref={box}
      popover="manual"
      id={id}
      role={role}
      aria-label={label}
      className={cx("du-workspace-root", "du-workspace-floating", className)}
      onPointerDown={halt}
      onClick={halt}
      onDoubleClick={halt}
      onMouseDown={keepSelection ? (event) => event.preventDefault() : undefined}
      onKeyDown={(event) => {
        // 带修饰键的留给应用的全局快捷键
        if (!event.ctrlKey && !event.metaKey) event.stopPropagation();
      }}
    >
      {children}
    </div>
  );
}
