import type { RootProps } from "../../foundation/utils.ts";
import {
  createContext, useContext, useEffect, useId, useMemo, useRef, useState,
  type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactElement, type ReactNode, type RefObject,
} from "react";
import { useTypeahead } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { drawIcon, type IconLike } from "../core/icon";
import { composing, isMac, stride } from "../core/keys";
import { useSize } from "../core/labels";
import type { DismissReason } from "../core/Layers";
import { ariaShortcut, Shortcut } from "../../foundation/Shortcut.tsx";
import { heading, type Align, type Anchor, type Box, type Side } from "../core/position";
import { cx, useControlled, useEvent, useSlot, type Size } from "../core/react";
import { startsWith } from "../core/search";
import { Floating } from "./Floating";
import "../core/tokens.css";
import "./menu.css";

interface Level {
  close: (reason: DismissReason) => void;
  panel: RefObject<HTMLDivElement | null>;
  /** The submenu that stands open, by its id. */
  sub: string | null;
  open: (id: string | null) => void;
  /** Where the pointer left the submenu's own item, and the panel it may be on its way to. */
  way: RefObject<{ x: number; y: number; panel: () => HTMLElement | null } | null>;
  /** To the next menu of a menu bar. */
  aside?: (by: 1 | -1) => void;
}
const Within = createContext<Level | null>(null);
const useLevel = () => {
  const level = useContext(Within);
  if (!level) throw new Error("A menu item belongs inside a Menu, ContextMenu or Menubar.");
  return level;
};

/** The items the keyboard walks. One that cannot be used but says why is walked too, so the reason is found. */
const itemsOf = (panel: HTMLElement | null) => panel ? [...panel.querySelectorAll<HTMLElement>('[data-du-nav-item]:not([aria-disabled="true"]:not([data-reason]))')] : [];
const words = (item: HTMLElement) => item.querySelector("[data-du-nav-words]")?.textContent ?? item.textContent;

type Entering = "first" | "last" | "panel" | "none";

interface PanelProps {
  open: boolean;
  close: (reason: DismissReason) => void;
  anchor: () => Anchor;
  anchors?: () => (Element | null | undefined)[];
  from?: () => Element | null | undefined;
  returnTo?: () => HTMLElement | null | undefined;
  entering: Entering;
  /** What a chosen item closes: the whole of it, from the first menu down. */
  root: (reason: DismissReason) => void;
  back?: () => void;
  aside?: (by: 1 | -1) => void;
  panel: RefObject<HTMLDivElement | null>;
  id?: string;
  label?: string;
  labelledBy?: string;
  side?: Side;
  align?: Align;
  gap?: number;
  offset?: number;
  size: Size;
  matchWidth?: boolean;
  className?: string;
  children: ReactNode;
}

