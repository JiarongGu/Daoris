import { useEffect, useId, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Icon, type IconSource, renderIcon } from "../../foundation/icon.tsx";
import { IconButton } from "../../foundation/button.tsx";
import { useTypeahead } from "../../foundation/hooks.ts";
import { findByPrefix } from "../../foundation/search.ts";
import { Floating } from "./Floating.tsx";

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
  const list = useRef<HTMLDivElement>(null);
  const typed = useTypeahead();
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);

  useEffect(() => {
    if (open) list.current?.querySelectorAll<HTMLElement>("[data-menu-item]")[active]?.focus();
  }, [open, active]);

  const show = (last: boolean) => {
    const chosen = entries.findIndex((entry) => entry.checked);
    setActive(chosen >= 0 ? chosen : last ? entries.length - 1 : 0);
    setOpen(true);
  };
  const hide = () => {
    setOpen(false);
    trigger.current?.focus();
  };
  const choose = (entry: MenuEntry) => {
    if (entry.disabled) return;
    // 先把焦点还给触发按钮，动作里若另有安排再移走
    hide();
    entry.onSelect();
  };

  const onListKey = (event: KeyboardEvent) => {
    const count = entries.length;
    if (event.key === "ArrowDown") setActive((active + 1) % count);
    else if (event.key === "ArrowUp") setActive((active - 1 + count) % count);
    else if (event.key === "Home") setActive(0);
    else if (event.key === "End") setActive(count - 1);
    else if (event.key === "Tab") {
      setOpen(false);
      trigger.current?.focus();
      return;
    } else if (event.key.length === 1 && event.key !== " " && !event.ctrlKey && !event.metaKey) {
      const found = findByPrefix(entries, active, typed(event.key), (entry) => entry.label);
      if (found >= 0) setActive(found);
      return;
    } else return;
    event.preventDefault();
  };

  const opener = {
    ref: trigger, disabled, tabIndex, "aria-haspopup": "menu", "aria-expanded": open, "aria-controls": open ? id : undefined,
    onClick: () => (open ? hide() : show(false)),
    onKeyDown: (event: KeyboardEvent) => {
      if (open || (event.key !== "ArrowDown" && event.key !== "ArrowUp")) return;
      event.preventDefault();
      event.stopPropagation();
      show(event.key === "ArrowUp");
    },
  } as const;

  return (
    <>
      {icon
        ? <IconButton {...opener} size={size} icon={icon} label={label} hint={title} />
        : <button {...opener} type="button" className={className} aria-label={label} title={title ?? label}>{children}</button>}
      <Floating
        open={open}
        anchor={trigger}
        align={align}
        className="du-workspace-menu"
        onClose={(reason) => (reason === "escape" ? hide() : setOpen(false))}
      >
        <div ref={list} id={id} role="menu" aria-label={label} onKeyDown={onListKey}>
          {entries.map((entry, index) => (
            <div key={entry.id} role="none">
              {entry.divider && index > 0 && <div className="du-workspace-menu-divider" role="separator" />}
              <button
                type="button"
                data-menu-item=""
                role={entry.checked === undefined ? "menuitem" : "menuitemradio"}
                aria-checked={entry.checked}
                aria-disabled={entry.disabled || undefined}
                tabIndex={-1}
                className="du-workspace-menu-item"
                data-danger={entry.danger || undefined}
                onPointerMove={() => index !== active && setActive(index)}
                onClick={() => choose(entry)}
              >
                {entry.icon && <span className="du-workspace-menu-icon">{renderIcon(entry.icon, 14)}</span>}
                <span className="du-workspace-menu-text">
                  <span>{entry.label}</span>
                  {entry.hint && <small>{entry.hint}</small>}
                </span>
                {entry.checked && <Icon name="check" size={14} className="du-workspace-menu-check" />}
              </button>
            </div>
          ))}
        </div>
      </Floating>
    </>
  );
}
