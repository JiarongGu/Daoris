// A menu that opens from a press or where the pointer asked for it.
import { useRef, useState, type MouseEvent, type ReactNode } from "react";
import { useMenuFloat, type FloatAnchor } from "../../foundation/float.ts";
import type { PlaceOptions } from "../../foundation/place.ts";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { type IconName, Icon } from "../../foundation/icon.tsx";
import { IconButton, type ButtonSize } from "../../foundation/button.tsx";
import { useWords } from "../provider";
import "../base.css";

export interface MenuEntry {
  id: string;
  label: string;
  icon?: IconName;
  keys?: string;
  danger?: boolean;
  /** 现在不能选的原因。填了就不能选。 */
  disabled?: string;
  checked?: boolean;
  /** 从这里开始新的一组。 */
  apart?: boolean;
  onSelect: () => void;
}

export type Placing = Pick<PlaceOptions, "side" | "align" | "gap">;

export interface MenuProps {
  label: string;
  entries: MenuEntry[];
  anchor: () => FloatAnchor | null | undefined;
  placing?: Placing;
  from?: "first" | "last";
  onClose: () => void;
}

export function Menu({ label, entries, anchor, placing, from, onClose }: MenuProps) {
  const float = useMenuFloat({ anchor, ...placing, from, onClose });
  return <div {...float} role="menu" aria-label={label} className="du-conversation-menu" onContextMenu={event => { event.preventDefault(); event.stopPropagation(); }}>
    {entries.map(entry => <button key={entry.id} type="button" tabIndex={-1} role={entry.checked === undefined ? "menuitem" : "menuitemcheckbox"} aria-checked={entry.checked} aria-disabled={entry.disabled ? true : undefined}
      title={entry.disabled} data-label={entry.label} data-danger={entry.danger || undefined} data-apart={entry.apart || undefined} onPointerMove={event => event.currentTarget.focus({ preventScroll: true })}
      onClick={() => { if (!entry.disabled) { onClose(); entry.onSelect(); } }}>
      {entry.icon ? <Icon name={entry.icon} /> : <span className="du-conversation-menu-gap" />}<span>{entry.label}</span>{entry.keys && <Shortcut keys={entry.keys} plain />}{entry.checked && <Icon name="check" size="sm" />}
    </button>)}
  </div>;
}

/** 三个点。没有可选的内容时不显示。 */
export function MoreMenu({ entries, label, size = "sm", tabIndex, className, placing = { align: "end" }, onOpenChange }: {
  entries: MenuEntry[]; label?: string; size?: ButtonSize; tabIndex?: number; className?: string; placing?: Placing; onOpenChange?: (open: boolean) => void;
}) {
  const words = useWords(), [open, setOpen] = useState<"first" | "last">(), press = useRef<HTMLButtonElement>(null), name = label ?? words.more;
  const change = (next?: "first" | "last") => { setOpen(next); onOpenChange?.(!!next); };
  if (!entries.length) return null;
  return <>
    <IconButton ref={press} size={size} icon="more" label={name} className={className} tabIndex={tabIndex} aria-haspopup="menu" aria-expanded={!!open} onClick={event => { event.stopPropagation(); change(open ? undefined : "first"); }} onKeyDown={event => { if (event.key === "ArrowDown" || event.key === "ArrowUp") { event.preventDefault(); event.stopPropagation(); change(event.key === "ArrowDown" ? "first" : "last"); } }} />
    {open && <Menu label={name} entries={entries} from={open} placing={placing} anchor={() => press.current} onClose={() => change()} />}
  </>;
}

/** 右键菜单，Shift+F10 和菜单键也能打开。 */
export function useContextMenu(label: string, entries: () => MenuEntry[]): { open: (event: MouseEvent<HTMLElement>) => void; menu: ReactNode } {
  const [at, setAt] = useState<{ anchor: () => FloatAnchor; entries: MenuEntry[] }>();
  const open = (event: MouseEvent<HTMLElement>) => {
    const given = entries(), from = event.currentTarget;
    if (!given.length) return;
    event.preventDefault();
    // Asked for from the keyboard there is no pointer, and the row itself is the place.
    const point = event.button === 2 && { x: event.clientX, y: event.clientY };
    setAt({ entries: given, anchor: () => point || from.getBoundingClientRect() });
  };
  return { open, menu: at && <Menu label={label} entries={at.entries} anchor={at.anchor} placing={{ gap: 2 }} onClose={() => setAt(undefined)} /> };
}
