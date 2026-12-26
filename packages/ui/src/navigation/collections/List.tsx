import { PickedBar } from "../../foundation/PickedBar.tsx";
import { useMergedRef } from "../../foundation/hooks.ts";
import {
  useCallback, useEffect, useId, useImperativeHandle, useMemo, useRef, useState,
  type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode, type Ref,
} from "react";
import { Ghost } from "../core/Ghost";
import { Icon } from "../../foundation/Icon.tsx";
import { composing } from "../core/keys";
import { useLabels, useSize } from "../core/labels";
import { Announce, State } from "../core/Parts";
import type { Box } from "../core/position";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { cx, useControlled, useEvent, type Size } from "../core/react";
import { find } from "../core/search";
import { useVirtualRows } from "../../foundation/virtual.ts";
import { MenuAt, menuPlace, type MenuEntryList } from "../overlay/Menu";
import { useRows, type SelectionMode } from "./selection";
import { rowHeights, Tick } from "./Tree";
import "../core/tokens.css";
import "./collections.css";
import { Highlight } from "../../foundation/Text.tsx";
import { beginDrag, edgeScroll } from "../../foundation/drag.ts";
import "../core/ghost.css";

export interface ListItem<T = unknown> {
  id: string;
  label: string;
  /** A second line. */
  description?: ReactNode;
  start?: ReactNode;
  /** At the end of the row; it gives way to the row's acts under the pointer. */
  meta?: ReactNode;
  /** The id of the group it stands under. */
  group?: string;
  disabled?: boolean;
  data?: T;
}
export interface ListGroup { id: string; label: string; meta?: ReactNode }
export interface ListRowState { selected: boolean; active: boolean; ranges: readonly (readonly [number, number])[] }
export interface ListHandle { focus: () => void; reveal: (id: string, where?: "nearest" | "center" | "start") => void }

export interface ListProps<T = unknown> {
  items: readonly ListItem<T>[];
  label: string;
  /** Items are drawn under these in this order. Those of no group come first. */
  groups?: readonly ListGroup[];
  selectionMode?: SelectionMode;
  selected?: readonly string[];
  defaultSelected?: readonly string[];
  onSelectedChange?: (selected: string[]) => void;
  /** Choosing goes with the arrows, for a list whose detail stands beside it. */
  follow?: boolean;
  /** Boxes to tick, for choosing several without holding a key. */
  boxes?: boolean;
  /** Enter, or a second press. With `activateOnPress` a single one. */
  onOpen?: (item: ListItem<T>) => void;
  activateOnPress?: boolean;
  /** Draws the inside of a row in place of the label, the second line and the figure. */
  render?: (item: ListItem<T>, state: ListRowState) => ReactNode;
  /** Shows only what matches, with the letters marked. Pinyin initials are found too. */
  filter?: string;
  menu?: (item: ListItem<T>, ids: readonly string[]) => MenuEntryList;
  actions?: (item: ListItem<T>) => ReactNode;
  /** Lets rows be dragged, or moved with Alt and the arrows, told as the whole new order. Not while filtered or grouped. */
  onReorder?: (ids: string[]) => void;
  /** Stands over the end of the list while several are chosen. */
  bar?: (ids: readonly string[], clear: () => void) => ReactNode;
  loading?: boolean;
  error?: ReactNode;
  onRetry?: () => void;
  empty?: ReactNode;
  /** More can be asked for. It is, when the end comes near. */
  hasMore?: boolean;
  onLoadMore?: () => void;
  loadingMore?: boolean;
  moreProblem?: ReactNode;
  /** A row's height before it has been seen, when `render` draws something of its own. */
  rowHeight?: number;
  size?: Size;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<ListHandle>;
}

type Row<T> = { kind: "item"; id: string; item: ListItem<T>; at: number } | { kind: "group"; id: string; group: ListGroup; count: number } | { kind: "end"; id: string };