function MenuPanel({ open, close, entering, root, back, aside, panel, label, labelledBy, className, children, ...rest }: PanelProps) {
  const [sub, setSub] = useState<string | null>(null), way = useRef<{ x: number; y: number; panel: () => HTMLElement | null } | null>(null);
  const typed = useTypeahead();
  if (!open && sub) setSub(null);
  const leave = useEvent(root), across = useEvent((by: 1 | -1) => aside?.(by)), beside = !!aside;
  const level = useMemo<Level>(() => ({ close: leave, panel, sub, open: setSub, way, aside: beside ? across : undefined }), [leave, panel, sub, across, beside]);

  // A menu left open behind another window would answer the first press on the way back.
  useEffect(() => {
    if (!open || back) return;
    const gone = () => leave("gone");
    window.addEventListener("blur", gone);
    return () => window.removeEventListener("blur", gone);
  }, [open, back, leave]);

  const press = (event: KeyboardEvent<HTMLDivElement>) => {
    const own = panel.current;
    // Keys in a submenu come up through React, not through the page.
    if (!own?.contains(event.target as Node) || event.defaultPrevented || composing(event) && event.key !== "Process") return;
    const all = itemsOf(own), at = all.indexOf(document.activeElement as HTMLElement);
    if (event.key === "Tab") { event.preventDefault(); root("tab"); return; }
    if (event.key === "ArrowLeft") {
      if (back) back(); else if (aside) aside(-1); else return;
      event.preventDefault();
      return;
    }
    if (event.key === "ArrowRight" && aside) { event.preventDefault(); aside(1); return; }
    const next = stride(event.key, at, all.length);
    if (next !== null) { event.preventDefault(); all[next]?.focus(); all[next]?.scrollIntoView({ block: "nearest" }); return; }
    const letter = event.key.length === 1 ? event.key : event.key === "Process" ? event.nativeEvent.code.replace(/^Key/, "").toLowerCase() : "";
    if (letter.length !== 1 || event.ctrlKey || event.metaKey || event.altKey) return;
    if (letter === " " && !typed.typing()) return;
    const found = startsWith(typed(letter), all.map(words), at);
    event.preventDefault();
    all[found]?.focus();
  };

  return <Floating {...rest} ref={panel} open={open} onDismiss={close} role="menu" className={cx("du-navigation-menu", className)} leave
    focus={entering === "none" ? "none" : node => entering === "panel" ? node
      : node.querySelector<HTMLElement>('[data-du-nav-item][data-current]:not([aria-disabled="true"])') ?? itemsOf(node).at(entering === "last" ? -1 : 0)}
    panel={{
      onKeyDown: press, "aria-label": label, "aria-labelledby": label ? undefined : labelledBy, "aria-orientation": "vertical",
      onContextMenu: event => event.preventDefault(),
      // Off the items nothing is chosen, unless a submenu stands open and the pointer is going there.
      onPointerLeave: event => { if (event.pointerType !== "touch" && !sub && panel.current?.contains(document.activeElement)) panel.current.focus({ preventScroll: true }); },
    }}><Within value={level}>{children}</Within></Floating>;
}

export interface MenuProps {
  trigger: ReactElement;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean, reason: DismissReason) => void;
  /** The menu's name. Its trigger's own words when left out. */
  label?: string;
  side?: Side;
  align?: Align;
  matchWidth?: boolean;
  size?: Size;
  className?: string;
  /** Items, or a list of them as data. */
  children?: ReactNode;
  entries?: MenuEntryList;
}

/** A control that is busy or cannot be used opens nothing. */
const idle = ({ currentTarget }: { currentTarget: EventTarget }) => currentTarget instanceof Element && currentTarget.matches(':disabled, [aria-disabled="true"], [aria-busy="true"]');

/** What a control needs to open a menu: a press with the pointer opens at once, and arrows open with the first or the last item chosen. */
function useOpener(open: boolean, change: (open: boolean, entering: Entering) => void) {
  const handled = useRef(false);
  return {
    onPointerDown: (event: PointerEvent) => {
      handled.current = false;
      if (event.button !== 0 || event.ctrlKey || event.pointerType === "touch" || idle(event)) return;
      handled.current = true;
      // The press would give the focus to the control right after the menu took it.
      event.preventDefault();
      change(!open, "panel");
    },
    onClick: (event: MouseEvent) => {
      if (handled.current && event.detail) { handled.current = false; return; }
      if (idle(event)) return;
      change(!open, event.detail ? "panel" : "first");
    },
    onKeyDown: (event: KeyboardEvent) => {
      handled.current = false;
      if (composing(event) || idle(event) || event.key !== "ArrowDown" && event.key !== "ArrowUp") return;
      event.preventDefault();
      event.stopPropagation();
      change(true, event.key === "ArrowUp" ? "last" : "first");
    },
  };
}

