import { useLayoutEffect, useRef } from "react";
import type { RefObject } from "react";
import { useActing } from "../../foundation/act.ts";
import type { Acting } from "../../foundation/act.ts";
import { useNow as useClock, useWidth as useMeasuredWidth } from "../../foundation/hooks.ts";
import { prefersStill } from "../../foundation/utils.ts";
import type { TimeInput } from "../types.ts";
import { toTime } from "../../foundation/format.ts";
import { useWorkspaceWords } from "../words.ts";

export { useAnnouncer } from "../../foundation/announce.ts";
export { useControlled, useLatestRef as useLatest } from "../../foundation/hooks.ts";

/** 每半分钟走一次的「现在」；给了固定值就不走，便于截图和测试。 */
export function useNow(fixed?: TimeInput): number {
  const now = useClock(fixed === undefined ? 30_000 : 0);
  return fixed === undefined ? now : toTime(fixed);
}

export interface ActionState extends Pick<Acting, "run" | "clear"> {
  /** 正在进行的动作名；空闲时为 null。 */
  pending: string | null;
  error: string | null;
}

export function useAction(): ActionState {
  const { busy, problem, run, clear } = useActing(useWorkspaceWords().failed);
  return { pending: busy ?? null, error: problem ?? null, run, clear };
}

/** 容器自己的宽度，不看窗口；还没量到时为 null。 */
export function useWidth(ref: RefObject<HTMLElement | null>): number | null {
  return useMeasuredWidth(ref) || null;
}

/** 文本框随内容长高，上限交给 CSS 的 max-height。 */
export function useAutoGrow(ref: RefObject<HTMLTextAreaElement | null>, value: string): void {
  useLayoutEffect(() => {
    const el = ref.current;
    if (!el) return;
    el.style.height = "auto";
    el.style.height = `${el.scrollHeight + (el.offsetHeight - el.clientHeight)}px`;
  }, [ref, value]);
}

export interface Landing {
  id: string;
  left: number;
  top: number;
}

interface Point {
  x: number;
  y: number;
}

function placeWithin(el: HTMLElement, host: HTMLElement): Point {
  let x = 0;
  let y = 0;
  let node: HTMLElement | null = el;
  while (node && node !== host) {
    x += node.offsetLeft;
    y += node.offsetTop;
    node = node.offsetParent as HTMLElement | null;
  }
  return { x, y };
}

/**
 * 顺序变化时，让 [data-shift] 元素从旧位置滑到新位置。
 * 用 offset 量，不受滚动和正在进行的动画影响。landing 给出松手时拖影的位置，卡片从那里落下。
 * host 必须是定位元素。
 */
export function useShift(host: RefObject<HTMLElement | null>, landing?: RefObject<Landing | null>): void {
  const before = useRef(new Map<string, Point>());
  useLayoutEffect(() => {
    const root = host.current;
    if (!root) return;
    const still = prefersStill();
    const after = new Map<string, Point>();
    for (const el of root.querySelectorAll<HTMLElement>("[data-shift]")) {
      const id = el.dataset.shift;
      if (!id || el.offsetParent === null) continue;
      const at = placeWithin(el, root);
      after.set(id, at);
      const landed = landing?.current?.id === id ? landing.current : null;
      if (still) continue;
      const from = before.current.get(id);
      let dx = 0;
      let dy = 0;
      if (landed) {
        const box = el.getBoundingClientRect();
        dx = landed.left - box.left;
        dy = landed.top - box.top;
      } else if (from) {
        dx = from.x - at.x;
        dy = from.y - at.y;
      }
      if (Math.abs(dx) < 1 && Math.abs(dy) < 1) continue;
      el.animate(
        [{ transform: `translate(${dx}px, ${dy}px)` }, { transform: "none" }],
        { duration: 190, easing: "cubic-bezier(0.2, 0, 0.1, 1)" },
      );
    }
    before.current = after;
    // 卡片落进收起的列时用不上，也不能留到下次
    if (landing) landing.current = null;
  });
}
