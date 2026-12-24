import { useEffect, useRef } from "react";
import { composing } from "./keys.ts";

export const keys = {
  back: "Alt+ArrowLeft", forward: "Alt+ArrowRight", search: "Ctrl+K", list: "Ctrl+B", beside: "Ctrl+Alt+B",
  inspect: "Ctrl+Shift+E", new: "Ctrl+N", folder: "Ctrl+O", settings: "Ctrl+,", model: "Ctrl+Shift+M", help: "F1", escape: "Escape",
} as const;

export type Shortcut = keyof typeof keys;
const commands = new Map(Object.entries(keys).map(([id, stroke]) => [stroke.toLowerCase(), id as Shortcut]));

/// The window's own keys, by what they do. A key that belongs to an input method is never one of them.
export function shortcut(event: Pick<KeyboardEvent, "key" | "altKey" | "ctrlKey" | "metaKey" | "shiftKey" | "isComposing" | "keyCode">): Shortcut | undefined {
  if (composing(event) || event.metaKey) return;
  const stroke = (event.ctrlKey ? "ctrl+" : "") + (event.altKey ? "alt+" : "") + (event.shiftKey ? "shift+" : "") + event.key.toLowerCase();
  return commands.get(stroke);
}

/// `act` answers whether it took the key. One it leaves goes on to whatever has the focus, and a held key acts once. Every key but Escape is the
/// window's before anything on the page sees it. Escape is the window's last: a menu, a form or a field that has something to close takes it first.
/// The two buttons at the side of a mouse go back and forward as well.
export function useShortcuts(act: (name: Shortcut) => boolean) {
  const latest = useRef(act);
  latest.current = act;
  useEffect(() => {
    function press(event: KeyboardEvent, last: boolean) {
      const name = shortcut(event);
      if (!name || last !== (name === "escape") || last && event.defaultPrevented) return;
      if (event.repeat) { if (!last) event.preventDefault(); return; }
      if (!latest.current(name)) return;
      event.preventDefault();
      event.stopPropagation();
    }
    const first = (event: KeyboardEvent) => press(event, false), rest = (event: KeyboardEvent) => press(event, true);
    const side = (event: MouseEvent) => {
      if (event.button !== 3 && event.button !== 4) return;
      event.preventDefault();
      latest.current(event.button === 3 ? "back" : "forward");
    };
    window.addEventListener("keydown", first, true);
    window.addEventListener("keydown", rest);
    window.addEventListener("mouseup", side);
    return () => {
      window.removeEventListener("mouseup", side);
      window.removeEventListener("keydown", first, true);
      window.removeEventListener("keydown", rest);
    };
  }, []);
}
