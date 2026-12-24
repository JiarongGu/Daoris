import { useEffect, useRef, type RefObject } from "react";
import type { EntryNavigation, Row } from "../gen/views.ts";
import type { Store } from "./store.ts";

export function readPosition(nav: EntryNavigation, view: {
  focused: boolean; visible: boolean; foot: boolean; ready: boolean;
}, visitingMark?: number) {
  if (!view.focused || !view.visible || !view.foot || !view.ready) return;
  if (nav.marked && nav.marked !== visitingMark) return;
  if (nav.seen < nav.position || nav.marked) return nav.position;
}

/// Reports what the person has read once it is really in front of them: a focused window, a place no drawer covers and, in a
/// conversation, its foot (`foot`). `behind` says that the foot came into view or left it.
export function useSeen(store: Store, { id, navigation: nav }: Row, area: RefObject<HTMLElement | null>,
  foot: (area: HTMLElement) => boolean = () => true, behind = false) {
  const visiting = useRef(nav?.marked);
  const { status, refusal } = store.read();
  const ready = !!status?.ready && !refusal;
  useEffect(() => {
    const el = area.current;
    if (!el || !nav || behind || !ready) return;
    let timer: number;
    const report = () => {
      // Coalesce streamed fragments. Recheck focus and geometry at delivery,
      // including after a drawer has covered the place.
      clearTimeout(timer);
      timer = window.setTimeout(() => {
        const position = readPosition(nav, {
          ready, focused: document.hasFocus(),
          visible: document.visibilityState === "visible" && el.clientHeight > 0 && !el.closest("[inert]"),
          foot: foot(el),
        }, visiting.current);
        if (position) void store.actions.run(id, position, "seen", { mark: nav.marked });
      }, nav.unread ? 0 : 250);
    };
    report();
    window.addEventListener("focus", report, true);
    document.addEventListener("visibilitychange", report);
    return () => {
      clearTimeout(timer);
      window.removeEventListener("focus", report, true);
      document.removeEventListener("visibilitychange", report);
    };
  }, [store, id, nav, behind, ready]);
}
