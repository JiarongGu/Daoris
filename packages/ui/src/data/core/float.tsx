import type { ReactNode } from "react";
import { useFloat, useMenuKeys } from "../../foundation/float.ts";
import { firstFocusable } from "../../foundation/focus.ts";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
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
  role?: "dialog" | "menu" | "listbox";
  label: string;
  className?: string;
  width?: number;
  /** 打开时把焦点放在哪个元素上，默认第一个能停的。 */
  focus?: string;
  children: ReactNode;
}

/** 挂在控件旁的一小块。点外面、按 Escape、焦点走开都会关，关上后焦点回到原处。里面的搜索框、图表先用 Escape。 */
export function Float({ anchor, onClose, align, role = "dialog", label, className, width, focus, children }: FloatProps) {
  // 菜单项不占 Tab 位，要指名去找。
  const wanted = focus ?? (role === "menu" ? "[role^='menuitem']:not(:disabled)" : "[data-autofocus]");
  const float = useFloat({ anchor: () => anchor, align, onClose, focus: (node) => node.querySelector<HTMLElement>(wanted) ?? firstFocusable(node), yields: true, leave: true, sealed: true });
  return <div {...float} role={role} aria-label={label} className={cx("du-data-float", className)} style={{ width }}>{children}</div>;
}

export interface MenuEntry {
  key: string;
  label: string;
  icon?: IconSource | undefined;
  /** 右侧的说明，如快捷键或当前值。 */
  hint?: ReactNode;
  /** 有这个值就是可勾选的一项。 */
  checked?: boolean;
  danger?: boolean;
  disabled?: boolean;
  /** 在它上面隔一条线。 */
  apart?: boolean;
  /** 在它上面写一行小标题。 */
  heading?: string;
  /** 选了之后不收起，用于连续勾选。 */
  stay?: boolean;
  onSelect: () => void;
}

/** 菜单的内容。 */
export function MenuItems({ entries, onDone }: { entries: readonly MenuEntry[]; onDone: () => void }) {
  const keys = useMenuKeys({ onClose: onDone });
  const marked = entries.some((entry) => entry.checked !== undefined);
  return <div className="du-data-menu" role="none" onKeyDown={keys}>
    {entries.map((entry) => <div key={entry.key} role="none">
      {entry.apart && <div className="du-data-menu-line" role="separator" />}
      {entry.heading && <div className="du-data-menu-heading" role="presentation">{entry.heading}</div>}
      <button type="button" className="du-data-menu-item" data-danger={entry.danger || undefined} data-label={entry.label} disabled={entry.disabled} tabIndex={-1}
        role={entry.checked === undefined ? "menuitem" : "menuitemcheckbox"} aria-checked={entry.checked}
        onPointerMove={(event) => { if (document.activeElement !== event.currentTarget) event.currentTarget.focus({ preventScroll: true }); }}
        onClick={() => { entry.onSelect(); if (!entry.stay) onDone(); }}>
        {marked && <span className="du-data-menu-mark">{entry.checked && <Icon name="check" size="sm" />}</span>}
        {entry.icon && <span className="du-data-menu-icon">{renderIcon(entry.icon, "md")}</span>}
        <span className="du-data-menu-label">{entry.label}</span>
        {entry.hint && <span className="du-data-menu-hint">{entry.hint}</span>}
      </button>
    </div>)}
  </div>;
}

export interface MenuFloatProps { anchor: Anchor | null; onClose: () => void; label: string; entries: readonly MenuEntry[]; align?: Align | undefined }

export function MenuFloat({ anchor, onClose, label, entries, align }: MenuFloatProps) {
  return <Float anchor={anchor} onClose={onClose} role="menu" label={label} align={align} className="du-data-float-menu">
    <MenuItems entries={entries} onDone={onClose} />
  </Float>;
}
