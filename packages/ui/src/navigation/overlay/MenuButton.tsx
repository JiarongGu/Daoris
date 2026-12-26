import { useState,type MouseEvent,type ReactNode } from "react";
import { Button,IconButton,type ButtonLook } from "../../foundation/Button.tsx";
import type { IconSource } from "../../foundation/Icon.tsx";
import type { RootProps } from "../../foundation/utils.ts";
import { useLabels } from "../core/labels";
import { hasActions,Menu,MenuAt,menuPlace,type MenuAtProps,type MenuEntryList,type MenuOption,type MenuProps } from "./Menu";

export interface MenuButtonProps extends ButtonLook, Pick<MenuProps, "side" | "align" | "open" | "onOpenChange">, RootProps<HTMLButtonElement> {
  /** What it is for. Read out, shown on an icon standing alone, and the menu's own name. */
  label?: string;
  entries: MenuEntryList;
  /** What stands on the button. Left out, it is an icon alone. */
  children?: ReactNode;
  icon?: IconSource;
  /** What stands behind the words. */
  end?: IconSource | false;
  hint?: string;
  disabled?: boolean;
  busy?: boolean;
  tabIndex?: number;
}

/** A button and its menu. With nothing in it that can be done, there is no button either. */
export function MenuButton({ label, entries, children, icon, end = "chevronDown", size = "sm", side, align = children === undefined ? "end" : "start", open, onOpenChange, ...button }: MenuButtonProps) {
  const labels = useLabels(), name = label ?? labels.more;
  if (!hasActions(entries)) return null;
  return <Menu label={name} entries={entries} side={side} align={align} open={open} onOpenChange={onOpenChange} trigger={children === undefined
    ? <IconButton {...button} size={size} icon={icon ?? "more"} label={name} />
    : <Button {...button} size={size} icon={icon} end={end || undefined} aria-label={typeof children === "string" && children !== name ? name + ": " + children : name}>{children}</Button>} />;
}

export interface ChoiceMenuProps<T extends string> extends Omit<MenuButtonProps, "entries" | "children" | "label" | "icon" | "end"> {
  label: string;
  value: T;
  options: readonly MenuOption<T>[];
  onChange: (value: T) => void;
  /** Only this icon stands on the button. */
  iconOnly?: IconSource;
}

/** One of several, on a button that shows the one in force. In a form use Select. */
export function ChoiceMenu<T extends string>({ label, value, options, onChange, iconOnly, variant, ...rest }: ChoiceMenuProps<T>) {
  const now = options.find(option => option.value === value), entries: MenuEntryList = [{ type: "choice", id: "choice", value, options, onChange: next => onChange(next as T) }];
  return iconOnly
    ? <MenuButton {...rest} label={now ? label + ": " + now.label : label} icon={iconOnly} variant={variant} align={rest.align ?? "start"} entries={entries} />
    : <MenuButton {...rest} label={label} icon={now?.icon || undefined} variant={variant} end="chevronUpDown" entries={entries}>{now?.label ?? label}</MenuButton>;
}

/** The menu of a row in a list: give the row `onContextMenu` and draw `menu` beside it. The second button, Shift F10 and a long press ask for it. */
export function useContextMenu(label: string, entries: () => MenuEntryList): { onContextMenu: (event: MouseEvent<HTMLElement>) => void; menu: ReactNode } {
  const [asked, setAsked] = useState<{ at: MenuAtProps["at"]; keyed: boolean; entries: MenuEntryList } | null>(null);
  return {
    onContextMenu: event => {
      const given = entries();
      if (!hasActions(given)) return;
      event.preventDefault();
      event.stopPropagation();
      const { at, keyed } = menuPlace(event);
      setAsked({ at: keyed ? event.currentTarget : at, keyed, entries: given });
    },
    menu: <MenuAt at={asked?.at ?? null} keyed={asked?.keyed} label={label} entries={asked?.entries} onClose={() => setAsked(null)} />,
  };
}
