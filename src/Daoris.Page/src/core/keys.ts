import type { KeyboardEvent } from "react";

type Press = { key: string; keyCode: number; isComposing?: boolean; nativeEvent?: { isComposing: boolean } };

/// Whether a key press still belongs to the input method. Chromium reports the press that ends a composition as 229 after it says composing is
/// over, so both are asked. Every key handler in the window asks here first.
export const composing = (event: Press) =>
  event.keyCode === 229 || !!event.isComposing || !!event.nativeEvent?.isComposing;

const steps = { vertical: { ArrowUp: -1, ArrowDown: 1 }, horizontal: { ArrowLeft: -1, ArrowRight: 1 } } as const;

/// Where an arrow, Home or End leads in a list of `count`, round its ends, or nothing for any other key. From outside the list (`-1`) an arrow
/// enters at the end it comes from.
export function stride(key: string, index: number, count: number, axis: keyof typeof steps): number | undefined {
  if (!count) return undefined;
  if (key === "Home") return 0;
  if (key === "End") return count - 1;
  const step = (steps[axis] as Record<string, number>)[key];
  if (!step) return undefined;
  return index < 0 ? step > 0 ? 0 : count - 1 : (index + step + count) % count;
}

/// Moves the focus along the items of a list with the arrow keys, Home and End. True when the key was one of them and the focus stood on an item.
export function along(event: KeyboardEvent<HTMLElement>, selector: string): boolean {
  const keys = ["ArrowDown", "ArrowUp", "Home", "End"];
  if (composing(event) || event.altKey || event.ctrlKey || event.metaKey || !keys.includes(event.key)) return false;
  const items = [...event.currentTarget.querySelectorAll<HTMLElement>(selector)], at = items.indexOf(event.target as HTMLElement);
  if (at < 0) return false;
  event.preventDefault();
  const next = { ArrowDown: Math.min(at + 1, items.length - 1), ArrowUp: Math.max(at - 1, 0), Home: 0, End: items.length - 1 }[event.key]!;
  items[next]!.focus();
  return true;
}
