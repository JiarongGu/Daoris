import { useSyncExternalStore } from "react";
import { overlay, toggle, useOverlay } from "./overlay.ts";

const key = "daoris.rail";
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of [...listeners]) listener();
}

/// Whether the rail is on: the owner's own choice where they made one (kept for the window), else on where it fits beside the pane with the side panel shown, so hiding the side panel
/// never brings the rail in on its own. Where the pane would lose its reading column the stylesheet keeps it closed whatever this says.
export const railOn = (kept: string | null, roomWithSide: boolean): boolean => kept === "shown" ? true : kept === "hidden" ? false : roomWithSide;

const shown = (): boolean => railOn(localStorage.getItem(key), matchMedia(railQuery(true)).matches);

/// The width from which the rail stands beside the pane: the activity bar, the side panel where it is on show, the reading column and the rail, in the tokens' rem
/// (3 + 18.75 + 46 + 25, and without the side panel 3 + 46 + 25). `shell.css` says the same two widths; a test holds them to the tokens.
export const railQuery = (side: boolean): string => `(min-width: ${side ? 92.75 : 74}rem)`;

const beside = (): boolean => matchMedia(railQuery(sideShown())).matches;

/// The strip's rail toggle and Ctrl+Alt+B: where the rail stands beside the pane it is shown or hidden (and the choice kept); where it would not, the same press opens or closes it over the pane, as a sheet.
export function toggleRail(): void {
  if (beside()) { localStorage.setItem(key, shown() ? "hidden" : "shown"); emit(); }
  else toggle({ kind: "sheet" });
}

export type RailTab = "cards" | "assistant";
const tabKey = "daoris.rail.tab";

let chosen: RailTab = "cards";   // the choice where storage cannot be read or written: the window's memory

/// The tab the owner last chose for the rail, kept for the window and never reset by a navigation, so a conversation in progress is not hidden. Where storage fails, the
/// window's memory keeps it, and the cards are the start.
export function railTab(): RailTab {
  try { return localStorage.getItem(tabKey) === "assistant" ? "assistant" : "cards"; }
  catch { return chosen; }
}

export function setRailTab(tab: RailTab): void {
  chosen = tab;
  try { localStorage.setItem(tabKey, tab); } catch { /* the memory above keeps it */ }
  emit();
}

/// The tab a place shows: a place without cards has the assistant alone, whatever the choice.
export const tabShown = (hasCards: boolean, kept: RailTab): RailTab => hasCards ? kept : "assistant";

export const useRailTab = (): RailTab => useSyncExternalStore(subscribe, railTab);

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
  useMedia(railQuery(true));   // the default follows the width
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

/// The rail on show, whichever way the width shows it: kept shown where it stands beside the pane, else the sheet opened.
function showRail(): void {
  if (beside()) { if (!shown()) { localStorage.setItem(key, "shown"); emit(); } }
  else if (overlay()?.kind !== "sheet") toggle({ kind: "sheet" });
}

/// Ctrl+Alt+I and the palette's *Ask*: the rail on show at the assistant, her composer in focus.
export function showAssistant(): void {
  setRailTab("assistant");
  showRail();
  requestAnimationFrame(() => requestAnimationFrame(() => document.querySelector<HTMLElement>(".assistant .field")?.focus()));
}

/// The ring's press: the rail on show at the cards, with the card it names brought into view.
export function openRailCard(id: string): void {
  setRailTab("cards");
  showRail();
  requestAnimationFrame(() => document.querySelector<HTMLElement>(`.rail [data-row="${CSS.escape(id)}"]`)?.scrollIntoView({ block: "start" }));
}

/// Whether the rail has room to stand beside the pane at this width, with the side panel as the owner has it.
export const useRailBeside = (): boolean => useMedia(railQuery(useSideShown()));

/// Whether the rail is on show at this width: the owner's choice where it stands beside the pane, else whether the sheet is open.
export function useRailOpen(): boolean {
  const wide = useRailBeside();
  const kept = useRailShown();
  const sheet = useSheetOpen();
  return wide ? kept : sheet;
}

export const useSheetOpen = (): boolean => useOverlay()?.kind === "sheet";
export const useDrawerOpen = (): boolean => useOverlay()?.kind === "drawer";
