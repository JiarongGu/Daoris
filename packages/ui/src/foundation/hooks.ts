import { createContext, useCallback, useContext, useEffect, useInsertionEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type KeyboardEvent, type Ref, type RefCallback, type RefObject } from "react";
import { stride } from "./focus.ts";
import { isComposing, mergeRefs, writeClipboard } from "./utils.ts";

/** 同 mergeRefs，引用没换时函数也不换，元素不会每次渲染都卸下再装上。refs 的个数要固定。 */
export function useMergedRef<T>(...refs: (Ref<T> | undefined)[]): RefCallback<T> {
  return useCallback(mergeRefs(...refs), refs);
}

/** 总能读到最近一次渲染里的值，给只挂一次的监听、定时器用。读 .current，不必写进依赖。 */
export function useLatestRef<T>(value: T): RefObject<T> {
  const latest = useRef(value);
  // 比所有布局副作用都早，里层组件挂上时调用外层的函数，也不会拿到上一次的。
  useInsertionEffect(() => { latest.current = value; });
  return latest;
}

/** 总是调用最新的函数，引用却不变，放进副作用里不会让它重跑。 */
export function useLatest<A extends unknown[], R>(callback: (...args: A) => R): (...args: A) => R;
export function useLatest<A extends unknown[], R>(callback: ((...args: A) => R) | undefined): (...args: A) => R | undefined;
export function useLatest<A extends unknown[], R>(callback: ((...args: A) => R) | undefined): (...args: A) => R | undefined {
  const latest = useLatestRef(callback);
  return useCallback((...args: A) => latest.current?.(...args), [latest]);
}

/** 一组动作合在一个对象里，引用不变，做事的总是最新的那一份。有哪几个动作变了才换对象。 */
export function useStable<T extends object>(handlers: T): T {
  const latest = useLatestRef(handlers);
  const names = Object.entries(handlers).filter(([, value]) => typeof value === "function").map(([name]) => name).sort().join(" ");
  return useMemo(() => {
    const out: Record<string, unknown> = {};
    for (const name of names ? names.split(" ") : []) {
      out[name] = (...args: unknown[]) => (latest.current as Record<string, ((...args: unknown[]) => unknown) | undefined>)[name]?.(...args);
    }
    return out as T;
  }, [names, latest]);
}

/**
 * 既能交给外面管，也能自己管的值。给了 value 就听外面的，null 和空字符串也算给了。
 * 值没变时不通知；同一个事件里连着设两次，第二次看得见第一次的结果，也可以传函数从现在的值算出新的。
 * 改动是怎么来的这类说明，跟在新值后面一起交给 onChange。
 */
export function useControlled<T, M extends unknown[] = []>(
  value: T | undefined, initial: T | (() => T), onChange?: (next: T, ...meta: M) => void,
): [T, (next: T | ((now: T) => T), ...meta: M) => void] {
  const [own, setOwn] = useState(initial);
  const now = value === undefined ? own : value;
  const known = useLatestRef(now);
  const ahead = useRef<{ value: T } | null>(null);
  const set = useLatest((next: T | ((now: T) => T), ...meta: M) => {
    const from = ahead.current ? ahead.current.value : known.current;
    const result = typeof next === "function" ? (next as (now: T) => T)(from) : next;
    if (Object.is(result, from)) return;
    if (value === undefined) {
      known.current = result;
      setOwn(() => result);
    } else {
      // 外面可能不答应。只在这一个事件里当它已经改了，过后仍以外面给的为准，再按一次照样会问。
      if (!ahead.current) queueMicrotask(() => { ahead.current = null; });
      ahead.current = { value: result };
    }
    onChange?.(result, ...meta);
  });
  return [now, set];
}

export function useMedia(query: string): boolean {
  const subscribe = useCallback((notify: () => void) => {
    const list = window.matchMedia(query);
    list.addEventListener("change", notify);
    return () => list.removeEventListener("change", notify);
  }, [query]);
  return useSyncExternalStore(subscribe, () => window.matchMedia(query).matches, () => false);
}

export const useReducedMotion = (): boolean => useMedia("(prefers-reduced-motion: reduce)");

