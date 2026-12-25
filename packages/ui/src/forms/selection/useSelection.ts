import { useMemo, useRef, useState } from "react";
import type { KeyboardEvent, MouseEvent } from "react";
import { clamp, mod, useControlled } from "../core/base.ts";
import type { ChangeMeta } from "../core/base.ts";

export interface SelectionOptions {
  /** 现在列着的每一项，按显示的先后 */
  keys: readonly string[];
  value?: readonly string[];
  defaultValue?: readonly string[];
  onValueChange?: (value: string[], meta: ChangeMeta) => void;
  single?: boolean;
  /** replace 像文件管理器：点一下只选它；toggle 像勾选清单：点一下就是加减 */
  behavior?: "replace" | "toggle";
  /** 网格里一行几个，上下键据此走 */
  columns?: () => number;
  canSelect?: (key: string) => boolean;
  /** 回车或双击 */
  onOpen?: (key: string) => void;
  /** Delete 键 */
  onDelete?: (keys: string[]) => void;
}

export interface Selection {
  value: readonly string[];
  has: (key: string) => boolean;
  /** 键盘所在的一项 */
  cursor: string | null;
  state: "none" | "some" | "all";
  set: (keys: readonly string[], reason?: ChangeMeta["reason"]) => void;
  toggle: (key: string) => void;
  extend: (key: string, add?: boolean) => void;
  all: () => void;
  clear: () => void;
  invert: () => void;
  /** 铺在容器上 */
  box: { onKeyDown: (event: KeyboardEvent<HTMLElement>) => void };
  /** 铺在每一项上 */
  item: (key: string) => {
    "data-select-key": string;
    tabIndex: number;
    "aria-selected": boolean;
    onClick: (event: MouseEvent<HTMLElement>) => void;
    onDoubleClick: () => void;
    onContextMenu: () => void;
    onFocus: () => void;
  };
}

/**
 * 列表与网格的选择规则，和桌面系统一致：点选、Ctrl/⌘ 加减、Shift 连选、方向键移动、
 * Ctrl+方向键只移动不选、空格加减、Ctrl/⌘+A 全选、Esc 清空。筛掉的项目保留选中，不会悄悄丢。
 */
