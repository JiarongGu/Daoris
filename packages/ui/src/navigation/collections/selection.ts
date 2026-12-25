import { useRef, useState, type KeyboardEvent, type MouseEvent } from "react";
import { useTypeahead } from "../../foundation/hooks.ts";
import { composing, stride } from "../core/keys";
import { useEvent } from "../core/react";
import { startsWith } from "../core/search";

export type SelectionMode = "none" | "single" | "multiple";

export interface Pick {
  mode: SelectionMode;
  /** Every row that can be chosen, in the order they stand. */
  keys: readonly string[];
  selected: readonly string[];
  /** Where a run with Shift is counted from. */
  anchor: string | null;
  to: string;
  toggle?: boolean;
  extend?: boolean;
}

/** What is chosen after a press on `to`. Rows out of sight that were chosen before stay chosen while one adds, and are let go by a plain press. */
export function pick({ mode, keys, selected, anchor, to, toggle, extend }: Pick): { selected: string[]; anchor: string | null } {
  if (mode === "none") return { selected: [], anchor };
  if (mode === "single") return { selected: toggle && selected.includes(to) ? [] : [to], anchor: to };
  if (extend) {
    const from = keys.indexOf(anchor ?? to), end = keys.indexOf(to), start = from < 0 ? end : from, run = keys.slice(Math.min(start, end), Math.max(start, end) + 1);
    return { selected: toggle ? [...new Set([...selected, ...run])] : run, anchor: from < 0 ? to : anchor };
  }
  if (toggle) return { selected: selected.includes(to) ? selected.filter(key => key !== to) : [...selected, to], anchor: to };
  return { selected: [to], anchor: to };
}

export interface RowsOptions {
  /** Every row the arrows stop at, in order. */
  keys: readonly string[];
  labelOf: (key: string) => string;
  disabled?: (key: string) => boolean;
  mode: SelectionMode;
  selected: readonly string[];
  onSelect: (selected: string[]) => void;
  /** Choosing goes with the arrows, as in a list whose detail is shown beside it. */
  follow?: boolean;
  /** How many rows a page is. */
  page: () => number;
  reveal: (key: string) => void;
}

/**
 * What the keyboard and the pointer do to the rows of a list or a tree. The box itself has the focus and names the current row, so a row that has
 * scrolled away and is not drawn is still the current one.
 */
export function useRows({ keys, labelOf, disabled, mode, selected, onSelect, follow, page, reveal }: RowsOptions) {
  const [active, setActive] = useState<string | null>(null), [keyed, setKeyed] = useState(false), anchor = useRef<string | null>(null), typed = useTypeahead();
  // When the current row goes, the one that took its place is current.
  const place = useRef(0), at = active === null ? -1 : keys.indexOf(active);
  if (at >= 0) place.current = at;
  const now = at >= 0 ? active : active !== null && keys.length ? keys[Math.min(place.current, keys.length - 1)]! : null;
  const usable = (key: string) => !disabled?.(key);

  const choose = useEvent((to: string, how: { toggle?: boolean; extend?: boolean } = {}) => {
    if (!usable(to)) return;
    const next = pick({ mode, keys: keys.filter(usable), selected, anchor: anchor.current, to, ...how });
    anchor.current = next.anchor;
    if (next.selected.length !== selected.length || next.selected.some((key, i) => key !== selected[i])) onSelect(next.selected);
  });
  const go = useEvent((to: string, extend = false) => {
    setActive(to);
    setKeyed(true);
    reveal(to);
    if (extend && mode === "multiple") { anchor.current ??= now; choose(to, { extend: true }); }
    else if (follow && mode !== "none") choose(to);
  });

  /** True when the key was one of these. The caller's own keys come after. */
  const press = (event: KeyboardEvent): boolean => {
    if (composing(event)) return false;
    const from = now === null ? -1 : keys.indexOf(now), command = event.ctrlKey || event.metaKey;
    if (command && event.key.toLowerCase() === "a" && mode === "multiple") { event.preventDefault(); onSelect(keys.filter(usable)); return true; }
    if (event.altKey) return false;
    if (event.key === " " && now !== null && mode !== "none" && !typed.typing()) {
      event.preventDefault();
      choose(now, { toggle: mode === "multiple", extend: event.shiftKey });
      return true;
    }
    if (event.key === "Escape" && mode === "multiple" && selected.length > 1) { event.preventDefault(); onSelect([]); return true; }
    if (!command) {
      const next = stride(event.key, from, keys.length, { loop: false, page: Math.max(page() - 1, 1) });
      if (next !== null) { event.preventDefault(); go(keys[next]!, event.shiftKey); return true; }
      if (event.key.length === 1 && (event.key !== " " || typed.typing())) {
        const found = startsWith(typed(event.key), keys.map(labelOf), from);
        if (found >= 0) { event.preventDefault(); go(keys[found]!); }
        return found >= 0;
      }
    }
    return false;
  };
  const click = (event: MouseEvent, key: string) => {
    setActive(key);
    setKeyed(false);
    choose(key, { toggle: mode === "multiple" && (event.ctrlKey || event.metaKey), extend: mode === "multiple" && event.shiftKey });
  };
  return { active: now, keyed, setActive, setKeyed, press, click, choose, go, anchor };
}
