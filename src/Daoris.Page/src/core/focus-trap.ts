import { useEffect, type RefObject } from "react";

const focusable = "a[href], button:not([disabled]), input:not([disabled]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex='-1'])";

/// Where Tab goes inside a box that holds the focus: from the last to the first (and Shift+Tab the other way), and from outside the box into it. `found` are the box's
/// focusable things in order, `current` the one that has the focus now (or none); the answer is the index to focus, or none where the browser's own step stays inside.
export function nextStop(found: number, current: number, back: boolean): number | null {
  if (found === 0) return null;
  if (current < 0) return back ? found - 1 : 0;
  if (back && current === 0) return found - 1;
  if (!back && current === found - 1) return 0;
  return null;
}

/// Holds the focus inside `box` while `active`: it takes the focus on arriving (its first focusable, else the box itself) and Tab cycles within it. Leaving, and
/// where the focus returns to, is the overlay's (`core/overlay.ts`), which remembers the opener.
export function useFocusTrap(box: RefObject<HTMLElement | null>, active: boolean): void {
  useEffect(() => {
    const element = box.current;
    if (!active || !element) return;
    const things = (): HTMLElement[] => [...element.querySelectorAll<HTMLElement>(focusable)].filter((e) => e.getClientRects().length > 0);
    if (!element.hasAttribute("tabindex")) element.tabIndex = -1;
    (things()[0] ?? element).focus();
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Tab") return;
      const list = things();
      const stop = nextStop(list.length, list.indexOf(document.activeElement as HTMLElement), event.shiftKey);
      if (list.length === 0) { event.preventDefault(); element.focus(); }
      else if (stop !== null) { event.preventDefault(); list[stop]?.focus(); }
    };
    addEventListener("keydown", onKey);
    return () => removeEventListener("keydown", onKey);
  }, [box, active]);
}
