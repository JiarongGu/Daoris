import type { RootProps } from "../../foundation/utils.ts";
import { InlineField, type InlineFieldProps } from "../../forms/inputs/Inline.tsx";
import {
  createContext, useContext, useId, useLayoutEffect, useMemo, useRef, useState,
  type CSSProperties, type KeyboardEvent, type MouseEvent, type ReactNode, type RefObject,
} from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { drawIcon, type IconLike } from "../core/icon";
import { composing, stride } from "../core/keys";
import { useLabels, useSize } from "../core/labels";
import { IconButton } from "../../foundation/Button.tsx";
import { Hint } from "../../foundation/Hint.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { cx, useControlled, useEvent, type Size } from "../core/react";
import { useWorkspace } from "../layout/Workspace";
import { Menu, MenuAt, menuPlace, type MenuEntryList } from "../overlay/Menu";
import { Popover } from "../overlay/Popover";
import type { Box } from "../core/position";
import "../core/tokens.css";
import "./sidebar.css";

interface Inside { railed: boolean; stop: string | null; setStop: (id: string | null) => void; size: Size; leave: () => void }
const Within = createContext<Inside>({ railed: false, stop: null, setStop: () => {}, size: "md", leave: () => {} });
const Depth = createContext(0);

export interface SidebarProps {
  label: string;
  header?: ReactNode;
  footer?: ReactNode;
  /** Folded to icons. A `Workspace` says so by itself. */
  railed?: boolean;
  size?: Size;
  className?: string;
  children: ReactNode;
}

const stops = "[data-du-nav-side]";

/** What leads to things. Tab stops in it once, at the place one is; arrows go through it from there. */
export function Sidebar({ label, header, footer, railed: told, size, className, children }: SidebarProps) {
  const own = useSize(size), view = useWorkspace(), railed = told ?? view?.sidebar.railed ?? false, list = useRef<HTMLElement>(null), [stop, setStop] = useState<string | null>(null);
  const leave = useEvent(() => view?.leave());
  const inside = useMemo<Inside>(() => ({ railed, stop, setStop, size: own, leave }), [railed, stop, own, leave]);
  // Something is always the one stop: the place in force, or the first there is.
  useLayoutEffect(() => {
    const root = list.current!;
    if (stop && root.querySelector(`[data-du-nav-side="${CSS.escape(stop)}"]`)) return;
    const next = root.querySelector<HTMLElement>(stops + '[aria-current="page"]') ?? root.querySelector<HTMLElement>(stops);
    if ((next?.dataset.duNavSide ?? null) !== stop) setStop(next?.dataset.duNavSide ?? null);
  });
  const press = (event: KeyboardEvent<HTMLElement>) => {
    const at = event.target as HTMLElement;
    if (event.defaultPrevented || composing(event) || !list.current?.contains(at) || !at.matches(stops) || event.ctrlKey || event.metaKey || event.altKey) return;
    const all = [...list.current.querySelectorAll<HTMLElement>(stops)].filter(node => node.getClientRects().length), next = stride(event.key, all.indexOf(at), all.length, { loop: false, page: 10 });
    if (next !== null) { event.preventDefault(); all[next]?.focus(); return; }
    if (event.key === "ArrowLeft" && at.getAttribute("aria-expanded") !== "true") {
      const above = at.closest("ul")?.closest("li, section")?.querySelector<HTMLElement>(stops);
      if (above && above !== at) { event.preventDefault(); above.focus(); }
    }
  };
  return <Within value={inside}>
    <div className={cx("du-navigation-scope du-navigation-sidebar", className)} data-size={own} data-railed={railed ? "" : undefined}>
      {header && <div className="du-navigation-sidebar-head">{header}</div>}
      <nav ref={list} aria-label={label} className="du-navigation-sidebar-list du-navigation-scroll" onKeyDown={press} onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget)) setStop(null); }}>{children}</nav>
      {footer && <div className="du-navigation-sidebar-foot">{footer}</div>}
    </div>
  </Within>;
}

export interface SidebarSectionProps extends RootProps<HTMLElement> {
  label: string;
  /** Shows a figure after the name. */
  count?: number;
  collapsible?: boolean;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** Beside the name: a button that makes one more. */
  actions?: ReactNode;
  children: ReactNode;
}

