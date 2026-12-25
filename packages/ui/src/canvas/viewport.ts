import { useCallback, useEffect, useLayoutEffect, useMemo, useRef } from "react";
import { useControlled, useReducedMotion } from "./base.ts";
import type { Viewport } from "./types.ts";

const glideTime = 240;

export interface ViewportControl {
  viewport: Viewport;
  /** 刚写下、还没画出来的也读得到。 */
  read: () => Viewport;
  set: (viewport: Viewport) => void;
  glide: (viewport: Viewport) => void;
}

export function useViewport(value: Viewport | undefined, initial: Viewport | undefined, onChange?: (viewport: Viewport) => void): ViewportControl {
  const [viewport, publish] = useControlled<Viewport>(value, initial ?? { x: 0, y: 0, zoom: 1 }, onChange);
  const latest = useRef(viewport);
  const frame = useRef(0);
  const still = useReducedMotion();
  useLayoutEffect(() => { latest.current = viewport; });
  useEffect(() => () => cancelAnimationFrame(frame.current), []);

  const read = useCallback(() => latest.current, []);
  const write = useCallback((next: Viewport) => {
    const old = latest.current;
    if (old.x === next.x && old.y === next.y && old.zoom === next.zoom) return;
    latest.current = next;
    publish(next);
  }, [publish]);
  const set = useCallback((next: Viewport) => {
    cancelAnimationFrame(frame.current);
    write(next);
  }, [write]);
  const glide = useCallback((to: Viewport) => {
    cancelAnimationFrame(frame.current);
    if (still) {
      write(to);
      return;
    }
    const from = latest.current;
    const start = performance.now();
    // Moving all three together keeps the point that both views share in place.
    const step = (now: number) => {
      const passed = Math.min(1, Math.max(0, (now - start) / glideTime));
      const eased = 1 - (1 - passed) ** 3;
      write(passed === 1 ? to : {
        x: from.x + (to.x - from.x) * eased,
        y: from.y + (to.y - from.y) * eased,
        zoom: from.zoom + (to.zoom - from.zoom) * eased,
      });
      if (passed < 1) frame.current = requestAnimationFrame(step);
    };
    frame.current = requestAnimationFrame(step);
  }, [still, write]);
  return useMemo(() => ({ viewport, read, set, glide }), [viewport, read, set, glide]);
}
