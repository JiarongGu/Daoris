import { useCallback, useEffect, useState, type RefObject } from "react";
import { clamp } from "../../foundation/utils.ts";
import type { Area, Rect } from "../types.ts";

export interface TextSelection {
  text: string;
  /** 选区在视口里的位置。 */
  rect: Rect;
  /** 选区所在的元素，用来推断是哪一段、哪一页。 */
  element: Element | null;
}

/** 跟着容器里的文字选区走：松开鼠标或键盘选完才报告，选区没了就是 undefined。 */
export function useTextSelection(container: RefObject<HTMLElement | null>, enabled = true): [TextSelection | undefined, () => void] {
  const [selection, setSelection] = useState<TextSelection>();
  useEffect(() => {
    if (!enabled) { setSelection(undefined); return; }
    let pressing = false;
    const read = () => {
      const box = container.current;
      const now = document.getSelection();
      const text = now?.toString().trim() ?? "";
      if (!box || !now || now.rangeCount === 0 || now.isCollapsed || !text) { setSelection(undefined); return; }
      const range = now.getRangeAt(0);
      if (!box.contains(range.commonAncestorContainer)) return;
      const rect = range.getBoundingClientRect();
      const node = range.commonAncestorContainer;
      setSelection({
        text,
        rect: { left: rect.left, top: rect.top, width: rect.width, height: rect.height },
        element: node instanceof Element ? node : node.parentElement,
      });
    };
    const down = (event: PointerEvent) => { pressing = event.target instanceof Node && Boolean(container.current?.contains(event.target)); };
    const up = () => { if (pressing) { pressing = false; setTimeout(read); } };
    const changed = () => {
      if (pressing) return;
      // 焦点进了输入框，浏览器会收起页面上的选区；这时人正在写要求，选中的内容还算数。
      const active = document.activeElement;
      if (active instanceof HTMLElement && (active.isContentEditable || active.matches("input, textarea, select"))) return;
      if (document.getSelection()?.isCollapsed !== false) setSelection(undefined);
    };
    const keyed = (event: KeyboardEvent) => { if (event.shiftKey || event.key === "Shift" || event.key === "a") read(); };
    document.addEventListener("pointerdown", down, true);
    document.addEventListener("pointerup", up, true);
    document.addEventListener("selectionchange", changed);
    document.addEventListener("keyup", keyed, true);
    return () => {
      document.removeEventListener("pointerdown", down, true);
      document.removeEventListener("pointerup", up, true);
      document.removeEventListener("selectionchange", changed);
      document.removeEventListener("keyup", keyed, true);
    };
  }, [container, enabled]);
  const clear = useCallback(() => { document.getSelection()?.removeAllRanges(); setSelection(undefined); }, []);
  return [selection, clear];
}

const share = (value: number) => clamp(value, 0, 1);

/** 两个视口点之间的区域，换成容器里 0 到 1 的比例。 */
export function areaBetween(box: Rect, from: { x: number; y: number }, to: { x: number; y: number }): Area {
  const x1 = share((Math.min(from.x, to.x) - box.left) / box.width);
  const x2 = share((Math.max(from.x, to.x) - box.left) / box.width);
  const y1 = share((Math.min(from.y, to.y) - box.top) / box.height);
  const y2 = share((Math.max(from.y, to.y) - box.top) / box.height);
  return { x: x1, y: y1, width: x2 - x1, height: y2 - y1 };
}

/** 挪动或改大小，始终留在内容里面。 */
export function nudgeArea(area: Area, dx: number, dy: number, resize: boolean): Area {
  if (resize) return { ...area, width: Math.max(0.02, Math.min(1 - area.x, area.width + dx)), height: Math.max(0.02, Math.min(1 - area.y, area.height + dy)) };
  return { ...area, x: Math.max(0, Math.min(1 - area.width, area.x + dx)), y: Math.max(0, Math.min(1 - area.height, area.y + dy)) };
}
