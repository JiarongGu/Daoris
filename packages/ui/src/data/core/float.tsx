import type { ReactNode } from "react";
import { useFloat } from "../../foundation/float.ts";
import { firstFocusable } from "../../foundation/focus.ts";
import type { Align, Side } from "../../foundation/place.ts";
import { cx } from "../../foundation/utils.ts";
import "../styles/base.css";

export type { Align, Side };
/** 挂在一个元素旁，或屏幕上的一个点（右键菜单）。 */
export type Anchor = Element | { x: number; y: number };

export interface FloatProps {
  anchor: Anchor | null;
  onClose: () => void;
  /** 靠着锚点的哪一边对齐，默认起始边。 */
  align?: Align | undefined;
  role?: "dialog" | "listbox";
  label: string;
  className?: string;
  width?: number;
  /** 打开时把焦点放在哪个元素上，默认第一个能停的。 */
  focus?: string;
  children: ReactNode;
}

/** 挂在控件旁的一小块。点外面、按 Escape、焦点走开都会关，关上后焦点回到原处。里面的搜索框、图表先用 Escape。 */
export function Float({ anchor, onClose, align, role = "dialog", label, className, width, focus, children }: FloatProps) {
  const wanted = focus ?? "[data-autofocus]";
  const float = useFloat({ anchor: () => anchor, align, onClose, focus: (node) => node.querySelector<HTMLElement>(wanted) ?? firstFocusable(node), yields: true, leave: true, sealed: true });
  return <div {...float} role={role} aria-label={label} className={cx(float.className, "du-data-float", className)} style={{ width }}>{children}</div>;
}

