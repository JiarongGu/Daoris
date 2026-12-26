/*
  输入栏上所有弹出的东西共用的一层。放在浏览器的顶层里，不搬离原处，
  主题与文案照样跟着外层走，也不会被滚动区裁掉。窗口窄时改成从底部升起的一张。
*/
import { useEffect, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { useFloat, type FloatClose } from "../../foundation/float.ts";
import { firstFocusable } from "../../foundation/focus.ts";
import type { Align, Side } from "../../foundation/place.ts";
import { cx } from "../../foundation/utils.ts";
import "../styles/layer.css";

export interface LayerProps {
  open: boolean;
  onClose: (why: FloatClose) => void;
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

function OpenLayer({ onClose, anchor, keep, side = "top", align, gap = 8, width, maxHeight = 460, focus = "inside", sheet = true, role = "dialog", label, id, className, onKeyDown, children }: LayerProps) {
  const float = useFloat({
    anchor: () => anchor.current, side, align, gap, onClose, limit: maxHeight, width: width === "anchor" ? "equal" : width,
    keep: (target) => !!keep?.current?.contains(target), focus: focus === "none" ? "none" : undefined,
    lay: (node, _, view) => {
      const low = sheet && view.width < 560;
      node.toggleAttribute("data-sheet", low);
      if (low) node.style.width = "";
      return low;
    },
  });
  // 内容自己换了一屏（走进子菜单），焦点还在原来那个已经消失的按钮上。
  useEffect(() => {
    const node = float.ref.current;
    if (focus === "inside" && node && (document.activeElement === document.body || !document.activeElement)) (firstFocusable(node) ?? node).focus({ preventScroll: true });
  });
  return (
    <div {...float} id={id} role={role} aria-label={label} className={cx(float.className, "du-prompt-layer", className)} onKeyDown={(event) => { onKeyDown?.(event); float.onKeyDown(event); }}>
      {children}
    </div>
  );
}
