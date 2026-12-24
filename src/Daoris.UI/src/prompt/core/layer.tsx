/*
  输入栏上所有弹出的东西共用的一层。放在浏览器的顶层里，不搬离原处，
  主题与文案照样跟着外层走，也不会被滚动区裁掉。窗口窄时改成从底部升起的一张。
*/
import { useEffect, useLayoutEffect, useRef, type CSSProperties, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { firstFocusable } from "../../foundation/focus.ts";
import { useLatest } from "../../foundation/hooks.ts";
import { enterLayer, followAnchor, viewSize } from "../../foundation/layers.ts";
import { place, type Align, type Side } from "../../foundation/place.ts";
import { cx } from "../../foundation/utils.ts";
import "../styles/layer.css";

export type LayerClose = "escape" | "outside" | "tab";

export interface LayerProps {
  open: boolean;
  onClose: (why: LayerClose) => void;
  anchor: RefObject<HTMLElement | null>;
  /** 点在这些地方不算点在外面。 */
  keep?: RefObject<HTMLElement | null>;
  side?: Side;
  align?: Align;
  gap?: number;
  /** 像素；anchor 是与锚点同宽。 */
  width?: number | "anchor";
  maxHeight?: number;
  /** 打开后焦点去哪。none 留在原处，用于边打字边选。 */
  focus?: "inside" | "none";
  /** 窄窗口里改成底部的一张，默认是；边打字边选的不用。 */
  sheet?: boolean;
  role?: "dialog" | "listbox" | "menu" | "group";
  label?: string;
  id?: string;
  className?: string;
  onKeyDown?: (event: KeyboardEvent<HTMLDivElement>) => void;
  children: ReactNode;
}

export function Layer(props: LayerProps) {
  return props.open ? <OpenLayer {...props} /> : null;
}

function OpenLayer({ onClose, anchor, keep, side = "top", align = "start", gap = 8, width, maxHeight = 460, focus = "inside", sheet = true, role = "dialog", label, id, className, onKeyDown, children }: LayerProps) {
  const box = useRef<HTMLDivElement>(null);
  const close = useLatest(onClose);

  useLayoutEffect(() => {
    const node = box.current;
    if (!node) return;
    const before = document.activeElement instanceof HTMLElement ? document.activeElement : undefined;
    if (typeof node.showPopover === "function" && !node.matches(":popover-open")) node.showPopover();

    const put = () => {
      const at = anchor.current?.getBoundingClientRect();
      const view = viewSize();
      const low = sheet && view.width < 560;
      node.toggleAttribute("data-sheet", low);
      if (low || !at) {
        node.style.left = node.style.top = node.style.width = "";
        node.style.setProperty("--du-prompt-room", `${Math.round(view.height * 0.78)}px`);
        return;
      }
      if (width !== undefined) node.style.width = `${Math.min(width === "anchor" ? at.width : width, view.width - 16)}px`;
      node.style.setProperty("--du-prompt-room", `${maxHeight}px`);
      const spot = place(at, { width: node.offsetWidth, height: node.offsetHeight }, view, { side, align, gap, least: 120 });
      node.style.setProperty("--du-prompt-room", `${Math.min(maxHeight, spot.room)}px`);
      node.style.left = `${spot.left}px`;
      node.style.top = `${spot.top}px`;
      node.dataset.side = spot.side;
    };
    put();
    if (focus === "inside" && !node.contains(document.activeElement)) (firstFocusable(node) ?? node).focus({ preventScroll: true });

    const still = followAnchor(node, anchor.current, put);
    const leave = enterLayer({
      holds: (target) => node.contains(target) || !!anchor.current?.contains(target) || !!keep?.current?.contains(target),
      onEscape: () => close("escape"),
      onOutside: () => close("outside"),
    });

    return () => {
      still();
      leave();
      const active = document.activeElement;
      // 焦点随这一层一起没了，就还给打开它的地方；已经去了别处就不抢。
      if (focus === "inside" && before?.isConnected && (!active || active === document.body || node.contains(active))) before.focus({ preventScroll: true });
    };
    // 开合各一次。尺寸与位置的变化由上面的监听负责。
  }, []);

  // 内容自己换了一屏（走进子菜单），焦点还在原来那个已经消失的按钮上。
  useEffect(() => {
    const node = box.current;
    if (focus === "inside" && node && (document.activeElement === document.body || !document.activeElement)) (firstFocusable(node) ?? node).focus({ preventScroll: true });
  });

  return (
    <div ref={box} popover="manual" id={id} role={role} aria-label={label} tabIndex={-1} className={cx("du-prompt-layer", className)}
      style={{ "--du-prompt-room": `${maxHeight}px` } as CSSProperties} onKeyDown={onKeyDown}>
      {children}
    </div>
  );
}
