import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useLayoutEffect, useRef, useState, type ButtonHTMLAttributes, type KeyboardEvent, type ReactNode, type Ref } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { Hint } from "../../foundation/hint.tsx";
import { drawIcon, type IconLike } from "../core/icon";
import { composing, isMac, stride } from "../core/keys";
import { controlSize, useLabels, useSize } from "../core/labels";
import { cx, type Size } from "../core/react";
import { ContextMenu, Menu, MenuEntries, type MenuEntry, type MenuEntryList } from "../overlay/Menu";
import "../core/tokens.css";
import "./workspace.css";

export interface TitleBarProps extends RootProps<HTMLElement> {
  /** `windows` draws the three window buttons; `mac` leaves room for the system's own; `web` does neither. */
  platform?: "windows" | "mac" | "web";
  title?: ReactNode;
  start?: ReactNode;
  /** In the middle in place of the title: a search box, for one. */
  center?: ReactNode;
  end?: ReactNode;
  /** False when another window has the focus. */
  active?: boolean;
  maximized?: boolean;
  onMinimize?: () => void;
  onMaximize?: () => void;
  onClose?: () => void;
}

/** The window's own top edge. It is held to move the window, everywhere but on the controls in it. */
export function TitleBar({ platform = isMac() ? "mac" : "windows", title, start, center, end, active = true, maximized = false, onMinimize, onMaximize, onClose, className, style, ref }: TitleBarProps) {
  const labels = useLabels();
  return <header style={style} ref={ref} className={cx("du-navigation-scope du-navigation-titlebar", className)} data-platform={platform} data-idle={active ? undefined : ""} aria-label={labels.titleBar}
    onDoubleClick={event => { if (!(event.target as Element).closest("button, a, input, [data-no-drag]")) onMaximize?.(); }}>
    <div className="du-navigation-titlebar-part">{start}</div>
    <div className="du-navigation-titlebar-middle">{center ?? <span className="du-navigation-titlebar-title">{title}</span>}</div>
    <div className="du-navigation-titlebar-end"><div className="du-navigation-titlebar-part">{end}</div>
    {platform === "windows" && (onMinimize || onMaximize || onClose) && <div className="du-navigation-window-buttons">
      {onMinimize && <WindowButton label={labels.minimize} onClick={onMinimize}><path d="M0 5.5h10" /></WindowButton>}
      {onMaximize && <WindowButton label={maximized ? labels.restore : labels.maximize} onClick={onMaximize}>
        {maximized ? <path d="M2.5 2.5v-1a1 1 0 0 1 1-1h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1h-1M1.5 2.5h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1h-5a1 1 0 0 1-1-1v-5a1 1 0 0 1 1-1Z" /> : <rect x=".5" y=".5" width="9" height="9" rx="1" />}
      </WindowButton>}
      {onClose && <WindowButton label={labels.close} onClick={onClose} close><path d="m.5.5 9 9m0-9-9 9" /></WindowButton>}
    </div>}</div>
  </header>;
}

const WindowButton = ({ label, onClick, close, children }: { label: string; onClick: () => void; close?: boolean; children: ReactNode }) =>
  // Kept out of Tab, as the system's own are.
  <button type="button" className="du-navigation-window-button" data-close={close ? "" : undefined} tabIndex={-1} aria-label={label} onClick={onClick}>
    <svg viewBox="0 0 10 10" fill="none" stroke="currentColor" aria-hidden="true">{children}</svg>
  </button>;

export interface HistoryPlace { id: string; label: string; icon?: IconLike }
export interface HistoryButtonsProps {
  /** Where one has been, oldest first, and which of them is shown. */
  places: readonly HistoryPlace[];
  index: number;
  onNavigate: (index: number) => void;
}

