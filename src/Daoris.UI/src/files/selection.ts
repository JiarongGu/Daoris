import { useLayoutEffect, useMemo, useRef } from "react";
import { useControlled, useEvent } from "./hooks.ts";

export type FileSelectionMode = "none" | "single" | "multiple";

export interface FileSelectionOptions {
  /** 屏幕上的先后。范围选择按它取。 */
  order: readonly string[];
  mode?: FileSelectionMode;
  selectedIds?: readonly string[];
  defaultSelectedIds?: readonly string[];
  onSelectionChange?: (ids: readonly string[]) => void;
}

export interface FileSelection {
  ids: readonly string[];
  has: (id: string) => boolean;
  /** 一次按下。toggle 是 Ctrl，extend 是 Shift。 */
  press: (id: string, keys?: { toggle?: boolean; extend?: boolean }) => void;
  toggle: (id: string) => void;
  /** 从起点到 id 的一段。keep 保留已经选的其他项。 */
  extendTo: (id: string, keep?: boolean) => void;
  replace: (ids: readonly string[]) => void;
  selectAll: () => void;
  invert: () => void;
  clear: () => void;
}

/** 桌面习惯的选择：单击换选，Ctrl 加减，Shift 取一段，起点记在最后一次非 Shift 的位置。 */
export function useFileSelection(options: FileSelectionOptions): FileSelection {
  const { order, mode = "multiple", selectedIds, defaultSelectedIds, onSelectionChange } = options;
  const [ids, setIds] = useControlled<readonly string[]>(selectedIds, defaultSelectedIds ?? [], onSelectionChange);
  const anchor = useRef<string | null>(null);
  const set = useMemo(() => new Set(ids), [ids]);

  /* 框选时一帧里可能提交几次，要和上一次提交的比，而不是和画面上的比。 */
  const sent = useRef(ids);
  useLayoutEffect(() => {
    sent.current = ids;
  });

  const commit = useEvent((next: Iterable<string>) => {
    const wanted = new Set(next);
    const known = order.filter((id) => wanted.has(id));
    const list = mode === "none" ? [] : mode === "single" ? known.slice(0, 1) : known;
    const before = new Set(sent.current);
    if (list.length === before.size && list.every((id) => before.has(id))) return;
    sent.current = list;
    setIds(list);
  });

  const toggle = useEvent((id: string) => {
    anchor.current = id;
    if (mode === "single") {
      commit(set.has(id) ? [] : [id]);
      return;
    }
    const next = new Set(set);
    if (!next.delete(id)) next.add(id);
    commit(next);
  });

  const extendTo = useEvent((id: string, keep = false) => {
    if (mode !== "multiple") {
      anchor.current = id;
      commit([id]);
      return;
    }
    const to = order.indexOf(id);
    const held = anchor.current === null ? -1 : order.indexOf(anchor.current);
    const from = held === -1 ? to : held;
    if (held === -1) anchor.current = id;
    const range = order.slice(Math.min(from, to), Math.max(from, to) + 1);
    commit(keep ? [...set, ...range] : range);
  });

  const press = useEvent((id: string, keys: { toggle?: boolean; extend?: boolean } = {}) => {
    if (keys.extend) {
      extendTo(id, keys.toggle);
    } else if (keys.toggle) {
      toggle(id);
    } else {
      anchor.current = id;
      commit([id]);
    }
  });

  const replace = useEvent((next: readonly string[]) => {
    commit(next);
  });
  const selectAll = useEvent(() => commit(order));
  const invert = useEvent(() => commit(order.filter((id) => !set.has(id))));
  const clear = useEvent(() => {
    anchor.current = null;
    commit([]);
  });

  return useMemo(
    () => ({ ids, has: (id: string) => set.has(id), press, toggle, extendTo, replace, selectAll, invert, clear }),
    [ids, set, press, toggle, extendTo, replace, selectAll, invert, clear],
  );
}
