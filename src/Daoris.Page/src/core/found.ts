import { useLayoutEffect, type RefObject } from "react";
import type { Screen } from "./store.ts";

/// Brings the line a visit leads to into view and marks it until the reader moves on. A line folded into a stretch of work is found by
/// the line that holds it, and every fold around it opens.
export function useFound({ line, rows }: Screen, area: RefObject<HTMLElement | null>) {
  useLayoutEffect(() => {
    const place = area.current;
    if (!line || !place) return;
    // A conversation finds its own lines. Only the page's own controls are looked through here.
    const drawn = (id: string) => [...place.querySelectorAll<HTMLElement>(`[data-row="${CSS.escape(id)}"]`)].find(row => !row.closest('[class^="du-"]'));
    const element = drawn(line.row) ??
      [...rows.values()].flatMap(row => row.children.includes(line.row) ? drawn(row.id) ?? [] : [])[0];
    if (!element) return;
    for (let fold = element.closest("details"); fold; fold = fold.parentElement?.closest("details") ?? null) fold.open = true;
    const own = line.inside && element.querySelector("details");
    if (own) own.open = true;
    if (!element.hasAttribute("tabindex")) element.tabIndex = -1;
    element.dataset.found = "";
    element.focus({ preventScroll: true });
    element.scrollIntoView({ block: element.offsetHeight > place.clientHeight / 2 ? "start" : "center" });
    // A transcript follows its foot until a scroll says otherwise. Say so before its next layout takes the reader back down.
    element.closest("[data-scroll]")?.dispatchEvent(new Event("scroll"));
    const clear = () => { delete element.dataset.found; };
    element.addEventListener("blur", clear, { once: true });
    return () => {
      element.removeEventListener("blur", clear);
      clear();
    };
  }, [line]);
}

/// The first line in front of the reader, to come back to.
export function standing(area: HTMLElement | null): string | undefined {
  const scroller = area?.querySelector(".du-conversation-flow-room, [data-scroll]");
  if (!scroller) return;
  const { top } = scroller.getBoundingClientRect();
  // An entry of a conversation goes by the row it was drawn from.
  const { row, entry } = [...scroller.querySelectorAll<HTMLElement>("[data-row], [data-entry]")].find(line => line.getBoundingClientRect().bottom > top)?.dataset ?? {};
  return row ?? entry;
}
