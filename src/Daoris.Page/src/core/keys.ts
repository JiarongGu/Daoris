import { useEffect } from "react";
import type { Key } from "../gen/contract.ts";
import { close, overlay, show } from "./overlay.ts";
import { go } from "./router.ts";

/// One key the window answers: what it is (`id` is a command row's id where a row of the palette is what it does), the combo as printed, the place it goes to, and
/// for the keys no row stands for, the words that say what it does.
export type Binding = { id: string; combo: string; go?: string; say?: Key };

/// The window's bindings, the one table (Ctrl stands for the Command key too): the palette, the sheet that lists these, the places, and Esc, which closes what floats.
export const bindings: readonly Binding[] = [
  { id: "palette", combo: "Ctrl+K", say: "keys.palette" },
  { id: "keys", combo: "Ctrl+/", say: "keys.keys" },
  { id: "command/place/home", combo: "Ctrl+1", go: "home" },
  { id: "command/place/asks", combo: "Ctrl+2", go: "asks" },
  { id: "command/place/studio", combo: "Ctrl+3", go: "studio" },
  { id: "close", combo: "Esc", say: "keys.close" },
];

/// The combo a command row is pressed by, where it has one.
export function comboOf(id: string): string | undefined {
  return bindings.find((b) => b.id === id)?.combo;
}

type Pressed = Pick<KeyboardEvent, "key" | "ctrlKey" | "metaKey" | "shiftKey" | "altKey"> & { isComposing?: boolean; keyCode?: number };

/// The binding a key press is, or null. A key pressed while an input method composes (the flag, or the key code 229 some browsers send instead) is never one: it
/// belongs to the composition.
export function binding(event: Pressed): Binding | null {
  if (event.isComposing || event.keyCode === 229) return null;
  if (event.key === "Escape") return bindings.find((b) => b.id === "close") ?? null;
  if (!(event.ctrlKey || event.metaKey) || event.shiftKey || event.altKey) return null;
  return bindings.find((b) => b.combo === `Ctrl+${event.key.toUpperCase()}`) ?? null;
}

/// Answers the bindings wherever the focus is: the palette and the sheet open (and close) over the window, a place binding goes there, Esc closes what floats.
export function useKeys(): void {
  useEffect(() => {
    const listen = (event: KeyboardEvent) => {
      const bound = binding(event);
      if (!bound) return;
      if (bound.id === "close") { close(); return; }
      event.preventDefault();
      if (bound.go) { close(); go(bound.go); return; }
      const open = overlay();
      if (open?.kind === bound.id) close();
      else show(bound.id === "keys" ? { kind: "keys" } : { kind: "palette", side: false });
    };
    addEventListener("keydown", listen);
    return () => removeEventListener("keydown", listen);
  }, []);
}
