import type { RootProps } from "../../foundation/utils.ts";
import {
  createContext, useContext, useId, useLayoutEffect, useMemo, useRef, useState,
  type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode, type Ref,
} from "react";
import { Ghost } from "../core/Ghost";
import { Icon } from "../../foundation/Icon.tsx";
import { drawIcon, type IconLike } from "../core/icon";
import { composing, stride } from "../core/keys";
import { useLabels, useSize } from "../core/labels";
import { IconButton } from "../../foundation/Button.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { cx, useControlled, useEvent, useMergedRef, type Size } from "../core/react";
import { Menu, MenuAt, menuPlace, MenuItem, type MenuEntryList } from "../overlay/Menu";
import type { Box } from "../core/position";
import "../core/tokens.css";
import "../core/ghost.css";
import { beginDrag, edgeScroll } from "../../foundation/drag.ts";
import "./tabs.css";

export interface TabItem {
  id: string;
  label: string;
  icon?: IconLike;
  /** A figure or a mark after the words. */
  badge?: ReactNode;
  disabled?: boolean;
  /** Whether it can be closed. Every one can when the strip is given `onClose`. */
  closable?: boolean;
  /** Has changes that are not kept yet. Said with a dot where the close button is. */
  dirty?: boolean;
  /** Something is under way in it. */
  busy?: boolean;
  /** More than the label says: a whole path, for one. */
  title?: string;
}

export interface TabStripProps {
  items: readonly TabItem[];
  value: string | null;
  onChange: (id: string) => void;
  label: string;
  /** `line` for the parts of a page, `soft` for a filter or a small panel, `segment` for two to five of a kind, `document` for open things. */
  variant?: "line" | "soft" | "segment" | "document";
  orientation?: "horizontal" | "vertical";
  /** `manual` moves the focus with the arrows and changes only on Enter: for panels that are slow to show. */
  activation?: "auto" | "manual";
  size?: Size;
  /** Every tab as wide as the others, filling the strip. */
  stretch?: boolean;
  onClose?: (id: string) => void;
  /** Lets the tabs be dragged into another order, told as the whole new order. */
  onReorder?: (ids: string[]) => void;
  onAdd?: () => void;
  /** What the second button offers on a tab. */
  menu?: (item: TabItem) => MenuEntryList;
  /** After the last tab, at the far end. */
  end?: ReactNode;
  tabId?: (id: string) => string;
  panelId?: (id: string) => string;
  /** A caller that carries tabs between strips takes the press itself and says where the line stands. */
  onGrab?: (event: PointerEvent<HTMLElement>, item: TabItem) => void;
  marker?: number | null;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<HTMLDivElement>;
}

/** Where in a strip a point falls: the index a tab dropped there would take. The strip is found by `data-du-nav-tab` on its tabs. */
export function tabIndexAt(strip: Element, x: number, y: number, upright = false): number {
  const tabs = [...strip.querySelectorAll("[data-du-nav-tab]")];
  const at = tabs.findIndex(tab => { const box = tab.getBoundingClientRect(); return upright ? y < box.top + box.height / 2 : x < box.left + box.width / 2; });
  return at < 0 ? tabs.length : at;
}

