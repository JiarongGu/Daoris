import { createContext, useEffect, useSyncExternalStore } from "react";

const key = "daoris.rail";
const listeners = new Set<() => void>();

/// Whether the owner has the session rail shown (it is, until they hide it); kept for the window. Below 80rem the stylesheet keeps it closed whatever this says.
const shown = (): boolean => localStorage.getItem(key) !== "hidden";

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function toggleRail(): void {
  localStorage.setItem(key, shown() ? "hidden" : "shown");
  for (const listener of [...listeners]) listener();
}

export function useRailShown(): boolean {
  return useSyncExternalStore(subscribe, shown);
}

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

/// What the rail's rows call to open an agent's output over the cards (the id of the output row).
export const OpenOutput = createContext<(id: string) => void>(() => {});

/// Brings a row of the place into view (a digest line's place in the story).
export function jump(id: string): void {
  document.querySelector(`[data-row="${CSS.escape(id)}"]`)?.scrollIntoView({ block: "center" });
}
