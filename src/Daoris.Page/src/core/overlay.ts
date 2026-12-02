import { useSyncExternalStore } from "react";

/// What floats over the window now: the palette (`side` when it is the side panel's own search), the shortcuts sheet, the side panel as a drawer (under 64rem) or the
/// rail as a sheet (where it has no room beside the pane, `core/rail.ts`); nothing when none. One thing at a time: Esc closes it, and the focus goes back to where it was.
export type Overlay = { kind: "palette"; side: boolean } | { kind: "keys" } | { kind: "drawer" } | { kind: "sheet" } | null;

let shown: Overlay = null;
let back: HTMLElement | null = null;   // where the focus was, so closing returns it there
const listeners = new Set<() => void>();

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/// The overlay open now.
export function useOverlay(): Overlay {
  return useSyncExternalStore(subscribe, () => shown);
}

export function overlay(): Overlay {
  return shown;
}

/// Opens an overlay, remembering where the focus was; opening one over another keeps the first place.
export function show(next: NonNullable<Overlay>): void {
  if (!shown) back = document.activeElement instanceof HTMLElement ? document.activeElement : null;
  shown = next;
  for (const listener of [...listeners]) listener();
}

/// Opens an overlay of this kind, or closes it where it is the one open (a press that opens a thing opens it again to put it away).
export function toggle(next: NonNullable<Overlay>): void {
  if (shown?.kind === next.kind) close();
  else show(next);
}

/// Closes what floats and returns the focus to where it was.
export function close(): void {
  if (!shown) return;
  shown = null;
  for (const listener of [...listeners]) listener();
  back?.focus();
  back = null;
}

/// Closes the drawer or the rail's sheet where one is open (a place was entered), and nothing else: a palette that is open stays.
export function closeAside(): void {
  if (shown?.kind === "drawer" || shown?.kind === "sheet") close();
}