export function useSelection(options: SelectionOptions): Selection {
  const { keys, single, behavior = "replace", columns, canSelect = always, onOpen, onDelete } = options;
  const [value, setValue] = useControlled<readonly string[], [ChangeMeta]>(
    options.value, options.defaultValue ?? [], options.onValueChange as ((next: readonly string[], meta: ChangeMeta) => void) | undefined,
  );
  const [cursor, setCursor] = useState<string | null>(null);
  // Shift 连选从哪里算起，以及上一次连选盖住了哪些
  const anchor = useRef<string | null>(null);
  const span = useRef<readonly string[]>([]);
  const chosen = useMemo(() => new Set(value), [value]);
  const live = keys.filter(canSelect);
  const count = live.filter((key) => chosen.has(key)).length;
  const here = cursor !== null && keys.includes(cursor) ? cursor : live.find((key) => chosen.has(key)) ?? live[0] ?? null;

  const set = (next: readonly string[], reason: ChangeMeta["reason"] = "pick") => {
    const places = new Map(keys.map((key, at) => [key, at]));
    // 看不见的排在后面，次序不乱
    setValue([...new Set(next)].sort((a, b) => (places.get(a) ?? 1e9) - (places.get(b) ?? 1e9)), { reason });
  };
  const only = (key: string) => {
    anchor.current = key;
    span.current = [];
    setCursor(key);
    if (canSelect(key)) set([key]);
  };
  const toggle = (key: string) => {
    anchor.current = key;
    span.current = [];
    setCursor(key);
    if (!canSelect(key)) return;
    if (single) set(chosen.has(key) ? [] : [key]);
    else set(chosen.has(key) ? value.filter((one) => one !== key) : [...value, key], chosen.has(key) ? "remove" : "pick");
  };
  const extend = (key: string, add = false) => {
    if (single) return only(key);
    const from = keys.indexOf(anchor.current ?? here ?? key);
    const to = keys.indexOf(key);
    if (from < 0 || to < 0) return only(key);
    if (anchor.current === null) anchor.current = keys[from]!;
    const part = keys.slice(Math.min(from, to), Math.max(from, to) + 1).filter(canSelect);
    // 来回伸缩时，上一次盖住而这一次没有的要放开
    const base = add || behavior === "toggle" ? value.filter((one) => !span.current.includes(one)) : [];
    span.current = part;
    setCursor(key);
    set([...base, ...part]);
  };
  const clear = () => {
    span.current = [];
    set([], "clear");
  };
  const all = () => {
    if (!single) set([...value, ...live]);
  };
  const focusOn = (root: HTMLElement, key: string) => {
    const node = root.querySelector<HTMLElement>(`[data-select-key="${CSS.escape(key)}"]`);
    node?.focus({ preventScroll: true });
    node?.scrollIntoView({ block: "nearest" });
  };

  return {
    value,
    has: (key) => chosen.has(key),
    cursor: here,
    state: count === 0 ? "none" : count === live.length ? "all" : "some",
    set,
    toggle,
    extend,
    all,
    clear,
    invert: () => set([...value.filter((key) => !live.includes(key)), ...live.filter((key) => !chosen.has(key))]),
    box: {
      onKeyDown: (event) => {
        const target = event.target as HTMLElement;
        // 条目里的输入框、按钮自己处理自己的键
        if (event.defaultPrevented || target.closest("input,textarea,select,[contenteditable=true]")) return;
        const main = mod(event);
        if (main && event.key.toLowerCase() === "a" && !single) {
          event.preventDefault();
          return all();
        }
        if (event.key === "Escape" && value.length) {
          event.preventDefault();
          event.stopPropagation();
          return clear();
        }
        if (target.closest("button,a") || here === null) return;
        const across = columns?.() ?? 1;
        const at = keys.indexOf(here);
        const steps: Record<string, number> = {
          ArrowDown: across, ArrowUp: -across, Home: -keys.length, End: keys.length, PageDown: across * 8, PageUp: -across * 8,
          ...(across > 1 ? { ArrowRight: 1, ArrowLeft: -1 } : {}),
        };
        const step = steps[event.key];
        if (step !== undefined) {
          event.preventDefault();
          const raw = at + step;
          // 网格最后一行不满时，往下停在最后一个
          const next = keys[Math.abs(step) === across && across > 1 && (raw < 0 || (raw >= keys.length && Math.floor(at / across) === Math.floor((keys.length - 1) / across))) ? at : clamp(raw, 0, keys.length - 1)]!;
          if (event.shiftKey) extend(next);
          else if (main || behavior === "toggle") {
            setCursor(next);
            anchor.current = next;
            span.current = [];
          } else only(next);
          return focusOn(event.currentTarget, next);
        }
        if (event.key === " ") {
          event.preventDefault();
          if (event.shiftKey) extend(here);
          else toggle(here);
        } else if (event.key === "Enter" && onOpen) {
          event.preventDefault();
          onOpen(here);
        } else if (event.key === "Delete" && onDelete && value.length) {
          event.preventDefault();
          onDelete([...value]);
        }
      },
    },
    item: (key) => ({
      "data-select-key": key,
      tabIndex: key === here ? 0 : -1,
      "aria-selected": chosen.has(key),
      onClick: (event) => {
        if ((event.target as HTMLElement).closest("button,a,input,select,textarea")) return;
        if (event.shiftKey) {
          document.getSelection()?.removeAllRanges();
          extend(key, mod(event));
        } else if (mod(event) || behavior === "toggle") toggle(key);
        else only(key);
      },
      onDoubleClick: () => onOpen?.(key),
      // 右键没选中的项，先选中它，菜单才对得上
      onContextMenu: () => {
        if (!chosen.has(key)) only(key);
      },
      onFocus: () => setCursor(key),
    }),
  };
}

const always = () => true;
