import { useCallback, useLayoutEffect, useRef } from "react";
import { useLatest } from "../../foundation/hooks.ts";
import { graphemes, isApple } from "../../foundation/utils.ts";

/** 控件的三档尺寸。同一行里用同一档，边线就能对齐。 */
export type { Size } from "../../foundation/utils.ts";
export { formatBytes } from "../../foundation/format.ts";
export { useControlled, useLatest as useEvent, useMergedRef } from "../../foundation/hooks.ts";
/** mod 是主修饰键：苹果电脑是 ⌘，其余是 Ctrl。 */
export { clamp, commandKey as mod, cx, isComposing as composing, moveItem, newId } from "../../foundation/utils.ts";

export const isMac = isApple();

/** 一次改动是怎么来的。所有控件的 onValueChange 都把它放在第二个参数里。 */
export type ChangeReason =
  | "type"
  | "pick"
  | "clear"
  | "step"
  | "paste"
  | "drag"
  | "create"
  | "remove"
  | "move"
  | "commit";

export interface ChangeMeta {
  reason: ChangeReason;
}

export type ValueChange<T> = (value: T, meta: ChangeMeta) => void;

/** 按人眼看到的字数算：一个表情、一个带声调的字母都是一个。 */
export function countText(text: string): number {
  if (!text) return 0;
  // 纯 ASCII 和常用汉字没有组合字符，不必逐个切分
  if (!graphemes || /^[\n\x20-\x7e\u3000-\u30ff\u4e00-\u9fff\uff00-\uffef]*$/.test(text)) return text.length;
  let total = 0;
  for (const _ of graphemes.segment(text)) total += 1;
  return total;
}

export function sliceText(text: string, limit: number): string {
  if (countText(text) <= limit) return text;
  if (!graphemes) return text.slice(0, limit);
  let out = "";
  let total = 0;
  for (const { segment } of graphemes.segment(text)) {
    if (total >= limit) break;
    out += segment;
    total += 1;
  }
  return out;
}

/** 全角数字、字母与标点转成半角。中文输入法下填数字、端口、验证码时用。 */
export function halfWidth(text: string): string {
  return text
    .replace(/[\uff01-\uff5e]/g, (char) => String.fromCharCode(char.charCodeAt(0) - 0xfee0))
    .replace(/\u3000/g, " ")
    .replace(/。/g, ".");
}

export function sameValue(a: unknown, b: unknown): boolean {
  if (Object.is(a, b)) return true;
  if (typeof a !== "object" || typeof b !== "object" || !a || !b) return false;
  if (a instanceof Date && b instanceof Date) return a.getTime() === b.getTime();
  if (Array.isArray(a) || Array.isArray(b)) {
    return Array.isArray(a) && Array.isArray(b) && a.length === b.length && a.every((item, i) => sameValue(item, b[i]));
  }
  const proto = Object.getPrototypeOf(a);
  if (proto !== Object.prototype && proto !== null) return false;
  if (Object.getPrototypeOf(b) !== proto) return false;
  const left = Object.keys(a);
  const right = Object.keys(b);
  return left.length === right.length
    && left.every((key) => key in b && sameValue((a as Record<string, unknown>)[key], (b as Record<string, unknown>)[key]));
}

/** 按住不放时先停一下，再越走越快。松开、移出、失焦都会停。 */
export function useHold(step: () => void) {
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const run = useLatest(step);
  const stop = useCallback(() => {
    if (timer.current !== null) clearTimeout(timer.current);
    timer.current = null;
  }, []);
  useLayoutEffect(() => stop, [stop]);
  const start = useCallback(() => {
    stop();
    run();
    let wait = 110;
    const again = () => {
      run();
      wait = Math.max(28, wait * 0.9);
      timer.current = setTimeout(again, wait);
    };
    timer.current = setTimeout(again, 380);
  }, [run, stop]);
  return { start, stop };
}