/** A row of tabs and nothing below it. `Tabs` ties one to its panels, `Dock` to its groups. */
export function TabStrip({
  items, value, onChange: onValueChange, label, variant = "line", orientation = "horizontal", activation = "auto", size, stretch, onClose, onReorder, onAdd, menu, end: trailing, tabId, panelId, onGrab, marker: heldMarker,
  className, style, ref,
}: TabStripProps) {
  const labels = useLabels(), own = useSize(size), id = useId(), upright = orientation === "vertical";
  const strip = useRef<HTMLDivElement>(null), merged = useMergedRef(strip, ref), bar = useRef<HTMLSpanElement>(null), refocus = useRef(false);
  const [near, setNear] = useState<string | null>(null), [over, setOver] = useState(false), [held, setHeld] = useState<{ item: TabItem; x: number; y: number; at: number } | null>(null);
  const [asked, setAsked] = useState<{ at: Box | Element; keyed: boolean; item: TabItem } | null>(null);
  const nameOf = tabId ?? ((tab: string) => `${id}-tab-${tab}`), marker = heldMarker ?? held?.at ?? null;
  const usable = items.filter(item => !item.disabled);
  // One stop for Tab: where the focus last was, or the tab in force, or the first that can be used.
  const stop = (near && usable.some(item => item.id === near) ? near : null) ?? (usable.some(item => item.id === value) ? value : null) ?? usable[0]?.id;
  const node = (tab: string | null | undefined) => tab == null ? null : strip.current?.querySelector<HTMLElement>(`[data-du-nav-tab="${CSS.escape(tab)}"] > [role="tab"]`) ?? null;

  /** Brings the tab in force into the strip. Only the strip scrolls: `scrollIntoView` would move the page as well. */
  const sight = useRef({ long: 0, seen: true });
  const bring = useEvent(() => {
    const root = strip.current!, tab = node(value)?.parentElement;
    if (!tab) return;
    const long = upright ? root.clientHeight : root.clientWidth, slack = Math.min(28, long / 10), side = upright ? "scrollTop" : "scrollLeft";
    const start = (upright ? tab.offsetTop : tab.offsetLeft) - slack, end = start + (upright ? tab.offsetHeight : tab.offsetWidth) + slack * 2 - long;
    // One longer than the strip shows its beginning.
    if (root[side] > start || end > start) root[side] = start; else if (root[side] < end) root[side] = end;
  });

  // The mark under, or behind, the tab in force slides to the next one.
  useLayoutEffect(() => {
    const root = strip.current!, mark = bar.current;
    const read = () => {
      const more = upright ? root.scrollHeight > root.clientHeight + 1 : root.scrollWidth > root.clientWidth + 1;
      setOver(more);
      const from = upright ? root.scrollTop : root.scrollLeft, room = upright ? root.scrollHeight - root.clientHeight : root.scrollWidth - root.clientWidth;
      root.toggleAttribute("data-before", more && from > 1);
      root.toggleAttribute("data-after", more && from < room - 1);
      const tab = value == null ? null : root.querySelector<HTMLElement>(`[data-du-nav-tab="${CSS.escape(value)}"]`);
      if (!mark) return;
      mark.hidden = !tab;
      if (!tab) return;
      mark.style.setProperty("--_at", (upright ? tab.offsetTop : tab.offsetLeft) + "px");
      mark.style.setProperty("--_long", (upright ? tab.offsetHeight : tab.offsetWidth) + "px");
      // The first place is taken without a slide.
      if (!mark.dataset.ready) requestAnimationFrame(() => { mark.dataset.ready = "true"; });
    };
    const long = () => upright ? root.clientHeight : root.clientWidth;
    const look = () => {
      const tab = node(value)?.parentElement, from = upright ? root.scrollTop : root.scrollLeft;
      if (tab && long() === sight.current.long) { const at = upright ? tab.offsetTop : tab.offsetLeft, size = upright ? tab.offsetHeight : tab.offsetWidth; sight.current.seen = Math.min(at + size, from + long()) - Math.max(at, from) > Math.min(size, long()) / 2; }
      read();
    };
    read();
    // A strip that became shorter keeps the tab in force in sight, unless the reader had scrolled away from it.
    const watch = new ResizeObserver(() => { if (long() !== sight.current.long) { sight.current.long = long(); if (sight.current.seen) bring(); } read(); });
    watch.observe(root);
    for (const child of root.children) watch.observe(child);
    root.addEventListener("scroll", look, { passive: true });
    return () => { watch.disconnect(); root.removeEventListener("scroll", look); };
  }, [value, items, upright, variant]);

  useLayoutEffect(() => {
    if (!node(value)) return;
    sight.current.seen = true;
    bring();
    if (refocus.current) { refocus.current = false; node(value)?.focus({ preventScroll: true }); }
  }, [value, items.length, upright, bring]);

  useLayoutEffect(() => {
    if (upright) return;
    const root = strip.current!;
    const wheel = (event: WheelEvent) => {
      if (event.deltaX || event.ctrlKey || root.scrollWidth <= root.clientWidth) return;
      event.preventDefault();
      root.scrollLeft += event.deltaMode ? event.deltaY * 24 : event.deltaY;
    };
    root.addEventListener("wheel", wheel, { passive: false });
    return () => root.removeEventListener("wheel", wheel);
  }, [upright]);

  const order = (from: number, to: number) => {
    const ids = items.map(item => item.id), [moved] = ids.splice(from, 1);
    if (moved === undefined) return;
    ids.splice(to > from ? to - 1 : to, 0, moved);
    if (ids.some((name, at) => name !== items[at]?.id)) onReorder?.(ids);
  };
  const close = (item: TabItem) => {
    refocus.current = !!strip.current?.contains(document.activeElement);
    onClose?.(item.id);
  };
  const press = (event: KeyboardEvent<HTMLElement>, item: TabItem) => {
    if (composing(event)) return;
    const at = items.indexOf(item);
    if (onReorder && event.ctrlKey && event.shiftKey && (event.key === "PageUp" || event.key === "PageDown")) {
      event.preventDefault();
      if (event.key === "PageUp" ? at > 0 : at < items.length - 1) { refocus.current = item.id === value; order(at, event.key === "PageUp" ? at - 1 : at + 2); }
      return;
    }
    if (event.ctrlKey || event.metaKey || event.altKey) return;
    if (event.key === "Delete" && onClose && item.closable !== false) { event.preventDefault(); close(item); return; }
    const next = stride(event.key, usable.indexOf(item), usable.length, { orientation }), to = next === null ? undefined : usable[next];
    if (!to) return;
    event.preventDefault();
    node(to.id)?.focus({ preventScroll: true });
    if (activation === "auto") onValueChange(to.id); else node(to.id)?.scrollIntoView({ block: "nearest", inline: "nearest" });
  };
  const grab = useEvent((event: PointerEvent<HTMLElement>, item: TabItem) => {
    if (onGrab) { onGrab(event, item); return; }
    if (!onReorder || items.length < 2) return;
    const root = strip.current!, from = items.indexOf(item), scroll = edgeScroll(root, () => {}, upright ? "y" : "x");
    let at = from;
    beginDrag(event, {
      threshold: 6,
      onMove: ({ x, y }) => { scroll.move(x, y); at = tabIndexAt(root, x, y, upright); setHeld({ item, x, y, at }); },
      onEnd: kept => { scroll.stop(); setHeld(null); if (kept) order(from, at); },
    });
  });

  // The landing line stands at the start of the tab it would push on, or after the last.
  const line = (() => {
    const root = strip.current;
    if (marker === null || !root) return null;
    const tabs = [...root.querySelectorAll<HTMLElement>("[data-du-nav-tab]")], on = tabs[marker], last = tabs.at(-1);
    return on ? (upright ? on.offsetTop : on.offsetLeft) : last ? (upright ? last.offsetTop + last.offsetHeight : last.offsetLeft + last.offsetWidth) : 0;
  })();

  return <div className={cx("du-navigation-scope du-navigation-tabs", className)} style={style} data-variant={variant} data-orientation={orientation} data-size={own} data-stretch={stretch ? "" : undefined}>
    <div ref={merged} role="tablist" aria-label={label} aria-orientation={orientation} className="du-navigation-tabs-strip" onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget)) setNear(null); }}>
      {items.map(item => {
        const on = item.id === value, closes = !!onClose && item.closable !== false;
        return <div key={item.id} role="presentation" className="du-navigation-tabs-item" data-du-nav-tab={item.id} data-on={on ? "" : undefined} data-disabled={item.disabled ? "" : undefined}
          data-closes={closes ? "" : undefined} data-carried={held?.item.id === item.id ? "" : undefined}
          onAuxClick={event => { if (event.button === 1 && closes) { event.preventDefault(); close(item); } }}
          // The middle button would start the page scrolling by itself.
          onMouseDown={event => { if (event.button === 1) event.preventDefault(); }}
          onContextMenu={event => {
            if (!menu || !event.currentTarget.contains(event.target as Node)) return;
            event.preventDefault();
            setAsked({ ...menuPlace(event), item });
          }}>
          <button type="button" role="tab" id={nameOf(item.id)} className="du-navigation-tabs-tab" aria-selected={on} aria-controls={on ? panelId?.(item.id) : undefined} aria-disabled={item.disabled || undefined}
            tabIndex={item.id === stop ? 0 : -1} title={item.title} onFocus={() => setNear(item.id)}
            onClick={() => { if (!item.disabled) onValueChange(item.id); }} onKeyDown={event => press(event, item)} onPointerDown={event => { if (!item.disabled) grab(event, item); }}>
            {item.busy ? <Spinner size="sm" /> : item.icon && <span className="du-navigation-tabs-icon">{drawIcon(item.icon)}</span>}
            {/* The bold copy holds the width, so choosing a tab moves none of the others. */}
            <span className="du-navigation-tabs-words" data-words={item.label}><span>{item.label}</span></span>
            {item.badge !== undefined && item.badge !== null && <span className="du-navigation-tabs-badge">{item.badge}</span>}
            {item.dirty && <span className="du-foundation-hidden">{labels.unsaved}</span>}
          </button>
          {(closes || item.dirty) && <button type="button" className="du-navigation-tabs-close" tabIndex={-1} aria-label={labels.closeTab(item.label)} data-dirty={item.dirty ? "" : undefined} disabled={!closes}
            onClick={() => close(item)}><Icon name="dot" className="du-navigation-tabs-dot" /><Icon name="close" className="du-navigation-tabs-cross" /></button>}
        </div>;
      })}
      {(variant === "line" || variant === "segment") && <span ref={bar} className="du-navigation-tabs-mark" aria-hidden="true" />}
      {line !== null && <span className="du-navigation-landing du-navigation-tabs-landing" style={upright ? { top: line } : { left: line }} />}
    </div>
    {onAdd && <IconButton size="xs" icon="plus" label={labels.newTab} onClick={onAdd} />}
    {(over || trailing) && <div className="du-navigation-tabs-end">
      {over && !upright && <Menu align="end" label={labels.allTabs} size={own} trigger={<IconButton size="xs" icon="chevronDown" label={labels.allTabs} />}>
        {items.map(item => <MenuItem key={item.id} icon={item.id === value ? "check" : item.icon || <span />} disabled={item.disabled} description={item.title} onSelect={() => onValueChange(item.id)}>{item.label}</MenuItem>)}
      </Menu>}
      {trailing}
    </div>}
    {menu && <MenuAt at={asked?.at ?? null} keyed={asked?.keyed} label={asked?.item.label} from={() => strip.current} onClose={() => setAsked(null)} entries={asked ? menu(asked.item) : undefined} />}
    {held && <Ghost at={held} from={() => strip.current}>{drawIcon(held.item.icon)}{held.item.label}</Ghost>}
  </div>;
}

