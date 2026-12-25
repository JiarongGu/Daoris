import { useEffect, useState } from "react";
import type { DragEvent } from "react";
import { fileItems, isOutsideDrag } from "./drag.ts";

export interface DropRegionOptions<T extends object> {
  /** 途中看一眼。不归这里收就返回 null；归这里的，返回画提示要用的内容。 */
  glance: (event: DragEvent) => T | null;
  /** 松手。data 要当场读，等过别的事情之后浏览器就不让读了。 */
  onDrop: (data: DataTransfer, last: T) => void;
  /** 指针旁边画什么记号，默认是复制。 */
  effect?: (over: T) => DataTransfer["dropEffect"];
}

const same = (a: object, b: object) => {
  const [left, right] = [a as Record<string, unknown>, b as Record<string, unknown>];
  return Object.keys({ ...a, ...b }).every((key) => left[key] === right[key]);
};

/**
 * 把任何一块变成能接东西的地方。props 铺在那一块上，over 是正停在上面的东西，离开后是 null。
 * 一层套一层时，最里面能收的那一块收下，外面的不再收一次。
 */
export function useDropRegion<T extends object>({ glance, onDrop, effect }: DropRegionOptions<T>) {
  const [over, setOver] = useState<T | null>(null);

  /* 在窗口外松手、按 Esc，或者里面的控件自己收下时，这一块等不到 dragleave 和 drop。 */
  const hovering = over !== null;
  useEffect(() => {
    if (!hovering) return;
    const clear = () => setOver(null);
    const events = ["pointermove", "dragend", "drop"] as const;
    for (const name of events) window.addEventListener(name, clear, true);
    return () => {
      for (const name of events) window.removeEventListener(name, clear, true);
    };
  }, [hovering]);

  const onDragOver = (event: DragEvent) => {
    const next = glance(event);
    if (!next) return;
    event.preventDefault();
    event.stopPropagation();
    event.dataTransfer.dropEffect = effect?.(next) ?? "copy";
    setOver((old) => (old && same(old, next) ? old : next));
  };
  return {
    over,
    props: {
      onDragEnter: onDragOver,
      onDragOver,
      onDragLeave: (event: DragEvent) => {
        if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setOver(null);
      },
      onDrop: (event: DragEvent) => {
        const last = glance(event);
        setOver(null);
        if (!last) return;
        event.preventDefault();
        event.stopPropagation();
        onDrop(event.dataTransfer, last);
      },
    },
  };
}

/** 只接从系统拖来的文件。收下之后用 readOutsideFiles 或 unfoldFiles 读。 */
export function useFileDrop({ onDrop, disabled }: { onDrop: (data: DataTransfer) => void; disabled?: boolean | undefined }) {
  return useDropRegion<{ count: number }>({
    glance: ({ dataTransfer }) => (disabled || !isOutsideDrag(dataTransfer) ? null : { count: fileItems(dataTransfer).length }),
    onDrop,
  });
}