/** Acts that open beside a control. */
export function Menu({ trigger, open: held, defaultOpen = false, onOpenChange, label, side = "bottom", align = "start", matchWidth, size, className, children, entries }: MenuProps) {
  const own = useSize(size), id = useId(), anchor = useRef<HTMLElement>(null), panel = useRef<HTMLDivElement>(null);
  const reason = useRef<DismissReason>("trigger"), [entering, setEntering] = useState<Entering>("first");
  const [open, setOpen] = useControlled(held, defaultOpen, next => onOpenChange?.(next, reason.current));
  const close = useEvent((why: DismissReason) => { reason.current = why; setOpen(false); });
  const opener = useOpener(open, (next, how) => { reason.current = "trigger"; setEntering(how); setOpen(next); });
  const slot = useSlot(trigger, {
    ...opener, id: (trigger.props as { id?: string }).id ?? id + "-trigger", "aria-haspopup": "menu", "aria-expanded": open, "aria-controls": open ? id : undefined,
    "data-state": open ? "open" : "closed",
  }, anchor);
  return <>{slot}
    <MenuPanel open={open} close={close} root={close} entering={entering} anchor={() => anchor.current} anchors={() => [anchor.current]} returnTo={() => anchor.current}
      panel={panel} id={id} label={label} labelledBy={(trigger.props as { id?: string }).id ?? id + "-trigger"} side={side} align={align} size={own} matchWidth={matchWidth}
      className={className}>{entries ? <MenuEntries entries={entries} /> : children}</MenuPanel>
  </>;
}

/** Where a menu opens: beside an element or a box, or at a point. */
export type MenuPlace = Box | Element | { x: number; y: number };

export interface MenuAtProps extends Pick<RootProps, "className"> {
  /** Null keeps it closed. */
  at: MenuPlace | null;
  onClose: (reason: DismissReason) => void;
  label?: string;
  /** Whether the keyboard asked for it: then its first item is chosen at once. */
  keyed?: boolean;
  from?: () => Element | null | undefined;
  align?: Align;
  size?: Size;
  children?: ReactNode;
  entries?: MenuEntryList;
}

/** A menu at a place, held by the caller. One of these serves a list of a thousand rows. */
export function MenuAt({ at, onClose, label, keyed, from, align = "start", size, children, entries, className }: MenuAtProps) {
  const own = useSize(size), panel = useRef<HTMLDivElement>(null);
  const kept = useRef({ at, children, entries });
  // What it showed stays while it goes.
  if (at) kept.current = { at, children, entries };
  const { current } = kept, point = current.at != null && !("getBoundingClientRect" in current.at), gone = useEvent(() => onClose("gone"));
  // A pointer's menu belongs to what lies under that point. When that scrolls away, the menu would speak of something else.
  useEffect(() => {
    if (!at || "getBoundingClientRect" in at) return;
    const under = document.elementsFromPoint(at.x, at.y).find(node => !node.closest("[data-du-nav-host]"));
    const scrolled = ({ target }: Event) => { if (target instanceof Node && under && target.contains(under)) gone(); };
    window.addEventListener("scroll", scrolled, { capture: true, passive: true });
    window.addEventListener("resize", gone);
    return () => { window.removeEventListener("scroll", scrolled, { capture: true }); window.removeEventListener("resize", gone); };
  }, [at, gone]);
  // Pressed again, the control it opened beside closes it, and does not hear that as a call for another.
  const beside = at && "getBoundingClientRect" in at ? at : null, again = useEvent(() => onClose("trigger"));
  useEffect(() => {
    if (!beside) return;
    const press = (event: Event) => { if (!(event.target instanceof Node) || !beside.contains(event.target)) return; event.preventDefault(); event.stopPropagation(); again(); };
    window.addEventListener("click", press, true);
    return () => window.removeEventListener("click", press, true);
  }, [beside, again]);
  return <MenuPanel className={className} open={!!at} anchors={() => [beside]} close={onClose} root={onClose} entering={keyed ? "first" : "panel"} anchor={() => { const to = kept.current.at; return to && !("getBoundingClientRect" in to) && !("width" in to) ? { ...to, width: 0, height: 0 } : to; }} from={from} panel={panel} label={label}
    side="bottom" align={align} gap={point ? 2 : 6} offset={point ? 2 : 0} size={own}>
    {current.entries ? <MenuEntries entries={current.entries} /> : current.children}
  </MenuPanel>;
}

