import { useEffect, useLayoutEffect, useRef, useState } from "react";
import type { Store } from "./store.ts";

/// Whether the keyboard is in words that one key should not put out of sight: a field with something in it, or a change that is not saved.
export function writing(store: Store, at = document.activeElement) {
  if (at?.closest("[data-row=draft]") && store.editor.dirty()) return true;
  return at instanceof HTMLTextAreaElement || at instanceof HTMLInputElement && !["checkbox", "radio"].includes(at.type) ? !!at.value
    : at instanceof HTMLElement && at.isContentEditable && !!at.textContent.trim();
}

/// The name of something new, typed into a page and not yet used. It outlives the page, as every other word the person has typed does.
export function useNewName(store: Store, what: string): [string, (name: string) => void] {
  const box = "new/" + what;
  return [store.actions.draft(box).text, name => store.actions.edit(box, { text: name })];
}

/// Whether the person is typing in the box of this place. Nothing takes the box from under their hands: what waits for its place has it once they go on
/// to something outside `around`, when this part draws again.
export function useTyping(place: string, box: () => Element | null | undefined, around = box) {
  const drawn = useRef(place), [, leave] = useState(0);
  const typing = drawn.current === place && !!box()?.contains(document.activeElement);
  useLayoutEffect(() => { drawn.current = place; });
  useEffect(() => {
    if (!typing) return;
    const left = ({ relatedTarget }: FocusEvent) => { if (!around()?.contains(relatedTarget as Node | null)) leave(count => count + 1); };
    document.addEventListener("focusout", left);
    return () => document.removeEventListener("focusout", left);
  }, [typing]);
  return typing;
}
