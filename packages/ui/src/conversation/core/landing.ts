// Going to a place in the flow. The folds around it open first, what draws only its own view is brought to the line, and the place is put right until it stays.
import { useCallback, useEffect, useRef, useState, type RefObject } from "react";
import { firstRect } from "../../documents/core/dom.ts";
import { calm, topOf, type Follow, type Spot } from "./follow";
import { drawNear, locate, nearest, paintFound, partIn, uncover, type Sought } from "./find";
import { useLatest } from "./hooks";
import type { Seeking } from "./Seek";

export interface Goal {
  sought: Sought;
  /** The very thing to go to, when the caller holds it. */
  target?: Element | Range;
  /** Its beginning goes to the top, so it can be read from there. */
  start?: boolean;
  /** One of several looked at in turn: what opened for it closes when the next is gone to, and whoever leads marks the words. */
  passing?: boolean;
  /** Told once it stands still. `drawn` is false when the words themselves are not in the flow. */
  onArrive?: (row: HTMLElement, drawn: boolean) => void;
}

export interface Landing {
  land: (goal: Goal) => void;
  stop: () => void;
  /** Takes the mark away and leaves everything open that is open. */
  rest: () => void;
  /** The line that was being read before the jump. */
  back: Spot | undefined;
  forget: () => void;
}

/** Room for the ways at the lower edge. */
const footRoom = 64, longest = 1600, staying = 4;
const idle = () => {};

export function useLanding(room: RefObject<HTMLElement | null>, find: (entry: string) => HTMLElement | null | undefined, follow: Follow, clear: () => number, seeking: Seeking): Landing {
  const [back, setBack] = useState<Spot>(), latest = useLatest({ find, follow, clear }), halt = useRef(idle), unmark = useRef(idle);
  // Several jumps without reading in between are one trip, and the way back leads to where it began.
  const trip = useRef<{ from?: Spot }>(undefined);

  const stop = useCallback(() => halt.current(), []), rest = useCallback(() => { unmark.current(); seeking.keep(); }, [seeking]), forget = useCallback(() => { trip.current = undefined; setBack(undefined); }, []);

  useEffect(() => {
    const view = room.current;
    if (!view) return;
    const own = ["wheel", "touchmove", "pointerdown", "keydown"] as const;
    const moved = (event: Event) => {
      if (event instanceof KeyboardEvent && (event.altKey || ["Alt", "Control", "Shift", "Meta"].includes(event.key))) return;
      halt.current();
      trip.current = undefined;
    };
    for (const name of own) view.addEventListener(name, moved, { passive: true, capture: true });
    return () => { for (const name of own) view.removeEventListener(name, moved, { capture: true }); halt.current(); unmark.current(); };
  }, [room]);

  const land = useCallback(({ sought, target, start = false, passing = false, onArrive }: Goal) => {
    const view = room.current, { follow } = latest.current;
    if (!view) return;
    halt.current();
    unmark.current();
    trip.current ??= { from: follow.following ? undefined : follow.spot() };
    let frame = 0, over = false, looked = 0, still = 0, put = 0, at = view.scrollTop, to: Element | Range | undefined, close = idle;
    const from = trip.current.from, began = performance.now(), height = view.clientHeight;
    const end = () => {
      if (over) return;
      over = true;
      halt.current = idle;
      cancelAnimationFrame(frame);
      view.removeAttribute("data-seeking");
      latest.current.follow.note();
    };
    halt.current = end;
    follow.lead();
    // What opens on the way there is simply open; a fold that is still moving would carry the place away.
    view.setAttribute("data-seeking", "");
    seeking.go(sought, passing);

    const drawn = () => target ?? (sought.text ? locate(row()!, sought) : undefined), row = () => latest.current.find(sought.entry);
    /** How far the view has to move. Nothing, when the place can be read where it is. */
    const off = () => {
      const box = firstRect(to!), top = box.top - topOf(view), least = latest.current.clear();
      if (!start && top >= least && top + box.height <= view.clientHeight - footRoom) return 0;
      return top - (start ? least : Math.max(least, (view.clientHeight - box.height) * .35));
    };
    const arrived = () => {
      const node = row();
      end();
      if (!node) return;
      const exact = !sought.text || !!target || to instanceof Range;
      if (from && Math.abs(latest.current.follow.strayed(from)) > height * .75) setBack(old => old ?? from);
      if (sought.text) {
        const undo = to instanceof Range ? passing ? idle : paintFound(to) : sign(to as Element), timer = passing ? undefined : setTimeout(() => unmark.current(), 6000);
        unmark.current = () => { unmark.current = idle; clearTimeout(timer); undo(); close(); };
      } else unmark.current = () => { unmark.current = idle; close(); };
      onArrive?.(node, exact);
    };
    const watch = () => {
      if (view.scrollTop !== at) { at = view.scrollTop; still = 0; } else still++;
      if (still >= staying || performance.now() - began > longest) {
        // The words may have been drawn anew on the way, and rows that were only guessed at have their own height now.
        if (to instanceof Range && (!to.startContainer.isConnected || to.collapsed) && row()) to = drawn() ?? to;
        const by = off();
        if (Math.abs(by) <= 2 || ++put > 4) return arrived();
        view.scrollTop += by;
        if (Math.abs(view.scrollTop - at) < 1) return arrived();
        still = 0;
        at = view.scrollTop;
      }
      frame = requestAnimationFrame(watch);
    };
    const seek = () => {
      if (over) return;
      const own = row();
      if (!own) return end();
      const anchor = own.querySelector(`[data-anchor="${CSS.escape(sought.entry)}"]`) ?? own;
      to = drawn();
      if (!to && sought.text && looked++ < (partIn(own, sought.part) ? 24 : 6)) {
        // A view inside the flow draws its lines only once it is on screen itself.
        if (looked === 2) view.scrollTop += topOf(partIn(own, sought.part) ?? anchor) - topOf(view) - latest.current.clear();
        if (looked % 6 === 3) drawNear(own, sought);
        frame = requestAnimationFrame(seek);
        return;
      }
      to ??= nearest(own, sought.part) ?? anchor;
      close = uncover(to, view);
      const by = off(), far = Math.abs(by);
      if (far > 1) view.scrollTo({ top: view.scrollTop + by, behavior: !calm() && far < view.clientHeight * (passing ? 1 : 4) ? "smooth" : "auto" });
      at = view.scrollTop;
      frame = requestAnimationFrame(watch);
    };
    // The folds are drawn open before anything queued after them runs.
    queueMicrotask(seek);
  }, [room, latest, seeking]);

  return { land, stop, rest, back, forget };
}

/** What stands for words that are not drawn here. */
function sign(node: Element): () => void {
  node.setAttribute("data-sought", "");
  return () => node.removeAttribute("data-sought");
}