/** Where a call for a menu came from: the pointer's place, or the element itself when the keyboard asked. */
export function menuPlace(event: MouseEvent): { at: Box | Element; keyed: boolean } {
  const { nativeEvent } = event, touch = (nativeEvent as globalThis.PointerEvent).pointerType === "touch";
  if (event.button === 2 || event.ctrlKey || touch) return { at: { x: event.clientX, y: event.clientY, width: 0, height: 0 }, keyed: false };
  return { at: event.target as Element, keyed: true };
}

export interface ContextMenuProps {
  label?: string;
  size?: Size;
  disabled?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** The items. A function is asked each time it opens. */
  menu?: ReactNode | (() => ReactNode);
  entries?: MenuEntryList | (() => MenuEntryList);
  /** The one element it belongs to. */
  children: ReactElement;
}

/** The menu of an element, for the second button, Shift F10 and a long press. */
export function ContextMenu({ label, size, disabled, onOpenChange, menu, entries, children }: ContextMenuProps) {
  const [place, setPlace] = useState<{ at: Box | Element; keyed: boolean } | null>(null), target = useRef<HTMLElement>(null);
  const slot = useSlot(children, {
    onContextMenu: (event: MouseEvent) => {
      if (disabled || !target.current?.contains(event.target as Node)) return;
      event.preventDefault();
      setPlace(menuPlace(event));
      onOpenChange?.(true);
    },
    "data-menu-open": place ? "" : undefined,
  }, target);
  return <>{slot}
    <MenuAt at={place?.at ?? null} keyed={place?.keyed} label={label} size={size} from={() => target.current} onClose={() => { setPlace(null); onOpenChange?.(false); }}
      entries={place ? typeof entries === "function" ? entries() : entries : undefined}>{place ? typeof menu === "function" ? menu() : menu : null}</MenuAt>
  </>;
}

export interface MenuItemProps extends Pick<RootProps, "className" | "style"> {
  children: ReactNode;
  icon?: IconLike;
  description?: ReactNode;
  shortcut?: string;
  end?: ReactNode;
  danger?: boolean;
  disabled?: boolean;
  /** Why it cannot be used now. It is told in place of the description, and the keyboard still comes by. */
  disabledReason?: string;
  href?: string;
  /** Keep the menu open after it is chosen. Preventing the default in `onSelect` does the same. */
  keepOpen?: boolean;
  onSelect?: (event: MouseEvent) => void;
}

function useItem(off: boolean | undefined, reason?: string) {
  const level = useLevel(), wait = useRef<ReturnType<typeof setTimeout>>(undefined), disabled = off && !reason;
  useEffect(() => () => clearTimeout(wait.current), []);
  const take = (node: HTMLElement) => {
    level.way.current = null;
    if (document.activeElement !== node) node.focus({ preventScroll: true });
  };
  return {
    level, take,
    pointer: {
      onPointerMove: (event: PointerEvent<HTMLElement>) => {
        if (event.pointerType === "touch") return;
        const node = event.currentTarget, way = level.way.current, to = way?.panel();
        clearTimeout(wait.current);
        // Going slantwise to an open submenu crosses its neighbours. They wait until the pointer comes to rest.
        if (way && to && level.sub && heading(way, { x: event.clientX, y: event.clientY }, to.getBoundingClientRect())) {
          wait.current = setTimeout(() => { if (node.matches(":hover")) take(disabled ? level.panel.current ?? node : node); }, 180);
          return;
        }
        if (disabled) level.panel.current?.focus({ preventScroll: true }); else take(node);
      },
      onPointerLeave: () => clearTimeout(wait.current),
    },
  };
}