export function SidebarSection({ label, count, collapsible, open: held, defaultOpen = true, onOpenChange, actions, children, className, style, ref }: SidebarSectionProps) {
  const { railed, stop, setStop } = useContext(Within), id = useId(), [open, setOpen] = useControlled(held, defaultOpen, onOpenChange);
  const words = <><span className="du-navigation-sidebar-label-words">{label}</span>{count !== undefined && <span className="du-navigation-sidebar-count">{count}</span>}</>;
  return <section style={style} ref={ref} className={cx("du-navigation-sidebar-section", className)} aria-labelledby={id}>
    <div className="du-navigation-sidebar-label" id={id}>
      {railed ? <span className="du-foundation-hidden">{label}</span> : collapsible
        ? <button type="button" className="du-navigation-sidebar-fold" data-du-nav-side={id} tabIndex={stop === id ? 0 : -1} aria-expanded={open} onFocus={() => setStop(id)} onClick={() => setOpen(!open)}
            onKeyDown={event => {
              if (event.key === "ArrowRight" && !open || event.key === "ArrowLeft" && open) { event.preventDefault(); setOpen(!open); }
            }}>{words}<Icon name="chevronRight" className="du-navigation-sidebar-turn" /></button>
        : words}
      {!railed && actions && <span className="du-navigation-sidebar-action">{actions}</span>}
    </div>
    {(open || railed || !collapsible) && <ul className="du-navigation-sidebar-items">{children}</ul>}
  </section>;
}

export interface SidebarItemProps extends RootProps<HTMLLIElement> {
  label: string;
  icon?: IconLike;
  /** A second, quieter line. */
  description?: ReactNode;
  /** At the end of the row: a time, a figure. It gives way to the row's own acts under the pointer. */
  meta?: ReactNode;
  /** How the thing itself stands. Said in words as well as with its mark. */
  state?: "busy" | "attention" | "failed" | "unread";
  stateLabel?: string;
  current?: boolean;
  disabled?: boolean;
  href?: string;
  onSelect?: (event: MouseEvent) => void;
  /** What the second button and the row's own “more” offer. */
  menu?: MenuEntryList | (() => MenuEntryList);
  /** Buttons that show under the pointer, before “more”. */
  actions?: ReactNode;
  /** Its name is being written. The caller holds this, and turns it on from its own menu or when asked by `onRenameStart`. */
  renaming?: boolean;
  /** F2, or a second press on the name. */
  onRenameStart?: () => void;
  onRename?: (next: string) => void;
  onRenameEnd?: () => void;
  checkName?: InlineFieldProps["check"];
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** Items inside this one. */
  children?: ReactNode;
}

const Status = ({ state, label }: { state: NonNullable<SidebarItemProps["state"]>; label?: string }) => <span className="du-navigation-sidebar-state" data-state={state}>
  {state === "busy" ? <Spinner size="xs" /> : null}{label && <span className="du-foundation-hidden">{label}</span>}</span>;

