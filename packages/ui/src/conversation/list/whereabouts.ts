// Where the open conversation stands beside what the list shows: in sight, further up, further down, or put away with its group.
import { useEffect, useState, type RefObject } from "react";

export type Whereabouts = "above" | "below" | "folded";

/** Undefined while it is in sight. `shown` is anything that changes when the rows do. */
export function useWhereabouts(room: RefObject<HTMLElement | null>, id: string | undefined, active: boolean, shown: unknown): Whereabouts | undefined {
  const [where, setWhere] = useState<Whereabouts>();
  useEffect(() => {
    const box = room.current;
    if (!box || !active || id === undefined || typeof IntersectionObserver === "undefined") { setWhere(undefined); return; }
    let frame = 0;
    const look = () => {
      const node = box.querySelector(`[data-row="${CSS.escape(id)}"]`);
      // While it is renamed or about to be deleted its row is a form, which is in sight all the same.
      if (!node) { setWhere(box.querySelector("[data-naming], [data-removing]") ? undefined : "folded"); return; }
      // Behind a dialog the whole page is inert, and nothing in the list has folded.
      if (box.contains(node.closest("[inert]"))) { setWhere("folded"); return; }
      // A room keeps its own heading on top, under the one of its project.
      const row = node.getBoundingClientRect(), view = box.getBoundingClientRect(), over = node.closest("section section") ? 56 : 24;
      if (!view.height) return;
      setWhere(row.bottom < view.top + over ? "above" : row.top > view.bottom - 12 ? "below" : undefined);
    };
    const soon = () => { cancelAnimationFrame(frame); frame = requestAnimationFrame(look); };
    look();
    box.addEventListener("scroll", soon, { passive: true });
    // A group that folds changes what is in sight without a scroll.
    box.addEventListener("transitionend", soon);
    const watch = new MutationObserver(soon), size = new ResizeObserver(soon);
    watch.observe(box, { subtree: true, attributes: true, attributeFilter: ["inert"], childList: true });
    size.observe(box);
    return () => {
      cancelAnimationFrame(frame);
      box.removeEventListener("scroll", soon);
      box.removeEventListener("transitionend", soon);
      watch.disconnect();
      size.disconnect();
    };
  }, [room, id, active, shown]);
  return where;
}