const Body = ({ mark, icon, children, description, end }: { mark?: ReactNode; icon?: IconLike; children: ReactNode; description?: ReactNode; end?: ReactNode }) => <>
  {mark !== undefined && <span className="du-navigation-menu-mark">{mark}</span>}
  {icon && <span className="du-navigation-menu-icon">{drawIcon(icon)}</span>}
  <span className="du-navigation-menu-text"><span data-du-nav-words="">{children}</span>{description && <span className="du-navigation-menu-detail">{description}</span>}</span>
  {end && <span className="du-navigation-menu-trailing">{end}</span>}
</>;

export function MenuItem({ children, icon, description, shortcut, end, danger, disabledReason, disabled = !!disabledReason, href, keepOpen, onSelect, className, style }: MenuItemProps) {
  const { level, pointer } = useItem(disabled, disabledReason);
  const shared = {
    ...pointer, role: "menuitem", tabIndex: -1, "data-du-nav-item": "", "data-danger": danger ? "" : undefined, "aria-disabled": disabled || undefined, "data-reason": disabledReason ? "" : undefined,
    "aria-keyshortcuts": ariaShortcut(shortcut), className: cx("du-navigation-menu-item", className),
    onClick: (event: MouseEvent) => {
      if (disabled) { event.preventDefault(); return; }
      onSelect?.(event);
      if (!keepOpen && (href || !event.defaultPrevented)) level.close("select");
    },
  };
  const body = <Body icon={icon} description={disabledReason ?? description} end={end ?? (shortcut && <Shortcut keys={shortcut} plain />)}>{children}</Body>;
  return href ? <a style={style} {...shared} href={disabled ? undefined : href}>{body}</a> : <button style={style} type="button" {...shared}>{body}</button>;
}

export interface MenuCheckItemProps extends Omit<MenuItemProps, "onSelect" | "href" | "danger">, Pick<RootProps<HTMLButtonElement>, "style" | "ref"> {
  checked: boolean | "mixed";
  onChange?: (checked: boolean) => void;
}

export function MenuCheckItem({ checked, onChange: onCheckedChange, children, icon, description, shortcut, end, disabledReason, disabled = !!disabledReason, keepOpen, className, style, ref }: MenuCheckItemProps) {
  const { level, pointer } = useItem(disabled, disabledReason);
  return <button style={style} ref={ref} type="button" {...pointer} role="menuitemcheckbox" tabIndex={-1} data-du-nav-item="" aria-checked={checked} aria-disabled={disabled || undefined} data-reason={disabledReason ? "" : undefined}
    className={cx("du-navigation-menu-item", className)}
    onClick={() => { if (disabled) return; onCheckedChange?.(checked !== true); if (!keepOpen) level.close("select"); }}>
    <Body mark={checked === "mixed" ? <Icon name="minus" /> : checked && <Icon name="check" />} icon={icon} description={disabledReason ?? description}
      end={end ?? (shortcut && <Shortcut keys={shortcut} plain />)}>{children}</Body>
  </button>;
}

const Choice = createContext<{ value: string | undefined; choose: (value: string) => void }>({ value: undefined, choose: () => {} });

export interface MenuRadioGroupProps { label?: string; value?: string; onChange?: (value: string) => void; children: ReactNode }

/** One of several. The menu opens with the one in force chosen. */
export function MenuRadioGroup({ label, value, onChange, children }: MenuRadioGroupProps) {
  const choose = useEvent((next: string) => { if (next !== value) onChange?.(next); }), id = useId();
  return <Choice value={useMemo(() => ({ value, choose }), [value, choose])}>
    <div role="group" aria-labelledby={label ? id : undefined}>{label && <div id={id} className="du-navigation-menu-label">{label}</div>}{children}</div>
  </Choice>;
}

export interface MenuRadioItemProps extends Omit<MenuItemProps, "onSelect" | "href" | "danger">, Pick<RootProps<HTMLButtonElement>, "style" | "ref"> { value: string }

