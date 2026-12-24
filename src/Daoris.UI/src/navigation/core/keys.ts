/** Keys: what the input method owns, where arrows lead, and how a shortcut is read, matched and written. */

import { isApple } from "../../foundation/utils.ts";

export { isTyping as editable, stride, type Stride } from "../../foundation/focus.ts";
export { isApple as isMac, isComposing as composing } from "../../foundation/utils.ts";

// Shortcuts. "Mod+Shift+P" is one stroke; "Mod+K Mod+S" is two pressed one after the other. Mod is ⌘ on a Mac and Ctrl elsewhere.

export interface Stroke { key: string; ctrl: boolean; meta: boolean; alt: boolean; shift: boolean }

const names: Record<string, string> = {
  esc: "escape", return: "enter", del: "delete", space: " ", spacebar: " ", plus: "+", comma: ",",
  up: "arrowup", down: "arrowdown", left: "arrowleft", right: "arrowright", pgup: "pageup", pgdn: "pagedown",
};

export function parseStroke(text: string, onMac = isApple()): Stroke {
  const stroke: Stroke = { key: "", ctrl: false, meta: false, alt: false, shift: false };
  // A trailing "+" is the key itself: "Mod++".
  const parts = text.endsWith("++") ? [...text.slice(0, -2).split("+"), "+"] : text === "+" ? ["+"] : text.split("+");
  for (const part of parts) {
    const word = part.trim().toLowerCase();
    if (word === "mod") stroke[onMac ? "meta" : "ctrl"] = true;
    else if (word === "ctrl" || word === "control") stroke.ctrl = true;
    else if (word === "meta" || word === "cmd" || word === "command" || word === "win") stroke.meta = true;
    else if (word === "alt" || word === "option") stroke.alt = true;
    else if (word === "shift") stroke.shift = true;
    else stroke.key = names[word] ?? (part === " " ? " " : word);
  }
  return stroke;
}

export const parseShortcut = (text: string, onMac = isApple()) => text.trim().split(/\s+/).map(part => parseStroke(part, onMac));

const punctuation: Record<string, string> = {
  Minus: "-", Equal: "=", BracketLeft: "[", BracketRight: "]", Backslash: "\\", Semicolon: ";", Quote: "'",
  Backquote: "`", Comma: ",", Period: ".", Slash: "/", Space: " ",
};
function keyOfCode(code = ""): string {
  if (/^Key[A-Z]$/.test(code)) return code.slice(3).toLowerCase();
  if (/^(Digit|Numpad)\d$/.test(code)) return code.slice(-1);
  return punctuation[code] ?? "";
}

type Press = { key: string; code?: string; ctrlKey: boolean; metaKey: boolean; altKey: boolean; shiftKey: boolean };

/**
 * Whether a press is this stroke. The key's own letter is asked first; its place on the board answers only when the letter is not a plain
 * one: a Chinese full-width mark, ⌥ on a Mac, or a digit under Shift.
 */
export function matchesStroke(event: Press, stroke: Stroke): boolean {
  if (event.ctrlKey !== stroke.ctrl || event.metaKey !== stroke.meta || event.altKey !== stroke.alt) return false;
  const key = event.key.toLowerCase();
  if (key === stroke.key) {
    // "?" already says Shift on the boards that need it.
    const mark = stroke.key.length === 1 && !/[a-z0-9 ]/.test(stroke.key);
    return mark || event.shiftKey === stroke.shift;
  }
  if (/^[a-z0-9]$/.test(key)) return false;
  return event.shiftKey === stroke.shift && !!stroke.key && keyOfCode(event.code) === stroke.key;
}

/** The stroke a press makes, or null while only modifiers are held. */
export function strokeOf(event: Press): Stroke | null {
  if (["Control", "Shift", "Alt", "Meta", "AltGraph", "CapsLock", "Process", "Dead", "Unidentified"].includes(event.key) && !keyOfCode(event.code)) return null;
  const placed = keyOfCode(event.code), own = event.key.toLowerCase();
  const key = /^[a-z0-9]$/.test(own) || own.length > 1 && own !== "process" && own !== "dead" ? own : placed || own;
  return { key, ctrl: event.ctrlKey, meta: event.metaKey, alt: event.altKey, shift: event.shiftKey };
}

const cap = (key: string) => key === " " ? "Space" : key.startsWith("arrow") ? "Arrow" + key[5]!.toUpperCase() + key.slice(6)
  : key === "pageup" ? "PageUp" : key === "pagedown" ? "PageDown" : key.length === 1 ? key.toUpperCase() : key[0]!.toUpperCase() + key.slice(1);

/** The text a stroke is kept as. It reads back to the same stroke on this machine, and Mod keeps it right on the other kind. */
export function strokeText(stroke: Stroke, onMac = isApple()): string {
  const mod = onMac ? stroke.meta : stroke.ctrl;
  return [mod && "Mod", onMac && stroke.ctrl && "Ctrl", !onMac && stroke.meta && "Meta", stroke.alt && "Alt", stroke.shift && "Shift", cap(stroke.key)]
    .filter(Boolean).join("+");
}

export const sameStroke = (a: Stroke, b: Stroke) =>
  a.key === b.key && a.ctrl === b.ctrl && a.meta === b.meta && a.alt === b.alt && a.shift === b.shift;