/** Back and forward. The second button, or Shift F10, lists the places on that side. The keys it names are the caller's to listen for. */
export function HistoryButtons({ places, index, onNavigate }: HistoryButtonsProps) {
  const labels = useLabels();
  const side = (way: -1 | 1) => {
    const list = (way < 0 ? places.slice(0, index).reverse() : places.slice(index + 1)).slice(0, 12), label = way < 0 ? labels.back : labels.forward;
    const entries = list.map<MenuEntry>(place => ({ id: place.id + places.indexOf(place), label: place.label, icon: place.icon, onSelect: () => onNavigate(places.indexOf(place)) }));
    return <ContextMenu label={labels.history} disabled={!list.length} entries={entries}>
      <span style={{ display: "contents" }}>
        <IconButton size="sm" icon={way < 0 ? "arrowLeft" : "arrowRight"} label={label} hintSide="bottom" shortcut={isMac() ? way < 0 ? "Mod+[" : "Mod+]" : way < 0 ? "Alt+Left" : "Alt+Right"}
          aria-disabled={!list.length || undefined} onClick={() => onNavigate(index + way)} />
      </span>
    </ContextMenu>;
  };
  return <>{side(-1)}{side(1)}</>;
}

export function StatusBar({ start, end, className, style, ref }: { start?: ReactNode; end?: ReactNode } & RootProps<HTMLElement>) {
  return <footer style={style} ref={ref} className={cx("du-navigation-scope du-navigation-statusbar", className)} aria-label={useLabels().statusBar} data-du-nav-region="" tabIndex={-1}>
    <div className="du-navigation-statusbar-part">{start}</div><div className="du-navigation-statusbar-part">{end}</div>
  </footer>;
}

export interface StatusItemProps extends ButtonHTMLAttributes<HTMLButtonElement> { icon?: IconLike; tone?: "neutral" | "accent" | "danger"; ref?: Ref<HTMLButtonElement> }

/** A fact in the status bar. With something to do on a press it is a button, and otherwise only words. */
export function StatusItem({ icon, tone = "neutral", children, className, onClick, ref, ...rest }: StatusItemProps) {
  const acts = onClick || rest["aria-haspopup"], shared = { className: cx("du-navigation-statusbar-item", className), "data-tone": tone }, body = <>{drawIcon(icon)}{children != null && <span>{children}</span>}</>;
  return acts ? <button type="button" {...rest} {...shared} ref={ref} onClick={onClick}>{body}</button> : <span {...shared} title={rest.title}>{body}</span>;
}

export type ToolbarEntry =
  | { type?: "act"; id: string; label: string; icon?: IconLike; shortcut?: string; onSelect?: () => void; disabled?: boolean; busy?: boolean;
      /** Present, it is on or off. */
      pressed?: boolean;
      /** Its words stand beside its icon. */
      words?: boolean;
      /** Opens these instead of doing something itself. */
      entries?: MenuEntryList;
      /** Never goes into the menu at the end. */
      keep?: boolean }
  | { type: "separator" }
  | { type: "node"; id: string; node: ReactNode };

export interface ToolbarProps extends RootProps { label: string; items: readonly ToolbarEntry[]; orientation?: "horizontal" | "vertical"; size?: Size; }

const keyOf = (item: ToolbarEntry, at: number) => item.type === "separator" ? "line" + at : item.id;