interface Tied { value: string | null; choose: (id: string) => void; base: string; orientation: "horizontal" | "vertical"; activation: "auto" | "manual"; size: Size }
const Tie = createContext<Tied | null>(null);
const useTie = (name: string) => { const tie = useContext(Tie); if (!tie) throw new Error(`${name} belongs inside Tabs.`); return tie; };

export interface TabsProps {
  value?: string | null;
  defaultValue?: string | null;
  onChange?: (id: string) => void;
  orientation?: "horizontal" | "vertical";
  activation?: "auto" | "manual";
  size?: Size;
  className?: string;
  style?: CSSProperties;
  children: ReactNode;
}

export function Tabs({ value: held, defaultValue = null, onChange: onValueChange, orientation = "horizontal", activation = "auto", size, className, style, children }: TabsProps) {
  const own = useSize(size), base = useId(), [value, setValue] = useControlled<string | null>(held, defaultValue, next => { if (next !== null) onValueChange?.(next); });
  const tie = useMemo<Tied>(() => ({ value, choose: setValue, base, orientation, activation, size: own }), [value, setValue, base, orientation, activation, own]);
  return <Tie value={tie}><div className={cx("du-navigation-scope du-navigation-tabbed", className)} data-orientation={orientation} style={style}>{children}</div></Tie>;
}

