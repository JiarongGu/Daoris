import { useSyncExternalStore } from "react";
import { overlay, toggle, useOverlay } from "./overlay.ts";
import { LEAVE_PANE, MIN_PANEL } from "./pane.ts";

const key = "daoris.rail";
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of [...listeners]) listener();
}

/// Whether the rail is on: the owner's own choice where they made one (kept for the window), else on where it fits beside the pane. Where it does not the stylesheet keeps it closed whatever this says.
export const railOn = (kept: string | null, roomWithSide: boolean): boolean => kept === "shown" ? true : kept === "hidden" ? false : roomWithSide;

const shown = (): boolean => railOn(localStorage.getItem(key), matchMedia(railQuery()).matches);

/// The width from which the panel stands beside the pane, with the side panel a column or not: its least and the pane's floor (220 + 320, in rem). `shell.css` says the same width; a test holds them together.
export const railQuery = (): string => `(min-width: ${(MIN_PANEL + LEAVE_PANE) / 16}rem)`;

const beside = (): boolean => matchMedia(railQuery()).matches;

/// The strip's rail toggle and Ctrl+Alt+B: where the rail stands beside the pane it is shown or hidden (and the choice kept); where it would not, the same press opens or closes it over the pane, as a sheet.
export function toggleRail(): void {
  if (beside()) { localStorage.setItem(key, shown() ? "hidden" : "shown"); emit(); }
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

export function useRailShown(): boolean {
  useMedia(railQuery());   // the default follows the width
  return useSyncExternalStore(subscribe, shown);
}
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

/// The panel on show, whichever way the width shows it: kept shown where it stands beside the pane, else the sheet opened.
export function showRail(): void {
  if (beside()) { if (!shown()) { localStorage.setItem(key, "shown"); emit(); } }
  else if (overlay()?.kind !== "sheet") toggle({ kind: "sheet" });
}

/// Whether the rail has room to stand beside the pane at this width, with the side panel as the owner has it.
export const useRailBeside = (): boolean => useMedia(railQuery());

/// Whether the rail is on show at this width: the owner's choice where it stands beside the pane, else whether the sheet is open.
export function useRailOpen(): boolean {
  const wide = useRailBeside();
  const kept = useRailShown();
  const sheet = useSheetOpen();
  return wide ? kept : sheet;
}

export const useSheetOpen = (): boolean => useOverlay()?.kind === "sheet";
export const useDrawerOpen = (): boolean => useOverlay()?.kind === "drawer";
