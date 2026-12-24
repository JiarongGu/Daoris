import { useEffect, useLayoutEffect, useRef, type HTMLAttributes, type KeyboardEvent as ReactKeyboardEvent, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { place, type Align, type Box, type Side } from "../../foundation/place.ts";
import { firstFocusable, loopFocus } from "../../foundation/focus.ts";
import { useLatest } from "../../foundation/hooks.ts";
import { enterLayer, followAnchor, viewSize } from "../../foundation/layers.ts";
import { cx } from "../../foundation/utils.ts";
import "./popup.css";

export type PopupAnchor = HTMLElement | null | (() => Box | undefined);

export interface PopupProps extends Omit<HTMLAttributes<HTMLDivElement>, "popover"> {
  anchor: PopupAnchor;
  /** 锚点是算出来的位置时，说明它在哪个元素里，好用上那里的主题。 */
  within?: Element | null;
  side?: Side;
  align?: Align;
  gap?: number;
  onClose: (reason: "escape" | "outside") => void;
  /** 打开时焦点进来并在里面走，关掉时还回去。提示性质的卡片不要。 */
  takeFocus?: boolean;
  /** 点外面不收。选区工具条由选区决定去留。 */
  stay?: boolean;
  children: ReactNode;
}

const boxOf = (anchor: PopupAnchor): Box | undefined => {
  if (!anchor) return undefined;
  if (typeof anchor === "function") return anchor();
  return anchor.isConnected ? anchor.getBoundingClientRect() : undefined;
};

/* 段落里不能放块级元素，所以挂到所在主题的根上，颜色仍取自那里。在模态框里就挂在框里，外面的东西按不到。 */
const hostOf = (from: Element | null | undefined): Element => {
  const near = from?.closest("dialog, [data-theme]");
  return !near || near === document.documentElement ? document.body : near;
};

/** 本目录里所有浮层的底：放在顶层，跟着锚点走，锚点滚出去时先藏起来。 */
export function Popup({ anchor, within, side = "bottom", align = "start", gap = 6, onClose, takeFocus, stay, className, children, onKeyDown, ...rest }: PopupProps) {
  const node = useRef<HTMLDivElement>(null);
  const close = useLatest(onClose);
  const inAnchor = useLatest((target: Node) => anchor instanceof HTMLElement && anchor.contains(target));
  const put = useLatest(() => {
    const popup = node.current;
    if (!popup) return;
    const box = boxOf(anchor);
    const out = !box || box.top + box.height < 0 || box.top > window.innerHeight;
    popup.dataset.away = String(out);
    if (!box || out) return;
    const spot = place(box, { width: popup.offsetWidth, height: popup.offsetHeight }, viewSize(), { side, align, gap });
    popup.style.left = `${spot.left}px`;
    popup.style.top = `${spot.top}px`;
    popup.dataset.side = spot.side;
  });

  useLayoutEffect(() => {
    const popup = node.current;
    if (!popup) return;
    if (!popup.matches(":popover-open")) popup.showPopover?.();
    return followAnchor(popup, null, put);
  }, [put]);
  useLayoutEffect(() => { put(); });

  useEffect(() => {
    const popup = node.current;
    if (!popup) return;
    const before = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    if (takeFocus && !popup.contains(before)) {
      (firstFocusable(popup) ?? popup).focus({ preventScroll: true });
    }
    const leave = enterLayer({
      holds: (target) => popup.contains(target) || inAnchor(target),
      onEscape: () => close("escape"),
      ...(stay ? {} : { onOutside: () => close("outside") }),
    });
    return () => {
      leave();
      const now = document.activeElement;
      if (takeFocus && before?.isConnected && (!now || now === document.body || popup.contains(now))) before.focus({ preventScroll: true });
    };
  }, [takeFocus, stay, close, inAnchor]);

  const cycle = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    onKeyDown?.(event);
    if (event.key === "Tab" && takeFocus && !event.defaultPrevented) loopFocus(event, event.currentTarget);
  };

  return createPortal(
    <div ref={node} popover="manual" tabIndex={-1} data-du-skip="" {...rest} onKeyDown={cycle} className={cx("du-documents-popup", className)}>
      {children}
    </div>,
    hostOf(within ?? (anchor instanceof HTMLElement ? anchor : null)),
  );
}