/** Acts in a row, one stop for Tab. Those that no longer fit go into a menu at the end, the last ones first. */
export function Toolbar({ label, items, orientation = "horizontal", size, className, style, ref }: ToolbarProps) {
  const labels = useLabels(), own = useSize(size), root = useRef<HTMLDivElement>(null), widths = useRef(new Map<string, number>());
  const outer = useMergedRef(root, ref);
  const [near, setNear] = useState<string | null>(null), across = orientation === "horizontal";
  const shape = items.map((item, at) => keyOf(item, at) + (item.type === "separator" || item.type === "node" ? "" : item.words ? item.label : "")).join("\n") + own;
  const [fit, setFit] = useState({ shape, count: items.length });
  // Changed items are all drawn once to be measured. That happens before anything is painted.
  if (fit.shape !== shape) setFit({ shape, count: items.length });

  useLayoutEffect(() => {
    const node = root.current!;
    if (!across) return;
    const read = () => {
      for (const child of node.querySelectorAll<HTMLElement>(":scope > [data-tool]")) widths.current.set(child.dataset.tool!, child.offsetWidth + (child.className.endsWith("line") ? 12 : 2));
      const all = items.map((item, at) => widths.current.get(keyOf(item, at)) ?? 32), room = node.clientWidth;
      let used = all.reduce((sum, wide) => sum + wide, 0), count = items.length;
      if (used > room + 2) {
        used += 34;
        while (count > 0 && used > room) {
          const item = items[count - 1]!;
          if (item.type === "node" || item.type !== "separator" && item.keep) break;
          used -= all[--count]!;
        }
      }
      setFit(before => before.shape === shape && before.count === count ? before : { shape, count });
    };
    read();
    const watch = new ResizeObserver(read);
    watch.observe(node);
    return () => watch.disconnect();
  }, [shape, across]);

  const shown = items.slice(0, fit.count), rest = items.slice(fit.count);
  while (shown.at(-1)?.type === "separator") shown.pop();
  const usable = shown.flatMap(item => item.type === "separator" || item.type === "node" || item.disabled ? [] : [item.id]), stop = near && usable.includes(near) ? near : usable[0] ?? "more";
  const press = (event: KeyboardEvent) => {
    if (composing(event) || !root.current?.contains(event.target as Node) || event.defaultPrevented) return;
    const all = [...root.current.querySelectorAll<HTMLElement>("[data-tool-act]")].filter(node => node.getAttribute("aria-disabled") !== "true" && !(node as HTMLButtonElement).disabled);
    const next = stride(event.key, all.indexOf(event.target as HTMLElement), all.length, { orientation });
    if (next === null || !all.includes(event.target as HTMLElement)) return;
    event.preventDefault();
    all[next]?.focus();
  };
  return <div style={style} ref={outer} role="toolbar" aria-label={label} aria-orientation={orientation} data-orientation={orientation} data-size={own} className={cx("du-navigation-scope du-navigation-toolbar", className)} onKeyDown={press}>
    {shown.map((item, at) => {
      const key = keyOf(item, at);
      if (item.type === "separator") return <span key={key} data-tool={key} role="separator" aria-orientation={across ? "vertical" : "horizontal"} className="du-navigation-toolbar-line" />;
      if (item.type === "node") return <span key={key} data-tool={key} className="du-navigation-toolbar-item">{item.node}</span>;
      const shared = { variant: "ghost", size: controlSize[own], busy: item.busy, "aria-pressed": item.pressed, "aria-disabled": item.disabled || undefined, "data-tool-act": "",
        tabIndex: item.id === stop ? 0 : -1, onFocus: () => setNear(item.id), onClick: item.entries ? undefined : item.onSelect } as const, side = across ? "bottom" : "right";
      // An act that came without an icon is known by its words, whatever was asked for.
      const told = !item.words && item.icon ? <IconButton {...shared} icon={item.icon} label={item.label} shortcut={item.shortcut} hintSide={side} />
        : item.shortcut ? <Hint content={item.label} shortcut={item.shortcut} side={side}><Button {...shared} icon={item.icon || undefined} end={item.entries && "chevronDown"}>{item.label}</Button></Hint> : <Button {...shared} icon={item.icon || undefined} end={item.entries && "chevronDown"}>{item.label}</Button>;
      return <span key={key} data-tool={key} className="du-navigation-toolbar-item">{item.entries && !item.disabled ? <Menu trigger={told} label={item.label} size={own}><MenuEntries entries={item.entries} /></Menu> : told}</span>;
    })}
    {rest.some(item => item.type !== "separator") && <Menu align="end" label={labels.more} size={own}
      trigger={<IconButton size={controlSize[own]} icon="more" label={labels.more} data-tool-act="" tabIndex={stop === "more" ? 0 : -1} />}>
      <MenuEntries entries={rest.map<MenuEntry | null>(item => item.type === "separator" ? { type: "separator" } : item.type === "node" ? null
        : { id: item.id, label: item.label, icon: item.icon, shortcut: item.shortcut, disabled: item.disabled || item.busy, checked: item.pressed, entries: item.entries, onSelect: item.onSelect })} />
    </Menu>}
  </div>;
}