export type TabListProps = Omit<TabStripProps, "value" | "onChange" | "orientation" | "activation" | "tabId" | "panelId" | "onGrab" | "marker">;

export function TabList(props: TabListProps) {
  const { value, choose, base, orientation, activation, size } = useTie("TabList");
  return <TabStrip size={size} {...props} value={value} onChange={choose} orientation={orientation} activation={activation} tabId={id => `${base}-tab-${id}`} panelId={id => `${base}-panel-${id}`} />;
}

export interface TabPanelProps extends RootProps {
  id: string;
  /** Stays on the page, hidden, once it has been shown: its scroll and its half-written fields are kept. */
  keep?: boolean;
  children: ReactNode;
}

export function TabPanel({ id, keep = false, className, children, style, ref }: TabPanelProps) {
  const { value, base } = useTie("TabPanel"), on = value === id, [seen, setSeen] = useState(on), node = useRef<HTMLDivElement>(null), [stops, setStops] = useState(true);
  const outer = useMergedRef(node, ref);
  if (on && !seen) setSeen(true);
  // The panel itself is a stop only when nothing in it is.
  useLayoutEffect(() => { if (on && node.current) setStops(!node.current.querySelector('a[href], button, input, select, textarea, [tabindex="0"]')); }, [on, children]);
  if (!on && !(keep && seen)) return null;
  return <div style={style} ref={outer} role="tabpanel" id={`${base}-panel-${id}`} aria-labelledby={`${base}-tab-${id}`} hidden={!on} tabIndex={stops ? 0 : undefined} className={cx("du-navigation-tabpanel", className)}>{children}</div>;
}
