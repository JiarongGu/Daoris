import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { memo, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { Ghost } from "../core/Ghost";
import { drawIcon } from "../core/icon";
import { composing } from "../core/keys";
import { useLabels, useSize } from "../core/labels";
import { IconButton } from "../../foundation/Button.tsx";
import { cx, useControlled, useEvent, type Size } from "../core/react";
import { TabStrip, tabIndexAt, type TabItem } from "../nav/Tabs";
import type { MenuEntryList } from "../overlay/Menu";
import {
  activateTab, arrangeTabs, closeTabs, createDock, cycleTab, dockGroup, dockGroups, focusGroup, groupOfTab, groupToward, moveTab, resizeDock, zoomGroup,
  type DockEdge, type DockGroup, type DockNode, type DockState, type DockTarget,
} from "./dock-model";
import { Keeper, Outlet } from "./Keeper";
import { Split, SplitPanel } from "./Split";
import "../core/tokens.css";
import { beginDrag } from "../../foundation/drag.ts";
import "./dock.css";

export type DockTab = Omit<TabItem, "id">;

export interface DockProps extends RootProps {
  state?: DockState;
  defaultState?: DockState;
  onStateChange?: (state: DockState) => void;
  /** What a tab is called and how it stands. Asked for each open tab whenever this is drawn. */
  tab: (id: string) => DockTab;
  /** What is in a tab. It is made when the tab first comes to the front, and kept until the tab is closed. */
  render: (id: string, shown: boolean) => ReactNode;
  label: string;
  /** Asked before tabs close: false, or a promise of false, keeps them. For work that is not saved. */
  beforeClose?: (ids: readonly string[]) => boolean | Promise<boolean>;
  onAdd?: (group: string) => void;
  /** At the far end of a group's tabs. */
  actions?: (group: DockGroup) => ReactNode;
  /** More for a tab's own menu, after what the dock offers. */
  menu?: (id: string) => MenuEntryList;
  /** What an empty window shows. */
  empty?: ReactNode;
  size?: Size;
}

/** A tab carried over the window draws the dock at every step, and must not draw every page with it. */
const Page = memo(function Page({ id, shown, render }: { id: string; shown: boolean; render: DockProps["render"] }) { return render(id, shown); });

interface Held { tab: string; x: number; y: number; target: DockTarget | null }

/**
 * The window's work, in groups of tabs that can stand side by side. A tab is dragged among the others, into another group, or to a group's edge to
 * open a new one there; its menu and the keyboard do the same.
 */
export function Dock({ state: held, defaultState, onStateChange, tab, render, label, beforeClose, onAdd, actions, menu, empty, size, className, style, ref }: DockProps) {
  const labels = useLabels(), own = useSize(size), base = useId(), root = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(root, ref);
  const [state, setState] = useControlled(held, defaultState ?? (() => createDock()), onStateChange);
  const [drag, setDrag] = useState<Held | null>(null), keepers = useRef(new Map<string, Keeper>());
  const groups = dockGroups(state.root), open = groups.flatMap(group => group.tabs), shown = groups.map(group => group.active).filter(id => id !== null);

  // Each open tab has one place it is drawn in, and that place is what moves between groups.
  const [made, setMade] = useState<ReadonlySet<string>>(() => new Set(shown));
  const fresh = shown.filter(id => !made.has(id)), gone = [...made].filter(id => !open.includes(id));
  if (fresh.length || gone.length) setMade(new Set([...made, ...fresh].filter(id => open.includes(id))));
  const keeper = (id: string) => {
    let own = keepers.current.get(id);
    if (!own && typeof document !== "undefined") keepers.current.set(id, own = new Keeper("du-navigation-dock-page"));
    return own;
  };
  useLayoutEffect(() => {
    for (const [id, own] of keepers.current) if (!open.includes(id)) { own.drop(); keepers.current.delete(id); }
  });
  useLayoutEffect(() => { const all = keepers.current; return () => { for (const own of all.values()) own.drop(); }; }, []);

  const act = useEvent((next: DockState) => setState(next));
  const close = useEvent(async (ids: readonly string[]) => {
    const all = ids.filter(id => tab(id).closable !== false);
    if (!all.length) return;
    const answer = beforeClose?.(all);
    if (answer === false || answer instanceof Promise && !await answer) return;
    // Something else may have changed while the question stood.
    act(closeTabs(latest.current, all));
  });
  const latest = useRef(state);
  latest.current = state;

  /** Hears where a dragged tab is: over a row of tabs, or over one of five parts of a page. */
  const aim = (x: number, y: number): DockTarget | null => {
    const over = document.elementsFromPoint(x, y).map(node => node.closest<HTMLElement>("[data-dock-group]")).find(node => node && root.current?.contains(node));
    if (!over) return null;
    const group = over.dataset.dockGroup!, strip = over.querySelector(".du-navigation-tabs");
    if (strip && y < strip.getBoundingClientRect().bottom) return { group, at: tabIndexAt(strip, x, y) };
    const box = over.querySelector(".du-navigation-dock-body")!.getBoundingClientRect(), across = (x - box.left) / box.width, down = (y - box.top) / box.height;
    const near = Math.min(across, 1 - across, down, 1 - down);
    // Too small to be parted again: it only takes the tab in.
    if (near > .28 || box.width < 200 && (near === across || near === 1 - across) || box.height < 140 && (near === down || near === 1 - down)) return { group };
    return { group, edge: near === across ? "left" : near === 1 - across ? "right" : near === down ? "top" : "bottom" };
  };
  const grab = (event: PointerEvent<HTMLElement>, id: string) => {
    let target: DockTarget | null = null;
    beginDrag(event, {
      threshold: 6,
      onMove: ({ x, y }) => { target = aim(x, y); setDrag({ tab: id, x, y, target }); },
      onEnd: kept => { setDrag(null); if (kept && target) act(moveTab(latest.current, id, target)); },
    });
  };

  const others = (id: string) => groupOfTab(state, id)?.tabs.filter(tab => tab !== id) ?? [];
  const entries = (id: string): MenuEntryList => {
    const group = groupOfTab(state, id)!, at = group.tabs.indexOf(id), next = groups[(groups.indexOf(group) + 1) % groups.length]!, lone = group.tabs.length < 2, fixed = tab(id).closable === false;
    return [
      { id: "close", label: labels.close, icon: "close", disabled: fixed, onSelect: () => void close([id]) },
      { id: "others", label: labels.closeOthers, disabled: lone, onSelect: () => void close(others(id)) },
      { id: "right", label: labels.closeRight, disabled: at === group.tabs.length - 1, onSelect: () => void close(group.tabs.slice(at + 1)) },
      { type: "separator" },
      { id: "splitRight", label: labels.splitRight, icon: "columns", disabled: lone, onSelect: () => act(moveTab(state, id, { group: group.id, edge: "right" })) },
      { id: "splitDown", label: labels.splitDown, icon: "rows", disabled: lone, onSelect: () => act(moveTab(state, id, { group: group.id, edge: "bottom" })) },
      { id: "next", label: labels.moveNext, disabled: next === group, onSelect: () => act(moveTab(state, id, { group: next.id })) },
      { type: "separator" },
      ...menu?.(id) ?? [],
    ];
  };

  const press = (event: KeyboardEvent) => {
    if (event.defaultPrevented || composing(event) || !root.current?.contains(event.target as Node)) return;
    const edge = ({ ArrowLeft: "left", ArrowRight: "right", ArrowUp: "top", ArrowDown: "bottom" } as Record<string, DockEdge>)[event.key];
    if (event.ctrlKey && event.altKey && edge) {
      const to = groupToward(state, edge);
      if (!to) return;
      event.preventDefault();
      act(zoomGroup(focusGroup(state, to), state.zoomed ? to : null));
      requestAnimationFrame(() => root.current?.querySelector<HTMLElement>(`[data-dock-group="${to}"] [role="tab"][aria-selected="true"]`)?.focus());
    } else if (event.ctrlKey && event.key === "Tab") { event.preventDefault(); act(cycleTab(state, event.shiftKey ? -1 : 1)); }
  };

  const draw = (node: DockNode): ReactNode => {
    if (node.kind === "branch") return <Split key={node.id} orientation={node.orientation} layout={{ sizes: { ...node.weights }, collapsed: [] }}
      onLayoutChange={({ sizes }) => act(resizeDock(latest.current, node.id, Object.fromEntries(node.children.map(child => [child.id, sizes[child.id] ?? 1]))))}>
      {node.children.map((child, at) => <SplitPanel key={child.id} id={child.id} label={labels.group(at + 1)} grow min={node.orientation === "horizontal" ? 160 : 100}>{draw(child)}</SplitPanel>)}
    </Split>;
    return group(node);
  };
  const group = (node: DockGroup) => {
    const at = groups.indexOf(node), target = drag?.target?.group === node.id ? drag.target : null, edge = target ? "edge" in target ? target.edge : target.at === undefined ? "middle" : null : null;
    const refused = !!drag && !!target && "edge" in target && node.tabs.length === 1 && node.tabs[0] === drag.tab;
    return <section key={node.id} className="du-navigation-dock-group" data-dock-group={node.id} data-focused={node.id === state.focused && groups.length > 1 ? "" : undefined} aria-label={labels.group(at + 1)}
      onFocusCapture={() => act(focusGroup(latest.current, node.id))} onPointerDownCapture={() => act(focusGroup(latest.current, node.id))}>
      {(node.tabs.length > 0 || onAdd) && <TabStrip variant="document" size={own} label={`${label} ${groups.length > 1 ? labels.group(at + 1) : ""}`.trim()} items={node.tabs.map(id => ({ ...tab(id), id }))} value={node.active}
        onChange={id => act(activateTab(latest.current, id))} onClose={id => void close([id])} onReorder={tabs => act(arrangeTabs(latest.current, node.id, tabs))} onAdd={onAdd && (() => onAdd(node.id))} menu={item => entries(item.id)}
        onGrab={(event, item) => grab(event, item.id)} marker={target && "at" in target ? target.at ?? null : null} tabId={id => `${base}-${id}-tab`} panelId={id => `${base}-${id}`}
        end={<>{actions?.(node)}{groups.length > 1 && <IconButton size="xs" icon={state.zoomed ? "shrink" : "expand"} label={state.zoomed ? labels.restoreGroup : labels.maximizeGroup} onClick={() => act(zoomGroup(state, state.zoomed ? null : node.id))} />}</>} />}
      <div className="du-navigation-dock-body" role={node.active ? "tabpanel" : undefined} id={node.active ? `${base}-${node.active}` : undefined} aria-labelledby={node.active ? `${base}-${node.active}-tab` : undefined}>
        {node.active ? <Outlet key={node.active} keeper={keeper(node.active)} className="du-navigation-dock-outlet" /> : <div className="du-navigation-dock-empty">{empty ?? labels.emptyGroup}</div>}
        {edge && !refused && <div className="du-navigation-dock-drop" data-edge={edge} />}
      </div>
    </section>;
  };

  const zoomed = state.zoomed ? dockGroup(state, state.zoomed) : undefined, carried = drag && tab(drag.tab);
  return <div style={style} ref={outer} className={cx("du-navigation-scope du-navigation-dock", className)} data-size={own} role="group" aria-label={label} onKeyDown={press}>
    {zoomed ? group(zoomed) : draw(state.root)}
    {[...made].map(id => {
      const own = open.includes(id) ? keeper(id) : undefined;
      return own && createPortal(<Page id={id} shown={shown.includes(id) && (!zoomed || zoomed.active === id)} render={render} />, own.host, id);
    })}
    {drag && carried && <Ghost at={drag} from={() => root.current}>{drawIcon(carried.icon)}{carried.label}</Ghost>}
  </div>;
}
