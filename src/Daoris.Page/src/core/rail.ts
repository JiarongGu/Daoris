import { useEffect, useSyncExternalStore } from "react";
import { toggle, useOverlay } from "./overlay.ts";

const key = "daoris.rail";
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of [...listeners]) listener();
}

/// Whether the owner has the session rail shown (it is, until they hide it); kept for the window. Below 80rem the stylesheet keeps it closed whatever this says.
const shown = (): boolean => localStorage.getItem(key) !== "hidden";

const wide = (): boolean => matchMedia("(min-width: 80rem)").matches;

/// The bar's press and Ctrl+Alt+B: from 80rem the rail is shown or hidden (and the choice kept); below it the same press opens or closes it over the pane, as an overlay.
export function toggleRail(): void {
  if (wide()) { localStorage.setItem(key, shown() ? "hidden" : "shown"); emit(); }
  else toggle({ kind: "sheet" });
}

/// The sidebar as a drawer over the pane, below 64rem.
export function toggleDrawer(): void {
  toggle({ kind: "drawer" });
}


function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export const useRailShown = (): boolean => useSyncExternalStore(subscribe, shown);
export const useSheetOpen = (): boolean => useOverlay()?.kind === "sheet";
export const useDrawerOpen = (): boolean => useOverlay()?.kind === "drawer";

/// Ctrl+Alt+B shows or hides the rail; mounted once, by the place that has one.
export function useRailKey(): void {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.ctrlKey && e.altKey && e.key.toLowerCase() === "b") { e.preventDefault(); toggleRail(); }
    };
    addEventListener("keydown", onKey);
    return () => removeEventListener("keydown", onKey);
  }, []);
}
