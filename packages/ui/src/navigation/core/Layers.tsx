import { createContext, useContext, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject, type SyntheticEvent } from "react";
import { createPortal } from "react-dom";
import { focusables, loopFocus } from "../../foundation/focus.ts";
import { enterLayer, heldAbove, onTop, type FloatingLayer } from "../../foundation/layers.ts";
import { composing } from "./keys";
import { useSettings } from "./labels";
import { useEvent } from "./react";
import "./tokens.css";

/**
 * One stack for everything that floats: dialogs, drawers, menus, popovers and tips. Escape, a press outside and the focus are answered
 * here once, so what lies on top always goes first and what lies below never hears of it. Those that answer Escape also stand in the queue the
 * whole library shares, so a panel from another part keeps its turn.
 */

export { focusables };

/** "gone": what it was asked for on went away — the window behind another, the row under a pointer's menu scrolled off. */
export type DismissReason = "escape" | "outside" | "focus" | "select" | "trigger" | "close" | "tab" | "gone";

interface Layer {
  above: Layer | null;
  /** Its place in the shared queue. */
  mark: FloatingLayer;
  panel: () => HTMLElement | null;
  anchors: () => (Element | null | undefined)[];
  modal: boolean;
  escape: boolean;
  outside: boolean;
  leave: boolean;
  dismiss: (reason: DismissReason, event: Event) => void;
}

const stack: Layer[] = [];
const Above = createContext<Layer | null>(null);

const within = (layer: Layer, target: Node) => layer.panel()?.contains(target) || layer.anchors().some(anchor => anchor?.contains(target));
const under = (layer: Layer | null, root: Layer): boolean => !!layer && (layer === root || under(layer.above, root));

function escaped(event: globalThis.KeyboardEvent): boolean {
  if (event.key !== "Escape" || event.defaultPrevented || composing(event)) return false;
  const top = stack.findLast(layer => layer.escape);
  if (!top || !onTop(top.mark)) return false;
  event.preventDefault();
  top.dismiss("escape", event);
  return true;
}
function left(event: Event, reason: "outside" | "focus") {
  const target = event.composedPath()[0] as Node | undefined;
  if (!(target instanceof Node) || target === document || target === document.body && reason === "focus") return;
  for (const layer of [...stack].reverse()) {
    if (within(layer, target) || heldAbove(layer.mark, target)) return;
    if (reason === "outside" ? layer.outside : layer.leave) layer.dismiss(reason, event);
    if (layer.modal) return;
  }
}
const pressed = (event: Event) => left(event, "outside");
const focused = (event: Event) => left(event, "focus");

function push(layer: Layer) {
  if (!stack.length) {
    document.addEventListener("keydown", escaped);
    document.addEventListener("pointerdown", pressed, true);
    document.addEventListener("focusin", focused, true);
  }
  // Two that open in one go run their effects from the inside out; the outer one still lies below.
  const at = stack.findIndex(other => other !== layer && under(other.above, layer));
  const over = at < 0 ? undefined : stack.slice(at).find(other => other.escape)?.mark;
  if (at < 0) stack.push(layer); else stack.splice(at, 0, layer);
  const away = layer.escape ? enterLayer(layer.mark, over) : undefined;
  return () => {
    away?.();
    stack.splice(stack.indexOf(layer), 1);
    if (stack.length) return;
    document.removeEventListener("keydown", escaped);
    document.removeEventListener("pointerdown", pressed, true);
    document.removeEventListener("focusin", focused, true);
  };
}

/** Whether anything floats over the page. A caller's own Escape can ask first. */
export { anyLayerOpen as floating } from "../../foundation/layers.ts";
/** Whether an element is out of reach behind the dialog on top. */
export function behindModal(target: EventTarget | null): boolean {
  const at = stack.findLastIndex(layer => layer.modal);
  return at >= 0 && !stack.slice(at).some(layer => target instanceof Node && within(layer, target));
}

// What a modal layer puts out of reach. Two may cover the same element, so each is counted.
const covered = new Map<Element, { count: number; before: boolean }>();
let locks = 0, unlock = () => {};

