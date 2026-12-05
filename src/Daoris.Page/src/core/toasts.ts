import { useSyncExternalStore } from "react";

export type Toast = { id: number; tone: "ok" | "error"; text: string };

let shown: Toast[] = [];
let last = 0;
const listeners = new Set<() => void>();
const tell = () => listeners.forEach((l) => l());

export function dismiss(id: number): void {
  shown = shown.filter((t) => t.id !== id);
  tell();
}

/// Says a short outcome in a toast that leaves by itself. A press that was refused is said where it was pressed, not here.
export function toast(tone: Toast["tone"], text: string): void {
  const id = ++last;
  shown = [{ id, tone, text }];   // one at a time: a later outcome replaces the one standing
  tell();
  setTimeout(() => dismiss(id), tone === "error" ? 8000 : 4000);
}

export function useToasts(): Toast[] {
  return useSyncExternalStore((l) => { listeners.add(l); return () => listeners.delete(l); }, () => shown);
}
