import { useCallback, useEffect, useRef, useState, type MouseEvent, type PointerEvent } from "react";

export type CardState = "closed" | "peek" | "pinned";

/**
 * 指针停一停就看一眼，按下去就留住。
 * 看一眼时焦点不动，移开就收；留住之后焦点进卡片，按 Escape 或点外面才收。
 */
export function useHoverCard(delay = 280) {
  const [state, setState] = useState<CardState>("closed");
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const wait = useCallback((next: CardState, after: number) => {
    clearTimeout(timer.current);
    timer.current = setTimeout(() => setState((now) => (now === "pinned" ? now : next)), after);
  }, []);
  useEffect(() => () => clearTimeout(timer.current), []);
  const close = useCallback(() => { clearTimeout(timer.current); setState("closed"); }, []);
  return {
    state,
    close,
    trigger: {
      onPointerEnter: (event: PointerEvent) => { if (event.pointerType !== "touch") wait("peek", delay); },
      onPointerLeave: () => wait("closed", 160),
      onClick: (event: MouseEvent) => {
        event.stopPropagation();
        clearTimeout(timer.current);
        setState((now) => (now === "pinned" ? "closed" : "pinned"));
      },
    },
    card: {
      onPointerEnter: () => clearTimeout(timer.current),
      onPointerLeave: () => wait("closed", 160),
    },
  };
}
