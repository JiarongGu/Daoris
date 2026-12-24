import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Button, IconButton, type ButtonSize, type ButtonTone, type ButtonVariant } from "../../foundation/button.tsx";
import { useRoving, useTypeahead } from "../../foundation/hooks.ts";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { findByPrefix } from "../../foundation/search.ts";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { cx, isComposing } from "../../foundation/utils.ts";
import { Floating } from "./floating.tsx";

export interface MenuAction {
  id: string;
  label: string;
  icon?: IconSource;
  hint?: string;
  shortcut?: string;
  danger?: boolean;
  /** 单选或多选项的状态；给了就显示勾。 */
  checked?: boolean;
  /** 不能用的原因，会写在这一项下面。 */
  blocked?: string;
  /** 选了之后不关菜单，用于连续勾选。 */
  stay?: boolean;
  onSelect: () => void;
}
export type MenuEntry = MenuAction | { heading: string } | "line" | false | null | undefined;

export interface MenuButtonProps {
  /** 触发按钮的名字，也是菜单的名字。 */
  label: string;
  entries: readonly MenuEntry[];
  /** 不给 children 时是图标按钮。 */
  children?: ReactNode;
  icon?: IconSource;
  trailing?: IconSource | false;
  variant?: ButtonVariant;
  tone?: ButtonTone;
  size?: ButtonSize;
  align?: "start" | "center" | "end";
  disabled?: boolean;
  busy?: boolean;
  className?: string;
}

function Items({ entries, close }: { entries: readonly MenuEntry[]; close: () => void }) {
  const list = useRef<HTMLDivElement>(null);
  const typed = useTypeahead();
  const roving = useRoving({ selector: "[data-item]", orientation: "vertical" });
  useEffect(() => {
    const items = list.current;
    (items?.querySelector<HTMLElement>("[data-item][aria-checked='true']") ?? items?.querySelector<HTMLElement>("[data-item]"))?.focus({ preventScroll: true });
  }, []);
  const type = (event: KeyboardEvent<HTMLDivElement>) => {
    roving(event);
    if (event.defaultPrevented || isComposing(event)) return;
    if (event.key === "Tab") { event.preventDefault(); close(); return; }
    if (event.key.length !== 1 || event.key === " " || event.ctrlKey || event.metaKey || event.altKey) return;
    const items = [...(list.current?.querySelectorAll<HTMLElement>("[data-item]") ?? [])];
    items[findByPrefix(items, items.indexOf(document.activeElement as HTMLElement), typed(event.key), (item) => item.dataset.item)]?.focus();
  };
  return (
    <div ref={list} className="du-context-menu-list" onKeyDown={type}>
      {entries.map((entry, at) => {
        if (!entry) return null;
        if (entry === "line") return <div key={at} role="separator" className="du-context-menu-line" />;
        if ("heading" in entry) return <div key={at} role="presentation" className="du-context-menu-heading">{entry.heading}</div>;
        const choice = entry.checked !== undefined;
        const note = entry.blocked ?? entry.hint;
        return (
          <button key={entry.id} type="button" tabIndex={-1} data-item={entry.label} role={choice ? (entry.stay ? "menuitemcheckbox" : "menuitemradio") : "menuitem"}
            aria-checked={choice ? entry.checked : undefined} aria-disabled={entry.blocked ? true : undefined}
            className={cx("du-context-menu-item", entry.danger && "du-context-menu-danger")}
            onPointerMove={(event) => event.currentTarget.focus({ preventScroll: true })}
            onClick={() => { if (entry.blocked) return; if (!entry.stay) close(); entry.onSelect(); }}>
            {entry.icon && <span className="du-context-menu-icon">{renderIcon(entry.icon, 16)}</span>}
            <span className="du-context-menu-text"><span>{entry.label}</span>{note && <small>{note}</small>}</span>
            {entry.shortcut && <Shortcut keys={entry.shortcut} plain className="du-context-menu-keys" />}
            {choice && <Icon name="check" size={15} className="du-context-menu-check" />}
          </button>
        );
      })}
    </div>
  );
}

/** 按钮加菜单。空菜单不出现。 */
export function MenuButton({ label, entries, children, icon, trailing = "chevronDown", variant, tone, size = "sm", align = "end", disabled, busy, className }: MenuButtonProps) {
  const [open, setOpen] = useState(false);
  const anchor = useRef<HTMLButtonElement>(null);
  if (!entries.some((entry) => entry && entry !== "line" && !("heading" in entry))) return null;
  const shared = {
    ref: anchor, size, tone, disabled, busy, className,
    "aria-haspopup": "menu" as const, "aria-expanded": open,
    onClick: () => setOpen(!open),
    onKeyDown: (event: KeyboardEvent) => { if (event.key === "ArrowDown" && !open) { event.preventDefault(); setOpen(true); } },
  };
  return (
    <>
      {children === undefined
        ? <IconButton {...shared} label={label} icon={icon ?? "more"} variant={variant} />
        : <Button {...shared} aria-label={label} icon={icon} variant={variant} trailing={trailing || undefined}>{children}</Button>}
      {open && <Floating anchor={anchor} onClose={() => setOpen(false)} role="menu" label={label} align={align} takeFocus={false} className="du-context-menu"><Items entries={entries} close={() => setOpen(false)} /></Floating>}
    </>
  );
}

export interface ChoiceOption<T extends string> { value: T; label: string; hint?: string; icon?: IconSource; blocked?: string }
export interface ChoiceProps<T extends string> {
  label: string;
  value: T;
  options: readonly ChoiceOption<T>[];
  onChange: (value: T) => void;
  variant?: ButtonVariant;
  size?: ButtonSize;
  align?: "start" | "end";
  disabled?: boolean;
  /** 只显示图标。 */
  iconOnly?: IconSource;
  className?: string;
}

/** 从几项里选一项，按钮上就是当前这一项。 */
export function Choice<T extends string>({ label, value, options, onChange, variant = "outline", size = "sm", align = "start", disabled, iconOnly, className }: ChoiceProps<T>) {
  const now = options.find((option) => option.value === value);
  return (
    <MenuButton label={now ? `${label}：${now.label}` : label} variant={iconOnly ? "ghost" : variant} size={size} align={align} disabled={disabled} className={className}
      icon={iconOnly ?? now?.icon} trailing="chevronUpDown"
      entries={options.map((option) => ({ id: option.value, label: option.label, hint: option.hint, icon: option.icon, blocked: option.blocked, checked: option.value === value, onSelect: () => onChange(option.value) }))}>
      {iconOnly ? undefined : now?.label ?? label}
    </MenuButton>
  );
}
