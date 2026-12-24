import { useCallback, type Ref, type RefCallback } from "react";

/** 三档常用尺寸，按钮、标签、头像、提示都用同一组名字。 */
export type Size = "sm" | "md" | "lg";

/** 语义：neutral 平常，accent 主色，其余表达结果或提醒。 */
export type Tone = "neutral" | "accent" | "success" | "warning" | "danger" | "info";

/** 间距档位，对应 --du-space-*。 */
export type Space = 0 | "half" | 1 | "1h" | 2 | 3 | 4 | 5 | 6 | 8 | 10 | 12 | 16;

type ClassPart = string | false | null | undefined | 0;

/** 拼类名，假值略过。 */
export function cx(...parts: ClassPart[]): string {
  return parts.filter(Boolean).join(" ");
}

export function space(value: Space | undefined): string | undefined {
  return value === undefined ? undefined : `var(--du-space-${value})`;
}

/** 数字当像素，字符串原样。 */
export function length(value: number | string | undefined): string | undefined {
  return typeof value === "number" ? `${value}px` : value;
}

/** 先走使用者的处理，使用者 preventDefault 之后组件自己的不再执行。 */
export function chain<E extends { defaultPrevented: boolean }>(theirs: ((event: E) => void) | undefined, ours: (event: E) => void) {
  return (event: E) => {
    theirs?.(event);
    if (!event.defaultPrevented) ours(event);
  };
}

/** 一个元素要交给几处引用时合成一个。React 19 的清理函数照样执行。 */
export function mergeRefs<T>(...refs: (Ref<T> | undefined)[]): RefCallback<T> {
  return (node) => {
    const cleanups = refs.map((ref) => {
      if (!ref) return undefined;
      if (typeof ref === "function") {
        const cleanup = ref(node);
        return typeof cleanup === "function" ? cleanup : () => { ref(null); };
      }
      ref.current = node;
      return () => { ref.current = null; };
    });
    return () => cleanups.forEach((cleanup) => cleanup?.());
  };
}

/** 同 mergeRefs，引用没换时函数也不换，元素不会每次渲染都卸下再装上。refs 的个数要固定。 */
export function useMergedRef<T>(...refs: (Ref<T> | undefined)[]): RefCallback<T> {
  return useCallback(mergeRefs(...refs), refs);
}

interface KeyState { isComposing?: boolean; keyCode?: number }

/** 输入法还在选字。这时的回车、方向键和 Escape 属于输入法，不属于界面。React 事件和原生事件都收。 */
export function isComposing(event: KeyState | { nativeEvent: KeyState }): boolean {
  const native = "nativeEvent" in event ? event.nativeEvent : event;
  return native.isComposing === true || native.keyCode === 229;
}

/** 收进 low 到 high 之间。上限比下限还小时取下限：空列表得 0，放不下的浮层靠起点对齐。 */
export const clamp = (value: number, low: number, high: number): number => Math.max(low, Math.min(value, high));

/** 把一项从 from 挪到 to，返回新数组。to 是拿走它之后的位置。 */
export function moveItem<T>(list: readonly T[], from: number, to: number): T[] {
  const next = list.slice();
  const taken = next.splice(from, 1);
  next.splice(clamp(to, 0, next.length), 0, ...taken);
  return next;
}

let made = 0;
/** 这个页面里不会重的标识。要在几台机器之间合并的内容另外加随机数。 */
export const newId = (prefix = "id"): string => `${prefix}-${Date.now().toString(36)}-${(made += 1).toString(36)}`;

export const isThenable = (value: unknown): value is PromiseLike<unknown> =>
  typeof value === "object" && value !== null && "then" in value && typeof value.then === "function";

/** 失败的原因，一句能给人看的话。对方没说清楚就用 fallback。 */
export function reasonOf(error: unknown, fallback: string): string {
  const said = error instanceof Error ? error.message : typeof error === "string" ? error : "";
  return said.trim() ? said : fallback;
}

/** 按人眼看到的字切：一个表情、一个带声调的字母都是一个。环境不支持时是 null，退回按字符算。 */
export const graphemes: Intl.Segmenter | null = typeof Intl !== "undefined" && "Segmenter" in Intl ? new Intl.Segmenter("zh", { granularity: "grapheme" }) : null;

/** 最近的能上下滚动的外层，没有就是整页。 */
export function scrollerOf(node: Element): HTMLElement {
  for (let at = node.parentElement; at && at !== document.body; at = at.parentElement) {
    const { overflowY } = getComputedStyle(at);
    if ((overflowY === "auto" || overflowY === "scroll") && at.scrollHeight > at.clientHeight + 1) return at;
  }
  return (document.scrollingElement as HTMLElement | null) ?? document.documentElement;
}

/** 放进正则里按原样匹配。 */
export const escapePattern = (text: string): string => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

/** 系统里要求少一点动画。渲染时用 useReducedMotion，事件和命令里用它。 */
export const prefersStill = (): boolean =>
  typeof matchMedia === "function" && matchMedia("(prefers-reduced-motion: reduce)").matches;

/** 写进剪贴板，返回成没成。没有权限或不是安全来源时，退到选中再复制的老办法。 */
export async function writeClipboard(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    const back = document.activeElement;
    const area = document.createElement("textarea");
    area.value = text;
    area.style.cssText = "position:fixed;inset:0 auto auto 0;opacity:0;pointer-events:none";
    // 模态对话框外面的元素选不中，放进焦点所在的那一个。
    (back?.closest("dialog") ?? document.body).append(area);
    area.select();
    let done = false;
    try { done = document.execCommand("copy"); } catch { /* 两种办法都不行，如实说没成 */ }
    area.remove();
    if (back instanceof HTMLElement) back.focus({ preventScroll: true });
    return done;
  }
}

/** 一段文字落到 1 到 8 号分类色上，同一个名字永远同一个颜色。 */
export function hueOf(text: string): number {
  let hash = 2166136261;
  for (const char of text) hash = Math.imul(hash ^ (char.codePointAt(0) ?? 0), 16777619);
  return ((hash >>> 0) % 8) + 1;
}

/** 头像上的字：汉字取末一字（两字以上姓名取最后两字由 count 决定），西文取首字母。 */
export function initials(name: string, count: 1 | 2 = 1): string {
  const trimmed = name.trim();
  if (!trimmed) return "";
  if (/\p{Script=Han}/u.test(trimmed)) {
    const han = [...trimmed].filter((char) => /\p{Script=Han}/u.test(char));
    return han.slice(-count).join("");
  }
  const words = trimmed.split(/[\s._-]+/u).filter(Boolean);
  const first = [...(words[0] ?? "")][0] ?? "";
  const last = count === 2 && words.length > 1 ? [...(words[words.length - 1] ?? "")][0] ?? "" : "";
  return (first + last).toUpperCase();
}

let apple: boolean | undefined;
export function isApple(): boolean {
  if (apple !== undefined) return apple;
  if (typeof navigator === "undefined") return false;
  const named = (navigator as { userAgentData?: { platform?: string } }).userAgentData?.platform;
  return apple = /mac|iphone|ipad/i.test(named || navigator.platform || navigator.userAgent);
}

/** 主修饰键按着没有：苹果电脑是 ⌘，其余是 Ctrl。 */
export const commandKey = (event: { metaKey: boolean; ctrlKey: boolean }): boolean => isApple() ? event.metaKey : event.ctrlKey;
