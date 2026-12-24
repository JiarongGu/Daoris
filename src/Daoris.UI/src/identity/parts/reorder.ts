import { useRef, useState, type KeyboardEvent, type PointerEvent } from "react";
import { announce, isComposing } from "./shared.ts";

export interface ReorderOptions {
  ids: readonly string[];
  onMove: (id: string, to: number) => void;
  /** 移完念给读屏的话。 */
  say?: (id: string, at: number, count: number) => string;
}

/** 按住把手拖，或者在把手上按方向键。Esc 放弃这次拖动。 */
export function useReorder({ ids, onMove, say }: ReorderOptions) {
  const list = useRef<HTMLUListElement>(null), [held, setHeld] = useState<{ id: string; to: number }>();
  const move = (id: string, to: number) => {
    const next = Math.min(ids.length - 1, Math.max(0, to));
    if (next === ids.indexOf(id)) return;
    onMove(id, next);
    if (say) announce(say(id, next + 1, ids.length));
  };
  return {
    list,
    item: (id: string) => {
      const at = ids.indexOf(id), from = held ? ids.indexOf(held.id) : -1;
      const mark = held && held.id !== id && at === held.to ? (held.to > from ? "after" : "before") : undefined;
      return { "data-reorder": id, "data-held": held?.id === id || undefined, "data-drop": mark };
    },
    handle: (id: string) => ({
      onKeyDown: (event: KeyboardEvent) => {
        if (isComposing(event) || event.altKey || event.ctrlKey || event.metaKey) return;
        if (event.key === "Escape" && held) { event.stopPropagation(); setHeld(undefined); return; }
        const at = ids.indexOf(id), to = { ArrowUp: at - 1, ArrowDown: at + 1, Home: 0, End: ids.length - 1 }[event.key];
        if (to === undefined) return;
        event.preventDefault();
        move(id, to);
      },
      onPointerDown: (event: PointerEvent<HTMLElement>) => {
        if (event.button !== 0) return;
        event.currentTarget.setPointerCapture(event.pointerId);
        setHeld({ id, to: ids.indexOf(id) });
      },
      onPointerMove: (event: PointerEvent<HTMLElement>) => {
        if (held?.id !== id || !list.current) return;
        const rows = [...list.current.querySelectorAll<HTMLElement>(":scope > [data-reorder]")].filter((row) => row.dataset.reorder !== id);
        const to = rows.filter((row) => { const box = row.getBoundingClientRect(); return box.top + box.height / 2 < event.clientY; }).length;
        if (to !== held.to) setHeld({ id, to });
      },
      onPointerUp: () => { if (held?.id === id) { setHeld(undefined); move(id, held.to); } },
      onPointerCancel: () => setHeld(undefined),
    }),
  };
}