/** A long list, of any length. Only the rows in sight are drawn, and rows may be of any height. */
export function List<T = unknown>({
  items, label, groups, selectionMode = "single", selected: held, defaultSelected = [], onSelectedChange, follow, boxes, onOpen, activateOnPress, render, filter = "", menu, actions, onReorder, bar,
  loading, error, onRetry, empty, hasMore, onLoadMore, loadingMore, moreProblem, rowHeight, size, className, style, ref,
}: ListProps<T>) {
  const labels = useLabels(), own = useSize(size), id = useId(), box = useRef<HTMLDivElement>(null), [scroller, setScroller] = useState<HTMLDivElement | null>(null), rowsRef = useMergedRef(box, setScroller), query = filter.trim();
  const [selected, setSelected] = useControlled<readonly string[]>(held, defaultSelected, next => onSelectedChange?.([...next]));
  const [asked, setAsked] = useState<{ at: Box | Element; keyed: boolean; item: ListItem<T> } | null>(null), [carried, setCarried] = useState<{ ids: string[]; x: number; y: number; at: number | null } | null>(null), [said, setSaid] = useState("");
  const { shown, found } = useMemo(() => {
    const ranges = new Map<string, [number, number][]>();
    if (!query) return { shown: items, found: ranges };
    return { shown: items.filter(item => { const hit = find(query, item.label); if (hit) ranges.set(item.id, hit.ranges); return !!hit; }), found: ranges };
  }, [items, query]);
  const ends = !!(hasMore || loadingMore || moreProblem);
  const rows = useMemo<Row<T>[]>(() => {
    const row = (item: ListItem<T>, at: number): Row<T> => ({ kind: "item", id: item.id, item, at }), out: Row<T>[] = [];
    if (groups) {
      const known = new Set(groups.map(group => group.id));
      out.push(...shown.filter(item => !item.group || !known.has(item.group)).map(row));
      for (const group of groups) {
        const own = shown.filter(item => item.group === group.id);
        // An empty group is not named.
        if (own.length) out.push({ kind: "group", id: "\0" + group.id, group, count: own.length }, ...own.map(row));
      }
    } else out.push(...shown.map(row));
    if (ends && out.length) out.push({ kind: "end", id: "\0end" });
    return out;
  }, [shown, groups, ends]);
  const lines = useMemo(() => rows.filter(row => row.kind === "item"), [rows]), keys = useMemo(() => lines.map(row => row.id), [lines]), itemOf = useMemo(() => new Map(lines.map(row => [row.id, row.item])), [lines]);
  const height = rowHeights[own], many = boxes && selectionMode === "multiple";
  const estimate = useCallback((index: number) => { const row = rows[index]!; return row.kind === "group" ? height : row.kind === "end" ? height + 8 : rowHeight ?? (row.item.description != null ? height + 18 : height); }, [rows, height, rowHeight]);
  const keyOf = useCallback((index: number) => rows[index]!.id, [rows]);
  const view = useVirtualRows({ count: rows.length, estimate, keyOf, scroller, overscan: 6, all: rows.length <= 60, headroom: groups && (() => height) });
  const reveal = (key: string, where?: "nearest" | "center" | "start") => view.scrollTo(rows.findIndex(row => row.id === key), where);
  const { active, keyed, setActive, setKeyed, press: move, click, choose, anchor } = useRows({
    keys, labelOf: key => itemOf.get(key)?.label ?? "", disabled: key => !!itemOf.get(key)?.disabled, mode: selectionMode, selected, onSelect: setSelected, follow,
    page: () => Math.floor((box.current?.clientHeight ?? 300) / Math.max(view.total / Math.max(rows.length, 1), 1)), reveal,
  });
  useImperativeHandle(ref, () => ({ focus: () => box.current?.focus(), reveal: (key, where) => { setActive(key); showNow.current(key, where); } }), [setActive]);
  const showNow = useRef(reveal);
  showNow.current = reveal;

  // Asked once for each length: a caller that is slow to say it is on its way is not asked again.
  const last = useRef(-1), near = !!hasMore && !loadingMore && !moreProblem && view.last >= rows.length - 6;
  const more = useEvent(() => { if (last.current !== items.length) { last.current = items.length; onLoadMore?.(); } });
  useEffect(() => { if (near) more(); }, [near, items.length, more]);

  const movable = !!onReorder && !query && !groups;
  const order = (ids: readonly string[], to: number) => {
    const all = items.map(item => item.id), rest = all.filter(key => !ids.includes(key)), at = to - all.slice(0, to).filter(key => ids.includes(key)).length;
    const next = [...rest.slice(0, at), ...all.filter(key => ids.includes(key)), ...rest.slice(at)];
    if (next.every((key, i) => key === all[i])) return;
    onReorder?.(next);
    setSaid(labels.moved(itemOf.get(ids[0]!)?.label ?? "", next.indexOf(ids[0]!) + 1, next.length));
  };
  const settle = useRef(order);
  settle.current = order;
  const grab = (event: PointerEvent, item: ListItem<T>) => {
    if (!movable || item.disabled || event.pointerType === "touch") return;
    const ids = selected.includes(item.id) ? items.filter(other => selected.includes(other.id)).map(other => other.id) : [item.id];
    let point = { x: 0, y: 0 }, at: number | null = null;
    const root = box.current!, scroll = edgeScroll(root, () => aim());
    const aim = () => {
      const inner = point.y - root.getBoundingClientRect().top + root.scrollTop - 4, index = view.indexAt(point.y), top = view.offsetOf(index), end = view.offsetOf(index + 1);
      at = Math.min(inner > (top + end) / 2 ? index + 1 : index, items.length);
      setCarried({ ids, ...point, at });
    };
    beginDrag(event, {
      threshold: 6, onMove: ({ x, y }) => { point = { x, y }; scroll.move(x, y); aim(); },
      onEnd: kept => { scroll.stop(); setCarried(null); if (kept && at !== null) settle.current(ids, at); },
    });
  };

  const rowNode = (key: string) => box.current?.querySelector<HTMLElement>(`[data-row="${CSS.escape(key)}"]`) ?? null;
  const ask = (item: ListItem<T>, place: { at: Box | Element; keyed: boolean }) => {
    setActive(item.id);
    if (selectionMode !== "none" && !selected.includes(item.id) && !item.disabled) { anchor.current = item.id; setSelected([item.id]); }
    setAsked({ ...place, item });
  };
  const press = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.target !== box.current || composing(event) || event.defaultPrevented) return;
    const item = active === null ? undefined : itemOf.get(active);
    if (item && event.altKey && movable && (event.key === "ArrowUp" || event.key === "ArrowDown")) {
      event.preventDefault();
      event.stopPropagation();
      const at = items.indexOf(item);
      if (event.key === "ArrowUp" ? at > 0 : at < items.length - 1) { order([item.id], event.key === "ArrowUp" ? at - 1 : at + 2); requestAnimationFrame(() => showNow.current(item.id)); }
      return;
    }
    if (item && event.key === "Enter" && !event.ctrlKey && !event.metaKey && !event.altKey) { event.preventDefault(); if (item.disabled) return; if (onOpen) onOpen(item); else choose(item.id); return; }
    if (item && menu && (event.key === "ContextMenu" || event.shiftKey && event.key === "F10")) { event.preventDefault(); ask(item, { at: rowNode(item.id) ?? box.current, keyed: true }); return; }
    if (move(event)) event.stopPropagation();
  };

  if (loading && !items.length || error || !items.length) return <div className={cx("du-navigation-scope du-navigation-rows", className)} style={style} data-size={own} role="listbox" aria-label={label} aria-busy={loading || undefined}>
    {loading ? <Bones /> : error ? <State kind="failed" description={error} actions={onRetry && <Button size="sm" icon="refresh" action={onRetry}>{labels.retry}</Button>} /> : typeof empty === "string" || !empty ? <State kind="empty" title={empty} /> : empty}
  </div>;

  // The name of the group being read stays at the top.
  const above = groups && view.first > 0 ? rows[view.first] : undefined, group = above?.kind === "item" ? groups?.find(group => group.id === above.item.group) : above?.kind === "group" ? above.group : undefined;
  const landing = carried?.at == null ? null : view.offsetOf(carried.at), chosen = selected.filter(key => itemOf.has(key));
  return <div className={cx("du-navigation-scope du-navigation-list", className)} style={style} data-size={own}>
    {group && <div className="du-navigation-list-group" data-pinned="" aria-hidden="true"><span>{group.label}</span>{group.meta}</div>}
    <div ref={rowsRef} role="listbox" aria-label={label} tabIndex={0} aria-multiselectable={selectionMode === "multiple" || undefined} aria-activedescendant={active !== null ? `${id}-${active}` : undefined} aria-busy={loading || undefined}
      className="du-navigation-rows du-navigation-scroll" data-kind="list" data-keyed={keyed ? "" : undefined} data-bar={bar && chosen.length > 0 ? "" : undefined} onKeyDown={press} onFocus={event => {
        if (event.target !== box.current) return;
        if (event.target.matches(":focus-visible")) setKeyed(true);
        if (active === null) setActive(selected.find(key => itemOf.has(key)) ?? keys[0] ?? null);
      }}>
      {!rows.length && <State kind="empty" title={labels.noMatch} />}
      <div ref={view.listRef} className="du-navigation-rows-all" style={{ height: view.total }} role="presentation">
        <div className="du-navigation-rows-shown" style={{ transform: `translateY(${view.offset}px)` }} role="presentation">
          {rows.slice(view.start, view.end).map((row, i) => {
            const index = view.start + i;
            if (row.kind === "group") return <div key={row.id} ref={view.measure} data-index={index} data-key={row.id} className="du-navigation-list-group" role="presentation"><span>{row.group.label}</span>{row.group.meta ?? <span className="du-navigation-list-count">{row.count}</span>}</div>;
            if (row.kind === "end") return <div key={row.id} ref={view.measure} data-index={index} data-key={row.id} className="du-navigation-list-end" role="presentation">
              {moreProblem ? <><Icon name="warning" /><span role="alert">{moreProblem}</span><button type="button" className="du-navigation-row-retry" tabIndex={-1} onClick={onLoadMore}>{labels.retry}</button></> : <><Spinner size="sm" />{labels.loading}</>}</div>;
            const { item } = row, on = selected.includes(item.id), state: ListRowState = { selected: on, active: item.id === active, ranges: found.get(item.id) ?? [] };
            return <div key={row.id} ref={view.measure} id={`${id}-${item.id}`} data-row={item.id} data-index={index} data-key={row.id} role="option" aria-posinset={row.at + 1} aria-setsize={hasMore ? -1 : shown.length} aria-selected={selectionMode === "none" ? undefined : on}
              aria-disabled={item.disabled || undefined} className="du-navigation-row" data-active={state.active ? "" : undefined} data-on={on ? "" : undefined} data-asked={asked?.item.id === item.id ? "" : undefined}
              data-carried={carried?.ids.includes(item.id) ? "" : undefined} data-boxes={many ? "" : undefined}
              onClick={event => { if (item.disabled || !event.currentTarget.contains(event.target as Node)) return; click(event, item.id); if (activateOnPress && !event.ctrlKey && !event.metaKey && !event.shiftKey && event.detail < 2) onOpen?.(item); }}
              onDoubleClick={event => { if (!item.disabled && !activateOnPress && event.currentTarget.contains(event.target as Node)) onOpen?.(item); }}
              onPointerDown={event => { if (event.currentTarget.contains(event.target as Node)) grab(event, item); }}
              onContextMenu={event => {
                if (!menu || !event.currentTarget.contains(event.target as Node)) return;
                event.preventDefault();
                ask(item, menuPlace(event));
              }}>
              {many && <Tick checked={on} disabled={item.disabled} onPress={event => { setActive(item.id); choose(item.id, event.shiftKey ? { extend: true, toggle: true } : { toggle: true }); }} />}
              {render ? render(item, state) : <>
                {item.start && <span className="du-navigation-row-icon">{item.start}</span>}
                <span className="du-navigation-row-words" data-lines={item.description != null ? "2" : undefined} title={item.label}><span className="du-navigation-row-name"><Highlight ranges={state.ranges}>{item.label}</Highlight></span>
                  {item.description != null && <span className="du-navigation-row-beside">{item.description}</span>}</span>
                {item.meta != null && <span className="du-navigation-row-meta">{item.meta}</span>}
              </>}
              {(actions || menu) && !item.disabled && <span className="du-navigation-row-acts" onClick={event => event.stopPropagation()} onDoubleClick={event => event.stopPropagation()} onPointerDown={event => event.stopPropagation()}>{actions?.(item)}
                {menu && <IconButton size="xs" tabIndex={-1} icon="more" label={`${labels.moreActions}：${item.label}`} hint={labels.moreActions} onClick={event => ask(item, { at: event.currentTarget, keyed: event.detail === 0 })} />}</span>}
            </div>;
          })}
        </div>
        {landing !== null && <span className="du-navigation-landing du-navigation-rows-landing" style={{ top: landing }} />}
      </div>
    </div>
    {bar && chosen.length > 0 && <PickedBar floating className="du-navigation-list-bar" text={labels.selected(chosen.length)} onClear={() => { setSelected([]); box.current?.focus({ preventScroll: true }); }}>{bar(chosen, () => setSelected([]))}</PickedBar>}
    {menu && <MenuAt at={asked?.at ?? null} keyed={asked?.keyed} label={asked?.item.label} size={own} from={() => box.current} onClose={() => setAsked(null)}
      entries={asked ? menu(asked.item, selected.includes(asked.item.id) ? selected : [asked.item.id]) : undefined} />}
    {carried && <Ghost at={carried} from={() => box.current} count={carried.ids.length}>{itemOf.get(carried.ids[0]!)?.label}</Ghost>}
    {onReorder && <Announce>{said}</Announce>}
  </div>;
}

const Bones = () => {
  const labels = useLabels();
  return <div className="du-navigation-bones" role="status"><span className="du-foundation-hidden">{labels.loading}</span>{[72, 54, 64, 40, 58].map(wide => <span key={wide} className="du-navigation-bone" style={{ width: wide + "%" }} aria-hidden="true" />)}</div>;
};
