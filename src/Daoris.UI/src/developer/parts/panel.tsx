/** 靠着按钮打开的小面板，里面可以放表单。Esc 或点外面关上，焦点还给按钮。 */
import { useCallback, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { enterLayer, followAnchor } from "../../foundation/layers.ts";
import { useLatest } from "../hooks/basics.ts";
import { moveTo } from "./menu.tsx";

export function Panel({ anchor, label, onClose, children, className }: {
  anchor: HTMLElement; label: string; onClose: () => void; children: ReactNode; className?: string;
}) {
  const root = useRef<HTMLDivElement>(null);
  const close = useLatest(onClose);
  useLayoutEffect(() => {
    const node = root.current;
    if (!node) return;
    if (!node.matches(":popover-open")) node.showPopover();
    const put = () => moveTo(node, anchor, "end");
    put();
    (node.querySelector<HTMLElement>("[data-autofocus]") ?? node).focus({ preventScroll: true });
    const still = followAnchor(node, anchor, put);
    return () => {
      still();
      const now = document.activeElement;
      if ((!now || now === document.body || node.contains(now)) && anchor.isConnected) anchor.focus({ preventScroll: true });
    };
  }, [anchor]);
  // Escape 在下面自己接：里面的表单可能先用它。
  useEffect(() => enterLayer({
    holds: (target) => !!root.current?.contains(target) || anchor.contains(target),
    onOutside: () => close.current(),
  }), [anchor, close]);
  return (
    <div
      ref={root} className={`du-developer-panel${className ? ` ${className}` : ""}`} role="dialog" aria-label={label} tabIndex={-1} popover="manual"
      onKeyDown={(event) => {
        event.stopPropagation();
        if (event.key === "Escape" && !event.defaultPrevented) { event.preventDefault(); onClose(); }
      }}
    >{children}</div>
  );
}

/** 面板开着没有，靠谁开。 */
export function usePanel(): { anchor: HTMLElement | null; toggle: (node: HTMLElement) => void; close: () => void } {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const toggle = useCallback((node: HTMLElement) => setAnchor((before) => before ? null : node), []);
  const close = useCallback(() => setAnchor(null), []);
  return { anchor, toggle, close };
}
