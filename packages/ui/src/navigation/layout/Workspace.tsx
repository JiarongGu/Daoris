import {
  createContext, useContext, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type ReactNode,
} from "react";
import { createPortal } from "react-dom";
import { useLabels, useSize } from "../core/labels";
import { behindModal, focusables } from "../core/Layers";
import { cx, useControlled, useEvent, type Size } from "../core/react";
import { Drawer } from "../overlay/Dialog";
import { Keeper, Outlet } from "./Keeper";
import { Split, SplitPanel, type SplitLayout } from "./Split";
import "../core/tokens.css";
import "./workspace.css";

export interface WorkspaceSide {
  open: boolean;
  /** It lies over the page, because the window is too narrow to hold it beside. */
  over: boolean;
  /** Folded to its row of icons. */
  railed: boolean;
  setOpen: (open: boolean) => void;
  toggle: () => void;
}
export interface WorkspaceView {
  sidebar: WorkspaceSide;
  inspector: WorkspaceSide;
  /** Puts away what lies over the page. A list calls this when something in it has been chosen. */
  leave: () => void;
}
const View = createContext<WorkspaceView | null>(null);
/** The state of the window this stands in, or null outside a `Workspace`. */
export const useWorkspace = () => useContext(View);

export interface PaneRoom { default?: number; min?: number; max?: number }

export interface WorkspaceProps {
  titleBar?: ReactNode;
  /** Across the window under its title: something to know before going on. */
  banner?: ReactNode;
  sidebar?: ReactNode;
  inspector?: ReactNode;
  statusBar?: ReactNode;
  children: ReactNode;
  sidebarOpen?: boolean;
  defaultSidebarOpen?: boolean;
  onSidebarOpenChange?: (open: boolean) => void;
  inspectorOpen?: boolean;
  defaultInspectorOpen?: boolean;
  onInspectorOpenChange?: (open: boolean) => void;
  sidebarRoom?: PaneRoom;
  inspectorRoom?: PaneRoom;
  /** Folded, the sidebar keeps this much for its icons. 0 folds it away whole. */
  rail?: number;
  /** Under these widths of the workspace itself, a side leaves the row and opens over the page. */
  sidebarFrom?: number;
  inspectorFrom?: number;
  defaultLayout?: SplitLayout;
  onLayoutChange?: (layout: SplitLayout) => void;
  size?: Size;
  className?: string;
}

/** Where each side is drawn never changes; where it stands does. Its scroll and its open folders live through a window made narrow and wide again. */
function useKept(className: string) {
  const [keeper] = useState(() => typeof document === "undefined" ? undefined : new Keeper(className));
  useLayoutEffect(() => () => keeper?.drop(), [keeper]);
  return keeper;
}

const last = new WeakMap<Element, HTMLElement>();
function enter(region: HTMLElement) {
  const before = last.get(region);
  (before && region.contains(before) && before.getClientRects().length ? before : focusables(region)[0] ?? region).focus({ preventScroll: true });
}