/**
 * 等一等再出现，出现了就至少留一会儿。
 * 很快就完成的事不闪一下加载；刚出现的加载也不会立刻消失。
 */
export function useDelayed(active: boolean, delay = 180, hold = 400): boolean {
  const [shown, setShown] = useState(active && delay <= 0);
  const since = useRef(0);
  useEffect(() => {
    if (active === shown) return;
    const wait = active ? delay : Math.max(0, hold - (performance.now() - since.current));
    const timer = setTimeout(() => {
      if (active) since.current = performance.now();
      setShown(active);
    }, wait);
    return () => clearTimeout(timer);
  }, [active, shown, delay, hold]);
  return shown;
}

export type CopyState = "idle" | "copied" | "failed";

/** 独立组件用浏览器的剪贴板。桌面窗口可以给所有复制按钮和快捷键提供同一个写入入口。 */
export const ClipboardWriter = createContext(writeClipboard);

/** 写进剪贴板，结果保留片刻再回到平常。 */
export function useCopy(resetAfter = 1600): { state: CopyState; copy: (text: string | (() => string | Promise<string>)) => Promise<boolean> } {
  const [state, setState] = useState<CopyState>("idle");
  const write = useContext(ClipboardWriter);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const mounted = useRef(false);
  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; clearTimeout(timer.current); };
  }, []);
  const copy = useCallback(async (text: string | (() => string | Promise<string>)) => {
    let done = false;
    try { done = await write(typeof text === "string" ? text : await text()); } catch { /* 要复制的内容没拿到 */ }
    if (mounted.current) {
      clearTimeout(timer.current);
      setState(done ? "copied" : "failed");
      timer.current = setTimeout(() => setState("idle"), resetAfter);
    }
    return done;
  }, [resetAfter, write]);
  return { state, copy };
}

export interface ElementSize {
  width: number;
  height: number;
}

/** 元素内容区的实际大小，不含内边距，变化时更新。还没量到时是 undefined。 */
export function useElementSize(ref: RefObject<HTMLElement | null>): ElementSize | undefined {
  const [size, setSize] = useState<ElementSize>();
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node) return;
    const observer = new ResizeObserver(([entry]) => {
      if (!entry) return;
      const { width, height } = entry.contentRect;
      setSize((old) => (old && old.width === width && old.height === height ? old : { width, height }));
    });
    observer.observe(node);
    return () => observer.disconnect();
  }, [ref]);
  return size;
}

/** 元素连内边距的大小，跟着它变。ref 直接交给元素；node 在事件里取用。只在某些时候才出现的元素用它。 */
export function useClientSize<T extends HTMLElement>(): { ref: (element: T | null) => (() => void) | undefined; node: RefObject<T | null>; size: ElementSize } {
  const node = useRef<T | null>(null);
  const [size, setSize] = useState<ElementSize>({ width: 0, height: 0 });
  const ref = useCallback((element: T | null) => {
    if (!element) return undefined;
    node.current = element;
    const read = () => {
      const { clientWidth: width, clientHeight: height } = element;
      setSize((old) => (old.width === width && old.height === height ? old : { width, height }));
    };
    read();
    const observer = new ResizeObserver(read);
    observer.observe(element);
    return () => {
      observer.disconnect();
      node.current = null;
    };
  }, []);
  return { ref, node, size };
}

/** 元素连内边距的宽，只在宽变了时重画。第一次量到之前是 0。 */
export function useWidth(target: RefObject<HTMLElement | null> | HTMLElement | null): number {
  const [width, setWidth] = useState(0);
  useLayoutEffect(() => {
    const node = target instanceof Element ? target : target?.current;
    if (!node) return;
    const read = () => setWidth(node.clientWidth);
    read();
    const observer = new ResizeObserver(read);
    observer.observe(node);
    return () => observer.disconnect();
  }, [target]);
  return width;
}

/*
  全页共用的钟：同一间隔只有一个定时器，对齐到整秒、整分，所有时间一起跳。
  页面看不见时停下，回来时立刻补一次。
*/
interface Clock { subscribe: (notify: () => void) => () => void; now: () => number }
const clocks = new Map<number, Clock>();
const STALE = 1000;

