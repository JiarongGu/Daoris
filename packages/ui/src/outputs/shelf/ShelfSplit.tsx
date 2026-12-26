/*
  清单和正在读的一样东西。窄的时候叠着，一次看一个；够宽就并排。
  清单一直在，不拆也不重取：回去时滚到哪里、展开了哪几组、找的词都还在，焦点落回打开它的那一行。
  读过的每一件也记着读到哪里，翻过去再翻回来接着读。整个撤掉再回来，把同一份 memory 给它就行。
*/
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { createContext, use, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { useWidth, useMergedRef } from "../../foundation/hooks.ts";
import { createShelfMemory, keepRead, Remembered, returnTo, type ShelfMemory } from "./memory.ts";
import "../styles/parts.css";
import "../styles/shelf.css";

const Beside = createContext(false);
/** 清单旁边或上面开着阅读区。清单照它决定卡片要不要收成一行。 */
export const Reading = createContext<"beside" | "over" | undefined>(undefined);
/** 清单就在旁边看得见，不用再给回去的按钮。 */
export const useBesideShelf = () => use(Beside);
/** 正有一件打开着：和清单并排，或者盖住了清单。 */
export const useReadingShelf = () => use(Reading);

export interface ShelfSplitProps extends RootProps {
  list: ReactNode;
  /** 正在读哪一样。没读过的从头看起，读过的回到上次的地方；没有就只有清单。 */
  reading?: string | undefined;
  /** 阅读区的名字。 */
  label: string;
  /** 不接着上次读到的地方，例如要从指定的一行看起。 */
  fresh?: boolean;
  /** 记着这张清单和读过的几件。用 `createShelfMemory()` 做一份，切走再回来还给它同一份。不给就只在挂着的时候记得。 */
  memory?: ShelfMemory | undefined;
  /** 够这么宽就并排。 */
  splitAt?: number;
  children?: ReactNode;
}

export function ShelfSplit({ list, reading, label, fresh, memory: given, splitAt = 720, children, className, style, ref }: ShelfSplitProps) {
  const root = useRef<HTMLDivElement>(null), lists = useRef<HTMLDivElement>(null), pane = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(root, ref);
  const split = useWidth(root) >= splitAt, covered = reading !== undefined && !split, beside = reading !== undefined && split;
  const [own] = useState(createShelfMemory), memory = given ?? own;
  // 打开它的那一行，回来时要用。名字对得上的不一定还在，例如它被收进了一组里。
  const from = useRef<HTMLElement | null>(null), last = useRef(reading);

  // 正在往回滚的时候，中途经过的高度不算人读到的地方。
  const listing = useRef(false), returning = useRef(false);
  useLayoutEffect(() => {
    if (!pane.current || reading === undefined) return;
    returning.current = true;
    return returnTo(pane.current, fresh ? 0 : memory.read.get(reading) ?? 0, () => { returning.current = false; });
  // 只在换了一件时：同一件里改看别的一行，或者从头看，都由里面的内容自己滚。
  }, [reading, memory]);
  // 并排时清单收窄成一行一件，高度另算；铺开的时候才记，也才回去。
  useLayoutEffect(() => {
    if (!lists.current || beside) return;
    listing.current = true;
    return returnTo(lists.current, memory.top, () => { listing.current = false; });
  }, [beside, memory]);
  useEffect(() => {
    const was = last.current;
    last.current = reading;
    // 在阅读区里翻到了别的一件，回来就落在最后读的那一行，不是当初按的那一行。
    const row = reading === undefined ? null : lists.current?.querySelector<HTMLElement>("[data-outputs-item][aria-current]");
    if (row && !row.closest("li")?.contains(from.current)) from.current = row;
    if (was === reading) return;
    // 只接住被换掉的那个按钮丢下的焦点。人在别处，或者正在清单里挑，都不动它。
    const at = document.activeElement;
    if (split) { if (reading !== undefined && was !== undefined && at === document.body) pane.current?.focus({ preventScroll: true }); return; }
    if (at && at !== document.body && !lists.current?.contains(at)) return;
    if (reading !== undefined) { pane.current?.focus({ preventScroll: true }); return; }
    const target = from.current?.isConnected ? from.current : lists.current?.querySelector<HTMLElement>("[data-outputs-stop][tabindex='0']");
    target?.focus();
  }, [reading, split]);

  return (
    <div style={style} ref={outer} className={cx("du-outputs-split", className)} data-split={split || undefined} data-reading={reading === undefined ? undefined : true}>
      <div ref={lists} className="du-outputs-split-list" inert={covered} data-away={covered || undefined}
        onScroll={(event) => { if (event.target === event.currentTarget && !beside && !listing.current) memory.top = event.currentTarget.scrollTop; }}
        onClickCapture={(event) => { from.current = (event.target as HTMLElement).closest<HTMLElement>("button, a"); }}>
        <Reading value={reading === undefined ? undefined : split ? "beside" : "over"}><Remembered value={memory}>{list}</Remembered></Reading>
      </div>
      {reading !== undefined && <div ref={pane} role="region" aria-label={label} tabIndex={-1} className="du-outputs-split-pane"
        onScroll={(event) => { if (event.target === event.currentTarget && !returning.current) keepRead(memory, reading, event.currentTarget.scrollTop); }}><Beside value={split}>{children}</Beside></div>}
    </div>
  );
}
