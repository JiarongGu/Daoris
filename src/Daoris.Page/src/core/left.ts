import { useLayoutEffect, type RefObject } from "react";
import type { Stop } from "./store.ts";

/// Shows a page where it was left, and a new one from its top. A conversation keeps its own place, so only Home and Settings are read here.
export function useLeftAt(stop: Stop | undefined, area: RefObject<HTMLElement | null>) {
  useLayoutEffect(() => {
    const page = area.current, scroller = page?.querySelector<HTMLElement>("[data-scroll]");
    if (!stop || !scroller || stop.place !== "home" && stop.place !== "settings") return;
    const goal = stop.top ?? 0, reach = () => { if (scroller.scrollTop < goal) scroller.scrollTop = goal; };
    scroller.scrollTop = goal;
    const note = ({ target }: Event) => { if (target instanceof HTMLElement && target.dataset.scroll) stop.top = target.scrollTop; };
    page!.addEventListener("scroll", note, true);
    // Some of a page is read again on the way back and comes late, so it goes on to where it was as it grows, until the reader moves it.
    const grown = new MutationObserver(reach), moved = () => grown.disconnect(), moves = ["wheel", "pointerdown", "keydown"];
    if (scroller.scrollTop < goal) grown.observe(scroller, { childList: true, subtree: true });
    for (const move of moves) window.addEventListener(move, moved, { capture: true, passive: true });
    return () => {
      page!.removeEventListener("scroll", note, true);
      for (const move of moves) window.removeEventListener(move, moved, true);
      moved();
    };
  }, [stop]);
}
