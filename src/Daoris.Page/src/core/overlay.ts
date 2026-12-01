import { useSyncExternalStore } from "react";

/// What floats over the window now: the palette (`side` when it is the side panel's own search) or the shortcuts sheet; nothing when neither.
export type Overlay = { kind: "palette"; side: boolean } | { kind: "keys" } | null;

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

/// Closes what floats and returns the focus to where it was.
export function close(): void {
  if (!shown) return;
  shown = null;
  for (const listener of [...listeners]) listener();
  back?.focus();
  back = null;
}