export function MenuRadioItem({ value, children, icon, description, shortcut, end, disabledReason, disabled = !!disabledReason, keepOpen, className, style, ref }: MenuRadioItemProps) {
  const { level, pointer } = useItem(disabled, disabledReason), group = useContext(Choice), on = group.value === value;
  return <button style={style} ref={ref} type="button" {...pointer} role="menuitemradio" tabIndex={-1} data-du-nav-item="" data-current={on ? "" : undefined} aria-checked={on} aria-disabled={disabled || undefined} data-reason={disabledReason ? "" : undefined}
    className={cx("du-navigation-menu-item", className)} onClick={() => { if (disabled) return; group.choose(value); if (!keepOpen) level.close("select"); }}>
    <Body mark={on && <Icon name="check" />} icon={icon} description={disabledReason ?? description} end={end ?? (shortcut && <Shortcut keys={shortcut} plain />)}>{children}</Body>
  </button>;
}

export const MenuSeparator = () => <div role="separator" className="du-navigation-menu-separator" />;

export function MenuSection({ label, children, className, style, ref }: { label: ReactNode; children: ReactNode } & RootProps) {
  const id = useId();
  return <div className={className} style={style} ref={ref} role="group" aria-labelledby={id}><div id={id} className="du-navigation-menu-label">{label}</div>{children}</div>;
}

export interface MenuSubProps { label: ReactNode; icon?: IconLike; description?: ReactNode; disabled?: boolean; children?: ReactNode; entries?: MenuEntryList }

/** A menu inside a menu. It opens for a resting pointer, a press, or the arrow that points at it. */
export function MenuSub({ label, icon, description, disabled, children, entries }: MenuSubProps) {
  const { level, take } = useItem(disabled), id = useId(), item = useRef<HTMLButtonElement>(null), panel = useRef<HTMLDivElement>(null);
  const size = useSize(), wait = useRef<ReturnType<typeof setTimeout>>(undefined), [entering, setEntering] = useState<Entering>("none"), open = level.sub === id;
  useEffect(() => () => clearTimeout(wait.current), []);
  const enter = () => {
    clearTimeout(wait.current);
    if (open) { itemsOf(panel.current)[0]?.focus(); return; }
    setEntering("first");
    level.open(id);
  };
  const shut = () => { level.way.current = null; level.open(null); };
  return <>
    <button ref={item} type="button" role="menuitem" tabIndex={-1} data-du-nav-item="" className="du-navigation-menu-item" aria-haspopup="menu" aria-expanded={open}
      aria-controls={open ? id : undefined} aria-disabled={disabled || undefined}
      onPointerMove={event => {
        if (event.pointerType === "touch" || disabled) return;
        const node = event.currentTarget, way = level.way.current, to = way?.panel();
        const passing = !open && !!level.sub && !!way && !!to && heading(way, { x: event.clientX, y: event.clientY }, to.getBoundingClientRect());
        if (!passing && (!open || !panel.current?.contains(document.activeElement))) take(node);
        if (open || wait.current) return;
        wait.current = setTimeout(() => {
          wait.current = undefined;
          if (!node.matches(":hover")) return;
          take(node);
          setEntering("none");
          level.open(id);
        }, passing ? 220 : 110);
      }}
      onPointerLeave={event => {
        clearTimeout(wait.current);
        wait.current = undefined;
        if (open) level.way.current = { x: event.clientX, y: event.clientY, panel: () => panel.current };
      }}
      onClick={event => { if (disabled) return; if (event.detail) { clearTimeout(wait.current); wait.current = undefined; setEntering("panel"); level.open(id); } else enter(); }}
      onKeyDown={event => { if (event.key === "ArrowRight" && !disabled && !composing(event)) { event.preventDefault(); enter(); } }}>
      <Body icon={icon} description={description} end={<Icon name="chevronRight" />}>{label}</Body>
    </button>
    <MenuPanel open={open} close={shut} root={level.close} back={shut} aside={level.aside ? by => { if (by > 0) level.aside?.(by); } : undefined} entering={entering}
      anchor={() => item.current} anchors={() => [item.current]} returnTo={() => item.current} panel={panel} id={id} label={typeof label === "string" ? label : undefined}
      side="right" align="start" gap={2} offset={-5} size={size}>{entries ? <MenuEntries entries={entries} /> : children}</MenuPanel>
  </>;
}

