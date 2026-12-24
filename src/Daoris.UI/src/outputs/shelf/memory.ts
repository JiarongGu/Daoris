// 离开再回来时要认得的：哪几组开着、展开到几行、在找什么、滚到哪里，以及每一件读到哪里。
// 只是一份普通数据，由使用者拿着；换一张清单就换一份。
import { createContext, useState } from "react";

export interface ShelfMemory {
  turned: Readonly<Record<string, boolean>>;
  /** 每组展开到几行。 */
  shown: Readonly<Record<string, number>>;
  query: string;
  /** 最后读的那一件。 */
  last: string | undefined;
  /** 清单滚到哪里。 */
  top: number;
  /** 上次一共几行，还没取到时照着占位。 */
  rows: number;
  /** 每一件读到哪里，最近读的在后面。 */
  read: Map<string, number>;
}

export const createShelfMemory = (): ShelfMemory => ({ turned: {}, shown: {}, query: "", last: undefined, top: 0, rows: 0, read: new Map() });

/** 只给清单，不给阅读区：正在读的文件夹有它自己的一份。 */
export const Remembered = createContext<ShelfMemory | undefined>(undefined);

/** 界面上的一个值，同时记进去。 */
export function useRemembered<K extends "turned" | "shown" | "query">(memory: ShelfMemory, key: K): [ShelfMemory[K], (next: ShelfMemory[K]) => void] {
  const [value, set] = useState(memory[key]);
  return [value, (next) => { memory[key] = next; set(next); }];
}

export function keepRead(memory: ShelfMemory, id: string, top: number) {
  // 重新放一次就排到最后，满了先忘最久没读的。
  memory.read.delete(id);
  memory.read.set(id, top);
  if (memory.read.size > 60) memory.read.delete(memory.read.keys().next().value!);
}

const hands = ["wheel", "touchstart", "pointerdown", "keydown"] as const;

/** 回到原来的高度。内容还在来就跟着等，够高了、人动手了或者等久了都停下，停下时说一声。返回的用来提前停。 */
export function returnTo(node: HTMLElement, top: number, onDone: () => void): () => void {
  node.scrollTop = top;
  if (node.scrollTop >= top - 1) { onDone(); return () => {}; }
  let over = false;
  const stop = () => {
    if (over) return;
    over = true;
    sizes.disconnect(); children.disconnect(); clearTimeout(timer);
    for (const hand of hands) node.removeEventListener(hand, stop);
    onDone();
  };
  const sizes = new ResizeObserver(() => { node.scrollTop = top; if (node.scrollTop >= top - 1) stop(); });
  const watch = () => { sizes.disconnect(); for (const child of node.children) sizes.observe(child); };
  const children = new MutationObserver(watch), timer = setTimeout(stop, 5000);
  children.observe(node, { childList: true });
  for (const hand of hands) node.addEventListener(hand, stop, { passive: true });
  watch();
  return stop;
}