function cover(host: HTMLElement): () => void {
  const parent = host.parentElement;
  if (!parent) return () => {};
  const own = stack.filter(layer => layer.panel() && host.contains(layer.panel()));
  const around = [...parent.children].filter(other => other !== host && !/^(SCRIPT|STYLE|LINK|TEMPLATE)$/.test(other.tagName)
    && !other.hasAttribute("data-du-keep") && !stack.some(layer => own.some(mine => layer !== mine && under(layer.above, mine)) && other.contains(layer.panel())));
  for (const other of around) {
    const held = covered.get(other);
    if (held) held.count++; else covered.set(other, { count: 1, before: other.hasAttribute("inert") });
    other.setAttribute("inert", "");
  }
  const whole = parent === document.body;
  if (whole && !locks++) {
    const root = document.documentElement, bar = innerWidth - root.clientWidth, { overflow, paddingRight } = root.style;
    root.style.overflow = "hidden";
    // The page keeps its width when its scroll bar goes.
    if (bar > 0) root.style.paddingRight = bar + "px";
    unlock = () => { root.style.overflow = overflow; root.style.paddingRight = paddingRight; };
  }
  return () => {
    for (const other of around) {
      const held = covered.get(other);
      if (!held || --held.count) continue;
      covered.delete(other);
      if (!held.before) other.removeAttribute("inert");
    }
    if (whole && !--locks) unlock();
  };
}

const returns = new WeakMap<Element, HTMLElement | null>();
/** Where the focus was, or, when that place has gone with its own menu or dialog, where that one would have given it back. */
function comeback(from: HTMLElement | null): HTMLElement | null {
  let node = from;
  for (let depth = 0; node && depth < 8; depth++) {
    if (node.isConnected && node !== document.body && node.getClientRects().length && !node.closest("[inert]")) return node;
    const panel: Element | null = node.closest("[data-du-nav-layer]");
    node = panel ? returns.get(panel) ?? null : null;
  }
  return null;
}

export interface LayerOptions {
  open: boolean;
  panel: RefObject<HTMLElement | null>;
  onDismiss: (reason: DismissReason, event: Event) => void;
  /** The controls that belong to the layer: a press on them is not a press outside. */
  anchors?: () => (Element | null | undefined)[];
  modal?: boolean;
  escape?: boolean;
  outside?: boolean;
  /** Close when the focus goes elsewhere. */
  leave?: boolean;
  /** What takes the focus on opening. "none" leaves it where it is. */
  focus?: "none" | ((panel: HTMLElement) => HTMLElement | null | undefined);
  /** What gets the focus back. The element that had it before, unless told otherwise. */
  returnTo?: () => HTMLElement | null | undefined;
}

/** Puts a layer's host in the browser's top layer. Nothing in it can have the focus before that. */
const raise = (host: HTMLElement | null) => { if (host?.popover && !host.matches(":popover-open")) host.showPopover?.(); };

export interface LayerHandle { wrap: (children: ReactNode) => ReactNode }

export function useLayer({ open, panel, onDismiss, anchors, modal = false, escape = true, outside = true, leave = false, focus, returnTo }: LayerOptions): LayerHandle {
  const above = useContext(Above);
  const dismiss = useEvent(onDismiss), belongs = useEvent(() => anchors?.() ?? []);
  const first = useEvent((node: HTMLElement) => typeof focus === "function" ? focus(node) : node);
  const last = useEvent(() => returnTo?.());
  const [layer] = useState<Layer>(() => {
    const made: Layer = {
      above, panel: () => panel.current, anchors: belongs, modal, escape, outside, leave, dismiss,
      mark: { holds: target => made.modal || !!within(made, target) },
    };
    return made;
  });
  const before = useRef<HTMLElement | null>(null);
  const takes = focus !== "none";
  // An `autoFocus` inside moves the focus while the page is being put together; what had it is noted ahead of that.
  if (typeof document !== "undefined" && !open) before.current = null;
  if (typeof document !== "undefined" && open && !before.current) before.current = document.activeElement as HTMLElement | null;

  useLayoutEffect(() => {
    layer.above = above;
    Object.assign(layer, { modal, escape, outside, leave });
  }, [layer, above, modal, escape, outside, leave]);

  useLayoutEffect(() => {
    const node = panel.current;
    if (!open || !node) return;
    const now = document.activeElement as HTMLElement | null;
    const from = now && !node.contains(now) && now !== document.body ? now : before.current;
    returns.set(node, last() ?? from);
    const pop = push(layer);
    const host = node.closest<HTMLElement>("[data-du-nav-host]");
    const uncover = modal && host ? cover(host) : undefined;
    // A panel written inside its portal gets here before the portal does.
    raise(host);
    if (takes && !node.contains(document.activeElement)) (first(node) ?? node).focus({ preventScroll: true });
    return () => {
      pop();
      uncover?.();
      const at = document.activeElement;
      // Whoever moved the focus on purpose keeps it.
      if (at && node.contains(at) || takes && (!at || at === document.body)) comeback(last() ?? from)?.focus({ preventScroll: true });
    };
  }, [open, layer, panel, modal, takes, first, last]);

  return { wrap: children => <Above value={layer}>{children}</Above> };
}

