import { useSyncExternalStore } from "react";
import { overlay, toggle, useOverlay } from "./overlay.ts";

const key = "daoris.rail";
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of [...listeners]) listener();
}

/// Whether the owner has the session rail shown (it is, until they hide it); kept for the window. Below 80rem the stylesheet keeps it closed whatever this says.
const shown = (): boolean => localStorage.getItem(key) !== "hidden";

const wide = (): boolean => matchMedia("(min-width: 80rem)").matches;

/// The strip's rail toggle and Ctrl+Alt+B: from 80rem the rail is shown or hidden (and the choice kept); below it the same press opens or closes it over the pane, as an overlay.
export function toggleRail(): void {
  if (wide()) { localStorage.setItem(key, shown() ? "hidden" : "shown"); emit(); }
  else toggle({ kind: "sheet" });
}

const sideKey = "daoris.side";

/// Whether the owner has the side panel shown (it is, until they hide it); kept for the window. Below 64rem it is a drawer whatever this says.
const sideShown = (): boolean => localStorage.getItem(sideKey) !== "hidden";

/// The strip's sidebar toggle and Ctrl+B: from 64rem the side panel is shown or hidden (and the choice kept); below it the same press opens or closes it as a
/// drawer over the pane.
export function toggleSide(): void {
  if (matchMedia("(min-width: 64rem)").matches) { localStorage.setItem(sideKey, sideShown() ? "hidden" : "shown"); emit(); }
  else toggle({ kind: "drawer" });
}


function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export const useRailShown = (): boolean => useSyncExternalStore(subscribe, shown);
export const useSideShown = (): boolean => useSyncExternalStore(subscribe, sideShown);
/// Whether the width holds a media query now.
function useMedia(query: string): boolean {
  return useSyncExternalStore((listener) => { const m = matchMedia(query); m.addEventListener("change", listener); return () => m.removeEventListener("change", listener); }, () => matchMedia(query).matches);
}

/// Whether the side panel is on show at this width: the owner's choice from 64rem, below it whether the drawer is open. What the strip's toggle says is pressed.
export function useSideOpen(): boolean {
  const wide = useMedia("(min-width: 64rem)");
  const kept = useSideShown();
  const drawer = useDrawerOpen();
  return wide ? kept : drawer;
}

/// The ring's press: the rail on show (kept so from 80rem; below it the sheet opens) with the card it names brought into view.
export function openRailCard(id: string): void {
  if (wide()) { if (!shown()) { localStorage.setItem(key, "shown"); emit(); } }
  else if (overlay()?.kind !== "sheet") toggle({ kind: "sheet" });
  requestAnimationFrame(() => document.querySelector<HTMLElement>(`.rail [data-row="${CSS.escape(id)}"]`)?.scrollIntoView({ block: "start" }));
}

/// Whether the rail is on show at this width: the owner's choice from 80rem, below it whether the sheet is open.
export function useRailOpen(): boolean {
  const wide = useMedia("(min-width: 80rem)");
  const kept = useRailShown();
  const sheet = useSheetOpen();
  return wide ? kept : sheet;
}

export const useSheetOpen = (): boolean => useOverlay()?.kind === "sheet";
export const useDrawerOpen = (): boolean => useOverlay()?.kind === "drawer";