/** The window: what leads to things on one side, the work in the middle, what is known about it on the other. F6 goes round its parts. */
export function Workspace({
  titleBar, banner, sidebar, inspector, statusBar, children, sidebarOpen, defaultSidebarOpen = true, onSidebarOpenChange, inspectorOpen, defaultInspectorOpen = false, onInspectorOpenChange,
  sidebarRoom, inspectorRoom, rail = 0, sidebarFrom = 720, inspectorFrom = 1000, defaultLayout, onLayoutChange, size, className,
}: WorkspaceProps) {
  const labels = useLabels(), own = useSize(size), id = useId(), root = useRef<HTMLDivElement>(null), main = useRef<HTMLElement>(null);
  const [body, setBody] = useState<HTMLElement | null>(null), [width, setWidth] = useState(0);
  const left = useKept("du-navigation-workspace-side"), right = useKept("du-navigation-workspace-side");
  const [sideOpen, setSideOpen] = useControlled(sidebarOpen, defaultSidebarOpen, onSidebarOpenChange);
  const [infoOpen, setInfoOpen] = useControlled(inspectorOpen, defaultInspectorOpen, onInspectorOpenChange);
  // Over the page a side is looked into and put away, which says nothing about how it stands in a wide window.
  const [over, setOver] = useState<"sidebar" | "inspector" | null>(null);
  const narrow = !!width && width < sidebarFrom, tight = !!width && width < inspectorFrom;
  if (over === "sidebar" && !narrow || over === "inspector" && !tight) setOver(null);

  useLayoutEffect(() => {
    const node = root.current!, read = () => setWidth(node.clientWidth);
    read();
    const watch = new ResizeObserver(read);
    watch.observe(node);
    return () => watch.disconnect();
  }, []);

  const change = useEvent((side: "sidebar" | "inspector", open: boolean) => {
    const pane = side === "sidebar" ? left : right;
    // What is folded away cannot keep the focus.
    if (!open && pane?.host.contains(document.activeElement) && !(side === "sidebar" && rail)) main.current?.focus({ preventScroll: true });
    if (side === "sidebar" ? narrow : tight) setOver(open ? side : null);
    else if (side === "sidebar") setSideOpen(open); else setInfoOpen(open);
  });
  const leave = useEvent(() => setOver(null));
  const view = useMemo<WorkspaceView>(() => {
    const side = (name: "sidebar" | "inspector", lies: boolean, stands: boolean): WorkspaceSide => {
      const open = lies ? over === name : stands;
      return { open, over: lies, railed: name === "sidebar" && !lies && !stands && rail > 0, setOpen: next => change(name, next), toggle: () => change(name, !open) };
    };
    return { sidebar: side("sidebar", narrow, sideOpen), inspector: side("inspector", tight, infoOpen), leave };
  }, [narrow, tight, over, sideOpen, infoOpen, rail, change, leave]);

  useEffect(() => {
    const note = ({ target }: FocusEvent) => { const region = (target as Element).closest?.("[data-du-nav-region]"); if (region && root.current?.contains(region)) last.set(region, target as HTMLElement); };
    const key = (event: KeyboardEvent) => {
      if (event.key !== "F6" || event.ctrlKey || event.altKey || event.metaKey || event.defaultPrevented) return;
      const node = root.current!, at = document.activeElement;
      if (at !== document.body && !node.contains(at) || behindModal(node)) return;
      const all = [...node.querySelectorAll<HTMLElement>("[data-du-nav-region]")].filter(region => region.getClientRects().length && !region.closest("[inert]"));
      const now = all.findIndex(region => region.contains(at)), next = all[(now + (event.shiftKey ? -1 : 1) + all.length) % all.length];
      if (!next) return;
      event.preventDefault();
      enter(next);
    };
    document.addEventListener("focusin", note);
    window.addEventListener("keydown", key);
    return () => { document.removeEventListener("focusin", note); window.removeEventListener("keydown", key); };
  }, []);

  const drawer = (name: "sidebar" | "inspector", keeper: Keeper | undefined, room: PaneRoom | undefined) => body && <Drawer open={over === name} onOpenChange={open => setOver(open ? name : null)}
    side={name === "sidebar" ? "left" : "right"} label={labels[name]} container={body} bare defaultBreadth={Math.min(room?.default ?? 288, 360)}><Outlet keeper={keeper} className="du-navigation-workspace-outlet" /></Drawer>;

  return <View value={view}>
    <div ref={root} className={cx("du-navigation-scope du-navigation-workspace", className)} data-size={own} data-narrow={narrow ? "" : undefined}>
      <a className="du-navigation-workspace-skip" href={`#${id}-main`} onClick={event => { event.preventDefault(); main.current?.focus(); }}>{labels.skip}</a>
      {titleBar}
      {banner && <div className="du-navigation-workspace-banner">{banner}</div>}
      <div ref={setBody} className="du-navigation-workspace-body">
        <Split defaultLayout={defaultLayout} onLayoutChange={onLayoutChange}>
          {sidebar && !narrow && <SplitPanel id="sidebar" label={labels.sidebar} defaultSize={sidebarRoom?.default ?? 264} min={sidebarRoom?.min ?? 200} max={sidebarRoom?.max ?? 420} collapsible collapsedSize={rail}
            collapsed={!sideOpen} onCollapsedChange={folded => change("sidebar", !folded)} className="du-navigation-workspace-sidebar"><Outlet keeper={left} className="du-navigation-workspace-outlet" /></SplitPanel>}
          <SplitPanel id="main" label={labels.main} grow min={320}>
            <main ref={main} id={`${id}-main`} tabIndex={-1} data-du-nav-region="" className="du-navigation-workspace-main">{children}</main>
          </SplitPanel>
          {inspector && !tight && <SplitPanel id="inspector" label={labels.inspector} defaultSize={inspectorRoom?.default ?? 320} min={inspectorRoom?.min ?? 240} max={inspectorRoom?.max ?? 560} collapsible
            collapsed={!infoOpen} onCollapsedChange={folded => change("inspector", !folded)} className="du-navigation-workspace-inspector"><Outlet keeper={right} className="du-navigation-workspace-outlet" /></SplitPanel>}
        </Split>
        {sidebar && narrow && drawer("sidebar", left, sidebarRoom)}
        {inspector && tight && drawer("inspector", right, inspectorRoom)}
      </div>
      {statusBar}
      {sidebar && left && createPortal(<Region>{sidebar}</Region>, left.host)}
      {inspector && right && createPortal(<Region label={labels.inspector}>{inspector}</Region>, right.host)}
    </div>
  </View>;
}

const Region = ({ label, children }: { label?: string; children: ReactNode }) =>
  <div className="du-navigation-workspace-region" data-du-nav-region="" tabIndex={-1} role={label ? "complementary" : undefined} aria-label={label}>{children}</div>;
