import type { HTMLAttributes, ReactNode } from "react";
import { createPortal } from "react-dom";
import type { Align, Box, Side } from "../../foundation/place.ts";
import { useFloat } from "../../foundation/float.ts";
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
  onClose: () => void;
  /** 打开时焦点进来并在里面走，关掉时还回去。提示性质的卡片不要。 */
  takeFocus?: boolean;
  /** 点外面不收。选区工具条由选区决定去留。 */
  stay?: boolean;
  children: ReactNode;
}

/* 段落里不能放块级元素，所以挂到所在主题的根上，颜色仍取自那里。在模态框里就挂在框里，外面的东西按不到。 */
const hostOf = (from: Element | null | undefined): Element => {
  const near = from?.closest("dialog, [data-theme]");
  return !near || near === document.documentElement ? document.body : near;
};

/** 本目录里所有浮层的底：跟着锚点走，锚点滚出去时先藏起来。 */
export function Popup({ anchor, within, side, align, gap, onClose, takeFocus, stay, className, children, onKeyDown, ...rest }: PopupProps) {
  const float = useFloat({ anchor: () => typeof anchor === "function" ? anchor() : anchor, side, align, gap, onClose, stay, focus: takeFocus ? undefined : "none", loop: takeFocus });
  return createPortal(
    <div data-du-skip="" {...rest} {...float} onKeyDown={(event) => { onKeyDown?.(event); float.onKeyDown(event); }} className={cx(float.className, "du-documents-popup", className)}>
      {children}
    </div>,
    hostOf(within ?? (anchor instanceof HTMLElement ? anchor : null)),
  );
}
