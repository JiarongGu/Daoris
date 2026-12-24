// A menu that opens from a press or where the pointer asked for it.
import { useEffect, useRef, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from "react";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { type IconName, Icon } from "../../foundation/icon.tsx";
import { IconButton, type ButtonSize } from "../../foundation/button.tsx";
import { useTypeahead } from "../../foundation/hooks.ts";
import { enterLayer } from "../../foundation/layers.ts";
import { findByPrefix } from "../../foundation/search.ts";
import { useFloating, type Box, type Placing } from "../core/floating";
import { stride, useLatest } from "../core/hooks";
import { useWords } from "../provider";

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

export interface MenuProps {
  label: string;
  entries: MenuEntry[];
  anchor: () => Box | undefined;
  /** 打开它的按钮，按在上面不算点了别处。 */
  opener?: () => Element | null;
  placing?: Placing;
  from?: "first" | "last";
  /** `back` 为真时，焦点要还给打开菜单的按钮。 */
  onClose: (back: boolean) => void;
}

export function Menu({ label, entries, anchor, opener, placing, from = "first", onClose }: MenuProps) {
  const ref = useFloating<HTMLDivElement>(anchor, placing), latest = useLatest(onClose), by = useLatest(opener), typed = useTypeahead();
  const items = () => [...ref.current?.querySelectorAll<HTMLButtonElement>("button") ?? []];
  useEffect(() => {
    items().at(from === "first" ? 0 : -1)?.focus({ preventScroll: true });
    const left = () => latest.current(false);
    // Escape 由菜单自己接，焦点要还给按钮。
    const leave = enterLayer({ holds: target => !!ref.current?.contains(target) || !!by.current?.()?.contains(target), onOutside: left });
    window.addEventListener("blur", left);
    return () => {
      leave();
      window.removeEventListener("blur", left);
    };
  }, [from, latest, by, ref]);

  const keyed = (event: KeyboardEvent) => {
    const all = items(), at = all.indexOf(document.activeElement as HTMLButtonElement);
    event.stopPropagation();
    if (event.key === "Escape" || event.key === "Tab") { event.preventDefault(); onClose(true); return; }
    const to = stride(event.key, at, all.length, "vertical", true);
    if (to !== undefined) { event.preventDefault(); all[to]?.focus(); return; }
    if (event.key.length !== 1 || event.ctrlKey || event.metaKey || event.altKey || event.key === " ") return;
    all[findByPrefix(entries, at, typed(event.key), entry => entry.label)]?.focus();
  };

  return <div ref={ref} popover="manual" role="menu" aria-label={label} className="du-conversation-menu" onKeyDown={keyed} onContextMenu={event => event.preventDefault()}>
    {entries.map(entry => <button key={entry.id} type="button" tabIndex={-1} role={entry.checked === undefined ? "menuitem" : "menuitemcheckbox"} aria-checked={entry.checked} aria-disabled={entry.disabled ? true : undefined}
      title={entry.disabled} data-danger={entry.danger || undefined} data-apart={entry.apart || undefined} onPointerMove={event => event.currentTarget.focus({ preventScroll: true })}
      onClick={() => { if (!entry.disabled) { onClose(true); entry.onSelect(); } }}>
      {entry.icon ? <Icon name={entry.icon} /> : <span className="du-conversation-menu-gap" />}<span>{entry.label}</span>{entry.keys && <Shortcut keys={entry.keys} plain />}{entry.checked && <Icon name="check" size={14} />}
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
    {open && <Menu label={name} entries={entries} from={open} placing={placing} anchor={() => press.current?.getBoundingClientRect()} opener={() => press.current} onClose={back => { change(); if (back) press.current?.focus(); }} />}
  </>;
}

/** 右键菜单，Shift+F10 和菜单键也能打开。 */
export function useContextMenu(label: string, entries: () => MenuEntry[]): { open: (event: MouseEvent<HTMLElement>) => void; menu: ReactNode } {
  const [at, setAt] = useState<{ box: Box; from: HTMLElement; entries: MenuEntry[] }>();
  const open = (event: MouseEvent<HTMLElement>) => {
    const given = entries(), from = event.currentTarget;
    if (!given.length) return;
    event.preventDefault();
    const box = from.getBoundingClientRect();
    // Asked for from the keyboard there is no pointer, and the row itself is the place.
    setAt({ entries: given, from, box: event.button === 2 ? { left: event.clientX, top: event.clientY, width: 0, height: 0 } : box });
  };
  return { open, menu: at && <Menu label={label} entries={at.entries} anchor={() => at.box} placing={{ gap: 2 }} onClose={back => { setAt(undefined); if (back) at.from.focus(); }} /> };
}
