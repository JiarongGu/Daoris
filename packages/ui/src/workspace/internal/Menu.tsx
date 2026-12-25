import { useId, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode, RefObject } from "react";
import { useMenuFloat } from "../../foundation/float.ts";
import { Icon, type IconSource, renderIcon } from "../../foundation/icon.tsx";
import { IconButton } from "../../foundation/button.tsx";
import "../styles/base.css";

export interface MenuEntry {
  id: string;
  label: string;
  /** 第二行说明；停用时写明原因。 */
  hint?: string;
  icon?: IconSource;
  /** 给出布尔值时这一项是单选项。 */
  checked?: boolean;
  danger?: boolean;
  disabled?: boolean;
  /** 与上一项之间画线。 */
  divider?: boolean;
  onSelect: () => void;
}

export interface MenuButtonProps {
  label: string;
  entries: readonly MenuEntry[];
  /** 只有图标的触发按钮。不给就用 children 与 className 自己画。 */
  icon?: IconSource;
  children?: ReactNode;
  className?: string;
  size?: "xs" | "sm" | "md";
  align?: "start" | "end";
  disabled?: boolean;
  title?: string;
  tabIndex?: number;
}

export function MenuButton({ label, entries, icon, children, className, size = "sm", align = "end", disabled, title, tabIndex }: MenuButtonProps) {
  const id = useId();
  const trigger = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState<"first" | "last">();

  const opener = {
    ref: trigger, disabled, tabIndex, "aria-haspopup": "menu", "aria-expanded": !!open, "aria-controls": open ? id : undefined,
    onClick: () => setOpen(open ? undefined : "first"),
    onKeyDown: (event: KeyboardEvent) => {
      if (open || (event.key !== "ArrowDown" && event.key !== "ArrowUp")) return;
      event.preventDefault();
      event.stopPropagation();
      setOpen(event.key === "ArrowUp" ? "last" : "first");
    },
  } as const;

  return (
    <>
      {icon
        ? <IconButton {...opener} size={size} icon={icon} label={label} hint={title} />
        : <button {...opener} type="button" className={className} aria-label={label} title={title ?? label}>{children}</button>}
      {open && <List id={id} label={label} entries={entries} from={open} align={align} anchor={trigger} onClose={() => setOpen(undefined)} />}
    </>
  );
}

function List({ id, label, entries, from, align, anchor, onClose }: Pick<MenuButtonProps, "label" | "entries" | "align"> & {
  id: string; from: "first" | "last"; anchor: RefObject<HTMLElement | null>; onClose: () => void;
}) {
  const float = useMenuFloat({ anchor: () => anchor.current, align, from, onClose });
  return (
    <div {...float} id={id} role="menu" aria-label={label} className="du-workspace-root du-workspace-floating du-workspace-menu">
      {entries.map((entry, index) => (
        <div key={entry.id} role="none">
          {entry.divider && index > 0 && <div className="du-workspace-menu-divider" role="separator" />}
          <button
            type="button"
            role={entry.checked === undefined ? "menuitem" : "menuitemradio"}
            aria-checked={entry.checked}
            aria-disabled={entry.disabled || undefined}
            tabIndex={-1}
            className="du-workspace-menu-item"
            data-label={entry.label}
            data-danger={entry.danger || undefined}
            onPointerMove={(event) => event.currentTarget.focus({ preventScroll: true })}
            onClick={() => { if (!entry.disabled) { onClose(); entry.onSelect(); } }}
          >
            {entry.icon && <span className="du-workspace-menu-icon">{renderIcon(entry.icon, "sm")}</span>}
            <span className="du-workspace-menu-text">
              <span>{entry.label}</span>
              {entry.hint && <small>{entry.hint}</small>}
            </span>
            {entry.checked && <Icon name="check" size="sm" className="du-workspace-menu-check" />}
          </button>
        </div>
      ))}
    </div>
  );
}