/** One thing that can be done. */
export interface MenuAction {
  type?: "item";
  id: string;
  label: string;
  icon?: IconLike;
  description?: ReactNode;
  shortcut?: string;
  danger?: boolean;
  disabled?: boolean;
  disabledReason?: string;
  /** Present, it is a box to tick. */
  checked?: boolean;
  keepOpen?: boolean;
  onSelect?: () => void;
  /** A menu inside this one. */
  entries?: MenuEntryList;
}

export type MenuEntry =
  | MenuAction
  /** One of several, the one in force marked. */
  | { type: "choice"; id: string; label?: string; value: string | undefined; options: readonly MenuOption[]; onChange: (value: string) => void }
  | { type: "separator" }
  | { type: "label"; label: ReactNode };

export interface MenuOption<T extends string = string> { value: T; label: string; description?: ReactNode; icon?: IconLike; disabledReason?: string }

/** An item can be left out in place: `canDelete && { … }`. */
export type MenuEntryList = readonly (MenuEntry | false | null | undefined)[];

/** Whether anything in it can be done. A list of lines and headings is not worth a button. */
export const hasActions = (entries: MenuEntryList | undefined): boolean => !!entries?.some(entry => entry && entry.type !== "separator" && entry.type !== "label");

/** Entries whose caller hears which was chosen, whatever each does itself. */
export const listening = (entries: MenuEntryList, onPick: (action: MenuAction) => void): MenuEntryList => entries.map(entry => !entry || entry.type && entry.type !== "item" ? entry
  : { ...entry, onSelect: () => { entry.onSelect?.(); onPick(entry); }, entries: entry.entries && listening(entry.entries, onPick) });

/** Items given as data. Lines that would stand first, last or twice are left out, so a caller can leave items away freely. */
export function MenuEntries({ entries }: { entries: MenuEntryList }) {
  const all = entries.filter((entry): entry is MenuEntry => !!entry);
  return <>{all.map((entry, at) => {
    if (entry.type === "separator") {
      const more = all.slice(at + 1).some(next => next.type !== "separator");
      return at > 0 && more && all[at - 1]?.type !== "separator" ? <MenuSeparator key={at} /> : null;
    }
    if (entry.type === "label") return <div key={at} className="du-navigation-menu-label">{entry.label}</div>;
    if (entry.type === "choice") return <MenuRadioGroup key={entry.id} label={entry.label} value={entry.value} onChange={entry.onChange}>
      {entry.options.map(option => <MenuRadioItem key={option.value} value={option.value} icon={option.icon} description={option.description} disabledReason={option.disabledReason}>{option.label}</MenuRadioItem>)}
    </MenuRadioGroup>;
    const { id, label, icon, description, shortcut, danger, disabledReason, disabled = !!disabledReason, checked, keepOpen, onSelect, entries: inner } = entry;
    if (inner) return <MenuSub key={id} label={label} icon={icon} description={description} disabled={disabled} entries={inner} />;
    return checked === undefined
      ? <MenuItem key={id} icon={icon} description={description} shortcut={shortcut} danger={danger} disabled={disabled} disabledReason={disabledReason} keepOpen={keepOpen} onSelect={() => onSelect?.()}>{label}</MenuItem>
      : <MenuCheckItem key={id} icon={icon} description={description} shortcut={shortcut} disabled={disabled} disabledReason={disabledReason} keepOpen={keepOpen} checked={checked} onChange={() => onSelect?.()}>{label}</MenuCheckItem>;
  })}</>;
}

interface Bar { open: string | null; entering: Entering; show: (id: string | null, entering?: Entering) => void; beside: (id: string, by: 1 | -1) => void }
const InBar = createContext<Bar | null>(null);

export interface MenubarProps { label: string; size?: Size; className?: string; children: ReactNode }

