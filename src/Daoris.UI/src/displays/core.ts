import { useLayoutEffect, useMemo, useRef } from "react";
import type { Display, DisplayBlock, DisplayRenderer, DisplayRendererEntry, DisplayRenderers } from "./types.ts";

/* 不画东西的部分：认块、找画法、沿用没变的内容、挑出这个位置要放的显示。 */

/** 帮 TypeScript 从 read 推出 Draw 收到的值，运行时原样返回。 */
export const displayRenderer = <T,>(renderer: DisplayRenderer<T>): DisplayRenderer<T> => renderer;

/** 种类来自外面，写成 constructor 也不能摸到对象自带的东西。 */
export function findRenderer(renderers: DisplayRenderers | undefined, kind: string): DisplayRendererEntry {
  if (typeof renderers === "function") return renderers(kind);
  return renderers && Object.hasOwn(renderers, kind) ? renderers[kind] : undefined;
}

/** 是不是一块内容。来源可能写错，格子里也可能是别的值。 */
export const isDisplayBlock = (value: unknown): value is DisplayBlock =>
  typeof value === "object" && value !== null && "kind" in value && typeof value.kind === "string";

/** 每块的名字，同一层里不会重。前面插进一块别的种类时，后面的仍是原来的名字。 */
export function blockKeys(blocks: readonly DisplayBlock[]): string[] {
  const used = new Map<string, number>();
  return blocks.map((block) => {
    const name = block.key === undefined ? block.kind : `${block.kind}#${block.key}`;
    const count = used.get(name) ?? 0;
    used.set(name, count + 1);
    return count ? `${name}:${count}` : name;
  });
}

const isPlain = (value: object): boolean => {
  const kind: unknown = Object.getPrototypeOf(value);
  return (kind === Object.prototype || kind === null) && !("$$typeof" in value);
};

/**
 * 新的一份里和旧的相同的部分，沿用旧的对象，没变的块就不重画。
 * 只比较普通对象和数组；日期、React 元素和类的实例原样换新。绕回自己的数据也不会转不出来。
 */
export function keepSame<T>(before: unknown, after: T, inside: WeakSet<object> = new WeakSet()): T {
  if (Object.is(before, after) || typeof before !== "object" || typeof after !== "object" || before === null || after === null) return after;
  if (inside.has(after)) return after;
  if (Array.isArray(before) !== Array.isArray(after)) return after;
  if (!Array.isArray(after) && !(isPlain(before) && isPlain(after))) return after;
  inside.add(after);
  const old = before as Record<string, unknown>;
  const fresh = after as Record<string, unknown>;
  const keys = Object.keys(fresh);
  if (Array.isArray(after) && keys.length !== after.length) return after;
  let same = keys.length === Object.keys(old).length;
  let some = false;
  const values = keys.map((key) => {
    const value = Object.hasOwn(old, key) ? keepSame(old[key], fresh[key], inside) : fresh[key];
    if (!Object.hasOwn(old, key) || !Object.is(value, old[key])) same = false;
    if (!Object.is(value, fresh[key])) some = true;
    return value;
  });
  inside.delete(after);
  if (same) return before as T;
  if (!some) return after;
  return (Array.isArray(after) ? values : Object.fromEntries(keys.map((key, at) => [key, values[at]]))) as T;
}

/** 每次拿到新的一份，都和上次显示的那份对一遍。内容一样时返回的就是同一个对象。 */
export function useKept<T>(next: T): T {
  const last = useRef<unknown>(undefined);
  const kept = useMemo(() => keepSame(last.current, next), [next]);
  useLayoutEffect(() => { last.current = kept; }, [kept]);
  return kept;
}

/** 这个位置要放哪些：slot 相同，并且到处都在，或者就属于眼前这个地方。 */
export const displaysIn = (displays: readonly Display[], slot: string, place?: string): Display[] =>
  displays.filter((display) => display.slot === slot && (display.place === undefined || display.place === place));