function clockOf(interval: number): Clock {
  const known = clocks.get(interval);
  if (known) return known;
  const listeners = new Set<() => void>();
  let time = Date.now();
  let timer: ReturnType<typeof setTimeout> | undefined;
  const tick = () => { time = Date.now(); listeners.forEach((notify) => notify()); };
  const wait = () => {
    timer = setTimeout(() => { wait(); tick(); }, interval - (Date.now() % interval));
  };
  const stop = () => { clearTimeout(timer); timer = undefined; };
  const follow = () => { stop(); if (!document.hidden) { wait(); tick(); } };
  const clock: Clock = {
    subscribe(notify) {
      const first = listeners.size === 0;
      listeners.add(notify);
      if (first) {
        document.addEventListener("visibilitychange", follow);
        if (!document.hidden) wait();
      }
      // 走得慢的钟，后来的人不必等到下一次才看到准的时间。
      if (Date.now() - time >= STALE) tick();
      return () => {
        listeners.delete(notify);
        if (listeners.size === 0) { stop(); document.removeEventListener("visibilitychange", follow); }
      };
    },
    now() {
      if (listeners.size === 0 && Date.now() - time >= STALE) time = Date.now();
      return time;
    },
  };
  clocks.set(interval, clock);
  return clock;
}

const never = () => () => undefined;

/** 会走的当前时间。interval 为 0 时停住：停在上一次走到的那一刻，从没走过就是第一次渲染的时候。 */
export function useNow(interval = 1000): number {
  const [first] = useState(() => Date.now());
  const held = useRef(first);
  const clock = interval > 0 ? clockOf(interval) : undefined;
  const read = clock ? clock.now : () => held.current;
  const now = useSyncExternalStore(clock ? clock.subscribe : never, read, read);
  useInsertionEffect(() => { held.current = now; });
  return now;
}

export interface Typeahead {
  /** 记下一个字，返回到现在为止连着打的那一串。 */
  (char: string): string;
  /** 还在接着打，这时的空格是要找的字，不是选中。 */
  typing: () => boolean;
}

/** 键入定位：七百毫秒内连着敲的算同一个词。配 findByPrefix 用。 */
export function useTypeahead(): Typeahead {
  const [typeahead] = useState(() => {
    let text = "";
    let last = 0;
    const typing = () => text !== "" && Date.now() - last < 700;
    return Object.assign((char: string) => {
      text = typing() ? text + char : char;
      last = Date.now();
      return text;
    }, { typing });
  });
  return typeahead;
}

export interface RovingOptions {
  /** 参与方向键移动的元素。 */
  selector: string;
  orientation?: "horizontal" | "vertical" | "both";
  /** 到头之后回到另一端。 */
  loop?: boolean;
  /** 焦点移过去之后做什么，比如直接选中。 */
  onMove?: (element: HTMLElement) => void;
}

/**
 * 一组控件只占一个 Tab 位，方向键、Home、End 在里面走。
 * 返回容器的 onKeyDown；哪一个的 tabIndex 是 0 由使用者决定。
 */
export function useRoving({ selector, orientation = "horizontal", loop = true, onMove }: RovingOptions) {
  const moved = useLatest(onMove);
  return useCallback((event: KeyboardEvent<HTMLElement>) => {
    if (event.defaultPrevented || isComposing(event) || event.altKey || event.ctrlKey || event.metaKey) return;
    const items = [...event.currentTarget.querySelectorAll<HTMLElement>(selector)].filter((item) => !item.matches(":disabled, [aria-disabled='true']"));
    const at = items.indexOf((event.target as HTMLElement).closest<HTMLElement>(selector) as HTMLElement);
    if (items.length === 0 || at < 0) return;
    const to = stride(event.key, at, items.length, { orientation, loop });
    if (to === null) return;
    event.preventDefault();
    const target = items[to];
    if (!target || target === items[at]) return;
    target.focus();
    moved(target);
  }, [selector, orientation, loop, moved]);
}