/** The menus of a window, side by side. Once one is open, passing over another opens that one instead. */
export function Menubar({ label, size, className, children }: MenubarProps) {
  const own = useSize(size), [open, setOpen] = useState<string | null>(null), [entering, setEntering] = useState<Entering>("panel"), root = useRef<HTMLDivElement>(null);
  const names = () => [...root.current?.querySelectorAll<HTMLElement>("[data-du-nav-bar]") ?? []].filter(node => node.getAttribute("aria-disabled") !== "true");
  const show = useEvent((id: string | null, how: Entering = "panel") => { setEntering(how); setOpen(id); });
  const beside = useEvent((id: string, by: 1 | -1) => {
    const all = names(), next = all[(all.findIndex(node => node.dataset.duNavBar === id) + by + all.length) % all.length];
    if (next) show(next.dataset.duNavBar!, "first");
  });
  const bar = useMemo<Bar>(() => ({ open, entering, show, beside }), [open, entering, show, beside]);
  useEffect(() => {
    // Alt with a menu's letter, as Windows has it. A Mac writes marks with that key.
    if (isMac()) return;
    const key = (event: globalThis.KeyboardEvent) => {
      if (!event.altKey || event.ctrlKey || event.metaKey || composing(event) || event.defaultPrevented || !root.current?.getClientRects().length || root.current.closest("[inert]")) return;
      const found = names().find(node => node.dataset.letter && node.dataset.letter === event.key.toLowerCase());
      if (!found) return;
      event.preventDefault();
      show(found.dataset.duNavBar!, "first");
    };
    window.addEventListener("keydown", key);
    return () => window.removeEventListener("keydown", key);
  }, [show]);
  return <InBar value={bar}>
    <div ref={root} role="menubar" aria-label={label} data-size={own} className={cx("du-navigation-scope du-navigation-menubar", className)}
      onKeyDown={event => {
        if (!root.current?.contains(event.target as Node) || composing(event)) return;
        const all = names(), next = stride(event.key, all.indexOf(event.target as HTMLElement), all.length, { orientation: "horizontal" });
        if (next !== null) { event.preventDefault(); all[next]?.focus(); }
      }}>{children}</div>
  </InBar>;
}

export interface MenubarMenuProps {
  label: string;
  /** The letter Alt opens it with. */
  letter?: string;
  showLetter?: boolean;
  disabled?: boolean;
  children?: ReactNode;
  entries?: MenuEntryList;
}

export function MenubarMenu({ label, letter, showLetter = true, disabled, children, entries }: MenubarMenuProps) {
  const bar = useContext(InBar), id = useId(), anchor = useRef<HTMLButtonElement>(null), panel = useRef<HTMLDivElement>(null), size = useSize();
  if (!bar) throw new Error("MenubarMenu belongs inside a Menubar.");
  const open = bar.open === id;
  const opener = useOpener(open, (next, how) => { if (!disabled) bar.show(next ? id : null, how); });
  const shut = () => { if (bar.open === id) bar.show(null); };
  return <>
    <button ref={anchor} type="button" role="menuitem" className="du-navigation-menubar-name" data-du-nav-bar={id} data-letter={letter?.toLowerCase()} aria-haspopup="menu" aria-expanded={open}
      aria-disabled={disabled || undefined} aria-keyshortcuts={letter ? "Alt+" + letter.toUpperCase() : undefined} tabIndex={0} {...opener}
      onPointerEnter={event => { if (event.pointerType !== "touch" && bar.open && !open && !disabled) bar.show(id); }}>
      {label}{letter && showLetter && <span className="du-navigation-menubar-letter" aria-hidden="true">({letter.toUpperCase()})</span>}
    </button>
    <MenuPanel open={open} close={shut} root={shut} aside={by => bar.beside(id, by)} entering={bar.entering} anchor={() => anchor.current} anchors={() => [anchor.current]}
      returnTo={() => anchor.current} panel={panel} label={label} side="bottom" align="start" gap={3} size={size}>{entries ? <MenuEntries entries={entries} /> : children}</MenuPanel>
  </>;
}