/** Keeps Tab going round inside a panel. */
export function loopTab(event: KeyboardEvent<HTMLElement>) {
  if (event.key !== "Tab" || event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey) return;
  // A key that came up through React from a layer of its own is that layer's.
  if (event.currentTarget.contains(event.target as Node)) loopFocus(event, event.currentTarget);
}

/** Keeps a panel on the page until its leaving has been seen. The motion itself is the style sheet's: with none, it goes at once. */
export function usePresence(open: boolean, node: RefObject<HTMLElement | null>): boolean {
  const [kept, setKept] = useState(open);
  if (open && !kept) setKept(true);
  useLayoutEffect(() => {
    if (open || !kept) return;
    let live = true;
    const motions = node.current?.getAnimations({ subtree: true }).filter(motion => Number.isFinite(motion.effect?.getComputedTiming().endTime)) ?? [];
    if (!motions.length) { setKept(false); return; }
    void Promise.allSettled(motions.map(motion => motion.finished)).then(() => { if (live) setKept(false); });
    return () => { live = false; };
  }, [open, kept, node]);
  return open || kept;
}

// What is pressed in a layer is not pressed on the row the layer was written in, though React would carry it there.
const halt = (event: SyntheticEvent) => event.stopPropagation();
const sealed = { onPointerDown: halt, onClick: halt, onDoubleClick: halt, onContextMenu: halt };

/**
 * Where a layer is put on the page. It takes the theme from where it was called, so a dark corner of a light page opens dark menus, and it
 * follows when the theme is changed while it is open.
 */
export function Portal({ from, container, open, className, children }: {
  from?: () => Element | null | undefined; container?: HTMLElement | null; open: boolean; className?: string; children: ReactNode;
}) {
  const settings = useSettings();
  const [place] = useState(() => {
    if (typeof document === "undefined") return null;
    const source = from?.() ?? document.activeElement ?? document.body;
    const themed = source.closest<HTMLElement>("[data-theme]");
    return { themed: themed === document.documentElement ? null : themed, into: source.closest<HTMLElement>("dialog[open]") ?? document.body };
  });
  const [theme, setTheme] = useState(() => place?.themed?.dataset.theme);
  useLayoutEffect(() => {
    const themed = place?.themed;
    if (!themed) return;
    const read = () => setTheme(themed.dataset.theme);
    const watch = new MutationObserver(read);
    watch.observe(themed, { attributes: true, attributeFilter: ["data-theme"] });
    read();
    return () => watch.disconnect();
  }, [place]);
  // In the browser's top layer, where the panels of foundation/float.ts and native dialogs are: what opened last lies on top.
  const host = useRef<HTMLDivElement>(null), within = container ?? settings.container;
  useLayoutEffect(() => {
    if (!within && open) raise(host.current);
  }, [within, open]);
  if (!place) return null;
  return createPortal(
    <div {...sealed} ref={host} popover={within ? undefined : "manual"} className={"du-navigation-scope du-navigation-host" + (className ? " " + className : "")} data-du-nav-host="" data-theme={theme} inert={!open}
      data-within={container ? "" : undefined}
      // What is inside had the key first. The panel this one was written in comes after, and must not take the same key for its own.
      // A letter with Alt goes on to the menu bar.
      onKeyDown={event => { if (escaped(event.nativeEvent) || !event.ctrlKey && !event.metaKey && !(event.altKey && event.key.length === 1)) event.stopPropagation(); }}>{children}</div>,
    within ?? place.into);
}
