import type { Key } from "../gen/contract.ts";

/// One key the window answers: what it is (`id` is a command row's id where a row of the palette is what it does), the combo as printed, the place it goes to, the
/// strip row that words it where one does (a region's toggle), and for the keys no row stands for, the words that say what it does.
export type Binding = { id: string; combo: string; go?: string; row?: string; say?: Key };

/// The window's bindings, the one table (Ctrl stands for the Command key too): the palette, the sheet that lists these, one key for each place the core's shell lists
/// (Ctrl+1 for the first, in the order it lists them), the strip's two region toggles and the assistant's key (the only keys that wear Alt), and Esc, which closes what floats.
export function bindingsFor(places: readonly string[]): readonly Binding[] {
  return [
    { id: "palette", combo: "Ctrl+K", say: "keys.palette" },
    { id: "keys", combo: "Ctrl+/", say: "keys.keys" },
    { id: "side", combo: "Ctrl+B", row: "strip/side" },
    { id: "rail", combo: "Ctrl+Alt+B", row: "strip/rail" },
    { id: "assistant", combo: "Ctrl+Alt+I", say: "keys.assistant" },
    ...places.slice(0, 9).map((place, at) => ({ id: `command/place/${place}`, combo: `Ctrl+${at + 1}`, go: place })),
    { id: "close", combo: "Esc", say: "keys.close" },
  ];
}

/// The combo a command row is pressed by, where it has one.
export function comboOf(table: readonly Binding[], id: string): string | undefined {
  return table.find((b) => b.id === id)?.combo;
}

type Pressed = Pick<KeyboardEvent, "key" | "ctrlKey" | "metaKey" | "shiftKey" | "altKey"> & { isComposing?: boolean; keyCode?: number };

/// Whether a key belongs to an input method that is composing (the flag, or the key code 229 some browsers send instead): it is never a command, and not Enter.
export function composing(event: { isComposing?: boolean; keyCode?: number }): boolean {
  return event.isComposing === true || event.keyCode === 229;
}

/// The binding a key press is, or null. A key pressed while an input method composes is never one. A place key is not one while the focus is in a field (`typing`),
/// where the combo is the owner's to type and moving away would lose the draft.
export function binding(event: Pressed, table: readonly Binding[], typing = false): Binding | null {
  if (composing(event)) return null;
  if (event.key === "Escape") return table.find((b) => b.id === "close") ?? null;
  if (!(event.ctrlKey || event.metaKey) || event.shiftKey) return null;
  const bound = table.find((b) => b.combo === `Ctrl+${event.altKey ? "Alt+" : ""}${event.key.toUpperCase()}`) ?? null;
  return typing && bound?.go ? null : bound;
}

/// Whether the focus is in something the owner types in.
export function typingNow(): boolean {
  const at = document.activeElement;
  return at instanceof HTMLElement && (at.isContentEditable || at instanceof HTMLInputElement || at instanceof HTMLTextAreaElement || at instanceof HTMLSelectElement);
}
