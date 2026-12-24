// 一张清单只占一个 Tab 位：正开着的那一行，或者方向键走到的那一行。行里的按钮跟着这一行走，到了这一行再按 Tab 才进去。
import { useLayoutEffect, useRef, type FocusEvent, type KeyboardEvent, type RefObject } from "react";
import { useRoving } from "../../foundation/hooks.ts";

const steps: Record<string, (columns: number) => number> = { ArrowLeft: () => -1, ArrowRight: () => 1, ArrowUp: (columns) => -columns, ArrowDown: (columns) => columns };
/** 卡片里左右走一张，上下走一排。走出去了不管，由整张清单接着走。 */
function acrossCards(event: KeyboardEvent<HTMLElement>) {
  const step = steps[event.key], card = (event.target as HTMLElement).closest<HTMLElement>("[data-outputs-stop]")?.closest<HTMLElement>("[data-card]");
  if (!step || !card || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
  const cards = [...card.parentElement!.querySelectorAll<HTMLElement>(":scope > [data-card]")];
  const to = cards[cards.indexOf(card) + step(cards.filter((one) => one.offsetTop === cards[0]!.offsetTop).length)];
  if (!to) return;
  event.preventDefault();
  to.querySelector<HTMLElement>("[data-outputs-stop]")?.focus();
}

/** 能停的地方写 data-outputs-stop，它代表哪一样写 data-outputs-item。返回的两个接到清单的根上。 */
export function useStops(root: RefObject<HTMLElement | null>, current: string | undefined) {
  const active = useRef<Element>(null);
  const settle = () => {
    const stops = [...root.current?.querySelectorAll<HTMLElement>("[data-outputs-stop]") ?? []];
    const chosen = stops.find((node) => node === active.current) ?? stops.find((node) => node.dataset.outputsItem === current) ?? stops.find((node) => node.dataset.outputsItem) ?? stops[0];
    for (const node of stops) {
      node.tabIndex = node === chosen ? 0 : -1;
      for (const act of node.parentElement?.matches(".du-outputs-row-line") ? node.parentElement.querySelectorAll<HTMLElement>("button:not([data-outputs-stop])") : []) act.tabIndex = node.tabIndex;
    }
  };
  useLayoutEffect(settle);
  const along = useRoving({ selector: "[data-outputs-stop]", orientation: "vertical", loop: false });
  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => { acrossCards(event); along(event); };
  const onFocus = (event: FocusEvent) => {
    const stop = event.target.closest("[data-outputs-stop]") ?? event.target.closest(".du-outputs-row-line")?.querySelector("[data-outputs-stop]");
    if (stop && stop !== active.current) { active.current = stop; settle(); }
  };
  return { onKeyDown, onFocus };
}