export function SidebarItem({
  label, icon, description, meta, state, stateLabel, current = false, disabled, href, onSelect, menu, actions, renaming, onRenameStart, onRename, onRenameEnd, checkName, open: held, defaultOpen = false, onOpenChange, children, className, style, ref,
}: SidebarItemProps) {
  const labels = useLabels(), { railed, stop, setStop, size, leave } = useContext(Within), depth = useContext(Depth), id = useId(), node = useRef<HTMLElement>(null);
  const [open, setOpen] = useControlled(held, defaultOpen, onOpenChange), [asked, setAsked] = useState<{ at: Box | Element; keyed: boolean } | null>(null), again = useRef(false);
  const branch = children != null, entries = () => typeof menu === "function" ? menu() : menu ?? [];
  const begun = useRef(renaming);
  // The name is written; the row has the focus again.
  useLayoutEffect(() => {
    if (begun.current && !renaming && again.current) node.current?.focus({ preventScroll: true });
    begun.current = renaming;
    again.current = false;
  }, [renaming]);

  const shared = {
    className: "du-navigation-sidebar-item", "data-du-nav-side": id, tabIndex: stop === id ? 0 : -1, "aria-current": current ? "page" as const : undefined, "aria-disabled": disabled || undefined,
    "aria-expanded": branch && !railed ? open : undefined, "data-railed": railed ? "" : undefined, onFocus: () => setStop(id), onDoubleClick: onRenameStart,
    onClick: (event: MouseEvent) => {
      if (disabled) { event.preventDefault(); return; }
      if (branch && !onSelect && !href) { setOpen(!open); return; }
      onSelect?.(event);
      leave();
    },
    onKeyDown: (event: KeyboardEvent) => {
      if (composing(event)) return;
      if (event.key === "F2" && onRenameStart) { event.preventDefault(); onRenameStart(); return; }
      if (!branch || railed) return;
      if (event.key === "ArrowRight" && !open || event.key === "ArrowLeft" && open) { event.preventDefault(); setOpen(!open); }
    },
  };
  const mark = icon ? drawIcon(icon) : (railed ? <span className="du-navigation-sidebar-letter">{[...label.trim()][0]}</span> : null);
  const body = <>
    {mark && <span className="du-navigation-sidebar-icon">{mark}</span>}
    {railed ? <span className="du-foundation-hidden">{label}</span> : <span className="du-navigation-sidebar-words"><span className="du-navigation-sidebar-name" title={label}>{label}</span>{description && <span className="du-navigation-sidebar-detail">{description}</span>}</span>}
    {state && <Status state={state} label={stateLabel} />}
    {!railed && meta != null && <span className="du-navigation-sidebar-meta">{meta}</span>}
  </>;
  const make = (extra?: object) => href
    ? <a {...shared} {...extra} ref={node as RefObject<HTMLAnchorElement | null>} href={disabled ? undefined : href}>{body}</a>
    : <button type="button" {...shared} {...extra} ref={node as RefObject<HTMLButtonElement | null>}>{body}</button>;

  if (railed) return <li style={style} ref={ref} className={cx("du-navigation-sidebar-row", className)} data-active={current ? "" : undefined}>
    {branch ? <Popover side="right" align="start" label={label} flush className="du-navigation-sidebar-flyout" trigger={<Hint content={label} side="right">{make({ onClick: undefined })}</Hint>}>
      {close => <Within value={{ railed: false, stop, setStop, size, leave: () => { close(); leave(); } }}><div className="du-navigation-sidebar-label">{label}</div><ul className="du-navigation-sidebar-items">{children}</ul></Within>}
    </Popover> : <Hint content={label} side="right">{make()}</Hint>}
  </li>;

  return <li style={style} ref={ref} className={cx("du-navigation-sidebar-row", className)}>
    <div className="du-navigation-sidebar-line" data-active={current ? "" : undefined} data-asked={asked ? "" : undefined} style={{ "--_depth": depth } as CSSProperties}
      onContextMenu={event => {
        if (!menu || !event.currentTarget.contains(event.target as Node) || renaming) return;
        event.preventDefault();
        setAsked(menuPlace(event));
      }}>
      {branch && <button type="button" className="du-navigation-sidebar-branch" tabIndex={-1} aria-hidden="true" onClick={() => setOpen(!open)}><Icon name="chevronRight" className="du-navigation-sidebar-turn" data-open={open ? "" : undefined} /></button>}
      {renaming ? <span className="du-navigation-sidebar-item" data-renaming="">{mark && <span className="du-navigation-sidebar-icon">{mark}</span>}
        <InlineField value={label} label={labels.rename} check={checkName} onCommit={next => onRename?.(next)} onClose={byKey => { again.current = byKey; onRenameEnd?.(); }} /></span> : make()}
      {!renaming && (menu || actions) && <span className="du-navigation-sidebar-acts">{actions}
        {menu && <Menu align="start" size={size} label={label} entries={entries()} trigger={<IconButton size="xs" tabIndex={-1} icon="more" label={`${labels.moreActions}：${label}`} hint={labels.moreActions} />} />}
      </span>}
    </div>
    {branch && open && <Depth value={depth + 1}><ul className="du-navigation-sidebar-items">{children}</ul></Depth>}
    {menu && <MenuAt at={asked?.at ?? null} keyed={asked?.keyed} label={label} size={size} from={() => node.current} onClose={() => setAsked(null)} entries={asked ? entries() : undefined} />}
  </li>;
}

/** A button as wide as the sidebar, for the one act at its top. */
export function SidebarAction({ icon, label, shortcut, onSelect, children }: { icon?: IconLike; label: string; shortcut?: string; onSelect?: () => void; children?: ReactNode }) {
  const { railed, leave } = useContext(Within);
  const button = <button type="button" className="du-navigation-sidebar-act" data-railed={railed ? "" : undefined} aria-label={railed ? label : undefined} onClick={() => { onSelect?.(); leave(); }}>
    {icon && <span className="du-navigation-sidebar-icon">{drawIcon(icon)}</span>}{!railed && <span className="du-navigation-sidebar-words">{label}</span>}{!railed && children}</button>;
  return railed || shortcut ? <Hint content={label} shortcut={shortcut} side={railed ? "right" : "bottom"}>{button}</Hint> : button;
}
