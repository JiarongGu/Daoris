import { useMergedRef } from "../../foundation/hooks.ts";
import { InlineField, type InlineFieldProps } from "../../forms/inputs/Inline.tsx";
import {
  useCallback, useEffect, useId, useImperativeHandle, useMemo, useRef, useState,
  type CSSProperties, type DragEvent, type KeyboardEvent, type PointerEvent, type ReactNode, type Ref,
} from "react";
import { Ghost } from "../core/Ghost";
import { Icon } from "../../foundation/Icon.tsx";
import { drawIcon } from "../core/icon";
import { composing } from "../core/keys";
import { useLabels, useSize } from "../core/labels";
import { Announce, State } from "../core/Parts";
import type { Box } from "../core/position";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { cx, useControlled, useEvent, type Size } from "../core/react";
import { useVirtualRows } from "../../foundation/virtual.ts";
import { MenuAt, menuPlace, type MenuEntryList } from "../overlay/Menu";
import { useRows, type SelectionMode } from "./selection";
import { canPlace, filterTree, findNode, flatten, isBranch, outermost, pathTo, tick, tickOf, type Lazy, type TreeNode, type TreeRow, type TreeTarget } from "./tree-model";
import "../core/tokens.css";
import "./collections.css";
import { Highlight } from "../../foundation/Text.tsx";
import { beginDrag, edgeScroll } from "../../foundation/drag.ts";
import "../core/ghost.css";

export interface TreeHandle {
  focus: () => void;
  /** Opens everything above a node, brings it into sight and makes it current. */
  reveal: (id: string) => void;
  /** Lets its name be written. */
  rename: (id: string) => void;
  /** Asks for a branch's children again. */
  reload: (id: string) => void;
}

/** What the browser's own drags may do on a tree: files from the system, or things carried over from another component. */
export interface TreeDrops<T = unknown> {
  /** Whether what hovers may be let go on this node, or the reason it may not. Null when it is none of this tree's business. */
  judge: (event: DragEvent, node: TreeNode<T>) => { effect: "copy" | "move"; refusal?: string | undefined } | null;
  onDrop: (event: DragEvent, node: TreeNode<T>) => void;
  /** Lets rows be carried to other components. */
  onStart?: ((event: DragEvent, node: TreeNode<T>) => void) | undefined;
}

export interface TreeProps<T = unknown> {
  nodes: readonly TreeNode<T>[];
  label: string;
  open?: readonly string[];
  defaultOpen?: readonly string[];
  onOpenChange?: (expanded: string[]) => void;
  selectionMode?: SelectionMode;
  selected?: readonly string[];
  defaultSelected?: readonly string[];
  onSelectedChange?: (selected: string[]) => void;
  /** Enter, or a second press. */
  onOpen?: (node: TreeNode<T>) => void;
  /** A press on a branch's name opens and folds it. False keeps that to its arrow. */
  toggleOnPress?: boolean;
  /** Asked when a node with `branch` and no children is opened. */
  loadChildren?: (node: TreeNode<T>, signal: AbortSignal) => Promise<readonly TreeNode<T>[]>;
  /** Shows only what matches and the way to it, with the letters marked. Pinyin initials are found too. */
  filter?: string;
  onRename?: (node: TreeNode<T>, name: string) => void;
  /** Whose name is being written. */
  renaming?: string | null;
  onRenamingChange?: (id: string | null) => void;
  /** The writing was called off, or changed nothing. */
  onRenameCancel?: (node: TreeNode<T>) => void;
  checkName?: (node: TreeNode<T>, name: string) => ReturnType<NonNullable<InlineFieldProps["check"]>>;
  /** Lets nodes be dragged, or moved with Alt and the arrows. `moveNodes` does what it says. */
  onMove?: (ids: string[], target: TreeTarget) => void;
  /** Whether these may go there, or the reason they may not. A leaf takes nothing in unless this says so. */
  canMove?: (ids: readonly string[], target: TreeTarget) => boolean | string;
  drops?: TreeDrops<T>;
  /** Boxes to tick. The ids of the ends of the tree. */
  checked?: readonly string[];
  onCheckedChange?: (ticked: string[]) => void;
  menu?: (node: TreeNode<T>, ids: readonly string[]) => MenuEntryList;
  actions?: (node: TreeNode<T>) => ReactNode;
  /** Lines that show how deep a row lies. */
  guides?: boolean;
  size?: Size;
  loading?: boolean;
  error?: ReactNode;
  onRetry?: () => void;
  empty?: ReactNode;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<TreeHandle>;
}

export const rowHeights: Record<Size, number> = { sm: 26, md: 30, lg: 36 };
interface Drop { target: TreeTarget; line: number | null; into: string | null; depth: number }

/** Things inside things. Only the rows in sight are drawn, so a tree of a hundred thousand files opens as fast as one of ten. */
export function Tree<T = unknown>({
  nodes, label, open: heldOpen, defaultOpen = [], onOpenChange, selectionMode = "single", selected: heldSelected, defaultSelected = [], onSelectedChange, onOpen, toggleOnPress = true,
  loadChildren, filter = "", onRename, renaming: heldRenaming, onRenamingChange, onRenameCancel, checkName, onMove, canMove, drops, checked, onCheckedChange, menu, actions, guides = true, size, loading, error: problem, onRetry, empty, className, style, ref,
}: TreeProps<T>) {
  const labels = useLabels(), own = useSize(size), id = useId(), box = useRef<HTMLDivElement>(null), [scroller, setScroller] = useState<HTMLDivElement | null>(null), rowsRef = useMergedRef(box, setScroller);
  const [open, setOpen] = useControlled<readonly string[]>(heldOpen, defaultOpen, next => onOpenChange?.([...next]));
  const [selected, setSelected] = useControlled<readonly string[]>(heldSelected, defaultSelected, next => onSelectedChange?.([...next]));
  const [lazy, setLazy] = useState<ReadonlyMap<string, Lazy<T>>>(new Map()), asking = useRef(new Map<string, AbortController>());
  const [renaming, setRenaming] = useControlled<string | null>(heldRenaming, null, onRenamingChange), [asked, setAsked] = useState<{ at: Box | Element; keyed: boolean; node: TreeNode<T> } | null>(null);
  const [carried, setCarried] = useState<{ ids: string[]; x: number; y: number; drop: Drop | null; refusal?: string | undefined } | null>(null), [said, setSaid] = useState("");
  const query = filter.trim(), found = useMemo(() => query ? filterTree(nodes, query) : null, [nodes, query]);
  // While it is filtered the way to what was found is open; what was open before comes back with the whole tree.
  const [shut, setShut] = useState<readonly string[]>([]), [asks, setAsks] = useState(query);
  if (asks !== query) { setAsks(query); setShut([]); }
  const rows = useMemo(() => {
    const shown = found ? new Set([...open, ...found.open].filter(key => !shut.includes(key))) : new Set(open);
    return flatten(found?.nodes ?? nodes, shown, lazy);
  }, [found, nodes, open, shut, lazy]);
  const lines = useMemo(() => rows.filter(row => row.kind === "node"), [rows]), keys = useMemo(() => lines.map(row => row.id), [lines]), rowOf = useMemo(() => new Map(lines.map(row => [row.id, row])), [lines]);
  const ticks = useMemo(() => checked && new Set(checked), [checked]);

  const height = rowHeights[own], estimate = useCallback(() => height, [height]), keyOf = useCallback((index: number) => rows[index]!.id, [rows]);
  const view = useVirtualRows({ count: rows.length, estimate, keyOf, scroller, overscan: 6, all: rows.length <= 60 });
  const reveal = (key: string) => view.scrollTo(rows.findIndex(row => row.id === key));
  const { active, keyed, setActive, setKeyed, press: move, click, go, anchor } = useRows({
    keys, labelOf: key => rowOf.get(key)?.node.label ?? "", disabled: key => !!rowOf.get(key)?.node.disabled, mode: selectionMode, selected, onSelect: setSelected,
    page: () => Math.floor((box.current?.clientHeight ?? 300) / height), reveal,
  });

  useEffect(() => { const all = asking.current; return () => { for (const stop of all.values()) stop.abort(); }; }, []);
  const load = useEvent((node: TreeNode<T>) => {
    if (!loadChildren) return;
    asking.current.get(node.id)?.abort();
    const stop = new AbortController();
    asking.current.set(node.id, stop);
    const put = (value: Lazy<T>) => { if (!stop.signal.aborted) setLazy(before => new Map(before).set(node.id, value)); };
    put({ state: "loading" });
    loadChildren(node, stop.signal).then(children => put({ state: "here", children }), (error: unknown) => put({ state: "failed", error: error instanceof Error ? error.message : "" }));
  });
  const toggle = useEvent((row: TreeRow<T> | undefined, to?: boolean) => {
    if (row?.kind !== "node" || !row.branch || row.node.disabled) return;
    const next = to ?? !row.open;
    if (next === row.open) return;
    if (next && !row.node.children && lazy.get(row.id)?.state !== "here") load(row.node);
    if (found?.open.includes(row.id)) { setShut(next ? shut.filter(key => key !== row.id) : [...shut, row.id]); return; }
    setOpen(next ? [...open, row.id] : open.filter(key => key !== row.id));
  });
  // A branch may stand open before anyone pressed it: kept open from last time, or opened by the caller.
  useEffect(() => { for (const row of lines) if (row.branch && row.open && !row.node.children && !lazy.has(row.id)) load(row.node); }, [lines, lazy, load]);
  useImperativeHandle(ref, () => ({
    focus: () => box.current?.focus(),
    reveal: key => {
      const path = pathTo(nodes, key, lazy);
      if (!path) return;
      setOpen([...new Set([...open, ...path])]);
      setActive(key);
      // The rows above it are drawn first.
      requestAnimationFrame(() => showLater.current(key));
    },
    rename: key => { setActive(key); setRenaming(key); },
    reload: key => { const node = findNode(nodes, key, lazy); if (node) load(node); },
  }), [nodes, open, lazy, setOpen, setActive, load]);
  const showLater = useRef(reveal);
  showLater.current = reveal;

  const refused = useRef<string>(undefined);
  const may = (ids: readonly string[], target: TreeTarget) => {
    if (!onMove || found || !canPlace(nodes, ids, target)) return false;
    const into = target.parent === null ? null : findNode(nodes, target.parent);
    const answer = canMove ? canMove(ids, target) : !into || isBranch(into) && !into.disabled;
    if (typeof answer === "string") refused.current = answer;
    return answer === true;
  };
  const put = (ids: string[], target: TreeTarget) => {
    if (!may(ids, target)) return;
    onMove?.(ids, target);
    if (target.parent !== null && !open.includes(target.parent)) setOpen([...open, target.parent]);
    const name = findNode(nodes, ids[0]!)?.label ?? "", level = target.parent === null ? nodes : findNode(nodes, target.parent)?.children ?? [];
    setSaid(target.parent === null || level.length ? labels.moved(name, Math.min(target.at + 1, level.length || 1), Math.max(level.length, 1)) : labels.dropInside(name));
  };
  /** Alt and an arrow: among its neighbours, out of its branch, or into the branch above it. */
  const shift = (row: TreeRow<T> & { kind: "node" }, key: string) => {
    const level = row.parent === null ? nodes : findNode(nodes, row.parent)?.children ?? [], ids = [row.id];
    if (key === "ArrowUp" && row.at > 0) put(ids, { parent: row.parent, at: row.at - 1 });
    else if (key === "ArrowDown" && row.at < level.length - 1) put(ids, { parent: row.parent, at: row.at + 2 });
    else if (key === "ArrowLeft" && row.parent !== null) { const above = rowOf.get(row.parent); if (above) put(ids, { parent: above.parent, at: above.at + 1 }); }
    else if (key === "ArrowRight" && row.at > 0) { const before = level[row.at - 1]!; if (isBranch(before)) put(ids, { parent: before.id, at: before.children?.length ?? 0 }); }
    else return false;
    requestAnimationFrame(() => showLater.current(row.id));
    return true;
  };

  const press = (event: KeyboardEvent<HTMLDivElement>) => {
    // A name being written, a row's own buttons and the menu keep their keys.
    if (event.target !== box.current || composing(event) || event.defaultPrevented) return;
    const row = active === null ? undefined : rowOf.get(active);
    if (row && event.altKey && onMove && event.key.startsWith("Arrow")) { if (shift(row, event.key)) { event.preventDefault(); event.stopPropagation(); } return; }
    if (row && !event.altKey && !event.ctrlKey && !event.metaKey) {
      if (event.key === "ArrowRight") { event.preventDefault(); if (row.branch && !row.open) toggle(row, true); else { const next = lines[lines.indexOf(row) + 1]; if (next && next.parent === row.id) go(next.id); } return; }
      if (event.key === "ArrowLeft") { event.preventDefault(); if (row.open) toggle(row, false); else if (row.parent !== null) go(row.parent); return; }
      if (event.key === "Enter") {
        event.preventDefault();
        if (row.node.disabled) return;
        if (onOpen && !(row.branch && toggleOnPress && !row.node.data)) { if (selectionMode !== "none") setSelected([row.id]); onOpen(row.node); } else toggle(row);
        return;
      }
      if (event.key === "F2" && onRename && !row.node.fixed) { event.preventDefault(); setRenaming(row.id); return; }
      if (event.key === "*") {
        event.preventDefault();
        const same = lines.filter(other => other.parent === row.parent && other.branch && !other.open);
        for (const other of same) if (!other.node.children) load(other.node);
        setOpen([...open, ...same.map(other => other.id)]);
        return;
      }
      if (event.key === " " && ticks && onCheckedChange) { event.preventDefault(); onCheckedChange(tick(row.node, ticks)); return; }
    }
    if (row && menu && (event.key === "ContextMenu" || event.shiftKey && event.key === "F10")) { event.preventDefault(); ask(row, { at: rowNode(row.id) ?? box.current, keyed: true }); return; }
    if (move(event)) event.stopPropagation();
  };
  const rowNode = (key: string) => box.current?.querySelector<HTMLElement>(`[data-row="${CSS.escape(key)}"]`) ?? null;
  const ask = (row: TreeRow<T> & { kind: "node" }, place: { at: Box | Element; keyed: boolean }) => {
    setActive(row.id);
    // A menu is about what was pressed. A press outside what is chosen chooses it.
    if (selectionMode !== "none" && !selected.includes(row.id) && !row.node.disabled) { anchor.current = row.id; setSelected([row.id]); }
    setAsked({ ...place, node: row.node });
  };

  const aim = (ids: readonly string[], y: number): Drop | null => {
    const root = box.current!, inner = y - root.getBoundingClientRect().top + root.scrollTop - 4, index = view.indexAt(y), row = rows[index];
    if (!row) return null;
    if (row.kind !== "node") { const target = { parent: row.parent, at: 0 }; return may(ids, target) ? { target, line: null, into: row.parent, depth: row.depth } : null; }
    const top = view.offsetOf(index), end = view.offsetOf(index + 1), tall = end - top, part = (inner - top) / tall, into = { parent: row.id, at: 0 };
    const last = { parent: row.id, at: (row.node.children?.length ?? 0) };
    if ((!row.branch && !canMove ? false : part > .28 && part < .72) && may(ids, last)) return { target: last, line: null, into: row.id, depth: row.depth };
    const below = part >= .5;
    // Under an open branch the next place down is the first one in it.
    const target = !below ? { parent: row.parent, at: row.at } : row.open && row.node.children?.length ? into : { parent: row.parent, at: row.at + 1 };
    return may(ids, target) ? { target, line: below ? end : top, into: null, depth: target.parent === row.id ? row.depth + 1 : row.depth } : null;
  };
  const grab = (event: PointerEvent, row: TreeRow<T> & { kind: "node" }) => {
    if (!onMove || found || row.node.fixed || renaming || event.pointerType === "touch") return;
    const ids = selected.includes(row.id) ? outermost(nodes, selected) : [row.id], scroll = edgeScroll(box.current!, () => follow());
    let at = { x: 0, y: 0 }, drop: Drop | null = null, wait: ReturnType<typeof setTimeout> | undefined, waiting: string | null = null;
    const follow = () => {
      refused.current = undefined;
      drop = live.current.aim(ids, at.y);
      setCarried({ ids, ...at, drop, refusal: drop ? undefined : refused.current });
      if (drop?.into === waiting) return;
      clearTimeout(wait);
      waiting = drop?.into ?? null;
      // Resting over a folded branch opens it.
      if (waiting) wait = setTimeout(() => { const over = live.current.rowOf.get(waiting!); if (over && !over.open) toggle(over, true); }, 650);
    };
    beginDrag(event, {
      threshold: 6,
      onMove: ({ x, y }) => { at = { x, y }; scroll.move(x, y); follow(); },
      onEnd: kept => { scroll.stop(); clearTimeout(wait); setCarried(null); if (kept && drop) live.current.put(ids, drop.target); },
    });
  };
  const [over, setOver] = useState<{ id: string; refusal: string | undefined } | null>(null), resting = useRef<ReturnType<typeof setTimeout>>(undefined);
  const calm = useCallback(() => { clearTimeout(resting.current); setOver(null); }, []);
  useEffect(() => calm, [calm]);
  const under = (event: DragEvent) => {
    const row = rowOf.get((event.target as Element).closest<HTMLElement>("[data-row]")?.dataset.row ?? ""), said = row && drops?.judge(event, row.node);
    return said ? { row, ...said } : null;
  };
  const hover = (event: DragEvent) => {
    const here = under(event);
    if (!here) { calm(); return; }
    event.preventDefault();
    event.stopPropagation();
    event.dataTransfer.dropEffect = here.refusal ? "none" : here.effect;
    if (over?.id === here.row.id && over.refusal === here.refusal) return;
    clearTimeout(resting.current);
    setOver({ id: here.row.id, refusal: here.refusal });
    if (here.row.branch && !here.row.open) resting.current = setTimeout(() => toggle(live.current.rowOf.get(here.row.id), true), 650);
  };
  const land = (event: DragEvent) => {
    const here = under(event);
    calm();
    if (!here) return;
    event.preventDefault();
    event.stopPropagation();
    if (!here.refusal) drops!.onDrop(event, here.row.node);
  };
  // A drag outlives the render it began in.
  const live = useRef({ aim, put, rowOf });
  live.current = { aim, put, rowOf };

  if (loading || problem || !nodes.length) return <div className={cx("du-navigation-scope du-navigation-rows", className)} style={style} data-size={own} role="tree" aria-label={label} aria-busy={loading || undefined}>
    {loading ? <State kind="loading" /> : problem ? <State kind="failed" description={problem} actions={onRetry && <Button size="sm" icon="refresh" action={onRetry}>{labels.retry}</Button>} /> : typeof empty === "string" || !empty ? <State kind="empty" title={empty} /> : empty}
  </div>;

  const drop = carried?.drop;
  return <div ref={rowsRef} role="tree" aria-label={label} tabIndex={0} aria-multiselectable={selectionMode === "multiple" || undefined} aria-activedescendant={active !== null ? `${id}-${active}` : undefined}
    className={cx("du-navigation-scope du-navigation-rows du-navigation-scroll", className)} style={style} data-size={own} data-kind="tree" data-keyed={keyed ? "" : undefined} data-guides={guides ? "" : undefined}
    onDragOver={drops && hover} onDrop={drops && land} onDragLeave={drops && (event => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) calm(); })}
    onKeyDown={press} onFocus={event => {
      if (event.target !== box.current) return;
      if (event.target.matches(":focus-visible")) setKeyed(true);
      if (active === null) setActive(selected.find(key => rowOf.has(key)) ?? keys[0] ?? null);
    }}>
    {!rows.length && <State kind="empty" title={labels.noMatch} />}
    <div ref={view.listRef} className="du-navigation-rows-all" style={{ height: view.total }} role="presentation">
      <div className="du-navigation-rows-shown" style={{ transform: `translateY(${view.offset}px)` }} role="presentation">
        {rows.slice(view.start, view.end).map((row, i) => {
          const index = view.start + i, depth = { "--_depth": row.depth } as CSSProperties;
          if (row.kind !== "node") return <div key={row.id} ref={view.measure} data-index={index} data-key={row.id} className="du-navigation-row" data-aside={row.kind} style={depth} role="presentation">
            <Guides depth={row.depth} />
            <span className="du-navigation-row-aside" role={row.kind === "failed" ? "alert" : undefined}>{row.kind === "loading" ? <><Spinner size="xs" />{labels.loading}</> : row.kind === "empty" ? labels.emptyBranch : row.error || labels.failed}</span>
            {row.kind === "failed" && <button type="button" className="du-navigation-row-retry" tabIndex={-1} onClick={() => { const above = rowOf.get(row.parent); if (above) load(above.node); }}>{labels.retry}</button>}
          </div>;
          const { node } = row, on = selected.includes(row.id), ranges = found?.found.get(row.id), icon = typeof node.icon === "function" ? node.icon(row.open) : node.icon, mark = ticks && tickOf(node, ticks);
          return <div key={row.id} ref={view.measure} id={`${id}-${row.id}`} data-row={row.id} data-index={index} data-key={row.id} role="treeitem" aria-level={row.depth + 1} aria-posinset={row.at + 1} aria-setsize={row.size}
            aria-expanded={row.branch ? row.open : undefined} aria-selected={selectionMode === "none" ? undefined : on} aria-checked={mark} aria-disabled={node.disabled || undefined} className="du-navigation-row" style={depth}
            data-active={row.id === active ? "" : undefined} data-on={on ? "" : undefined} data-asked={asked?.node.id === row.id ? "" : undefined} data-into={drop?.into === row.id || over?.id === row.id && !over.refusal ? "" : undefined} data-refused={over?.id === row.id && over.refusal ? "" : undefined}
            draggable={!!drops?.onStart && !node.fixed && renaming !== row.id || undefined} onDragStart={drops?.onStart && (event => drops.onStart!(event, node))} data-carried={carried?.ids.includes(row.id) ? "" : undefined}
            onClick={event => {
              if (node.disabled || !event.currentTarget.contains(event.target as Node) || renaming === row.id) return;
              click(event, row.id);
              if (toggleOnPress && row.branch && !event.ctrlKey && !event.metaKey && !event.shiftKey && event.detail < 2) toggle(row);
            }}
            onDoubleClick={event => { if (!node.disabled && event.currentTarget.contains(event.target as Node) && !(row.branch && toggleOnPress && !node.data)) onOpen?.(node); }}
            onPointerDown={event => { if (event.currentTarget.contains(event.target as Node)) grab(event, row); }}
            onContextMenu={event => {
              if (!menu || !event.currentTarget.contains(event.target as Node) || renaming) return;
              event.preventDefault();
              ask(row, menuPlace(event));
            }}>
            <Guides depth={row.depth} />
            <span className="du-navigation-row-turn" data-open={row.open ? "" : undefined} data-branch={row.branch ? "" : undefined} onClick={row.branch ? event => { event.stopPropagation(); setActive(row.id); toggle(row); } : undefined}
              onDoubleClick={event => event.stopPropagation()} aria-hidden="true">{row.branch && <Icon name="chevronRight" />}</span>
            {ticks && <Tick checked={mark ?? false} disabled={node.disabled} onPress={() => onCheckedChange?.(tick(node, ticks))} />}
            {icon && <span className="du-navigation-row-icon">{drawIcon(icon)}</span>}
            {renaming === row.id ? <InlineField value={node.label} label={labels.rename} stem={!row.branch && !node.draft} fresh={node.draft} check={name => checkName?.(node, name)} onCommit={name => onRename?.(node, name)}
              onClose={(byKey, saved) => { setRenaming(null); if (!saved) onRenameCancel?.(node); if (byKey) box.current?.focus({ preventScroll: true }); }} />
              : <span className="du-navigation-row-words" title={node.label}><span className="du-navigation-row-name"><Highlight ranges={ranges}>{node.label}</Highlight></span>{node.description && <span className="du-navigation-row-beside">{node.description}</span>}</span>}
            {over?.id === row.id && over.refusal ? <span className="du-navigation-row-refusal">{over.refusal}</span> : node.meta != null && renaming !== row.id && <span className="du-navigation-row-meta">{node.meta}</span>}
            {(actions || menu) && renaming !== row.id && !node.disabled && <span className="du-navigation-row-acts" onClick={event => event.stopPropagation()} onDoubleClick={event => event.stopPropagation()} onPointerDown={event => event.stopPropagation()}>{actions?.(node)}
              {menu && <IconButton size="xs" tabIndex={-1} icon="more" label={`${labels.moreActions}：${node.label}`} hint={labels.moreActions} onClick={event => ask(row, { at: event.currentTarget, keyed: event.detail === 0 })} />}</span>}
          </div>;
        })}
      </div>
      {drop?.line != null && <span className="du-navigation-landing du-navigation-rows-landing" style={{ top: drop.line, "--_depth": drop.depth } as CSSProperties} />}
    </div>
    {menu && <MenuAt at={asked?.at ?? null} keyed={asked?.keyed} label={asked?.node.label} size={own} from={() => box.current} onClose={() => setAsked(null)}
      entries={asked ? withRename(menu(asked.node, selected.includes(asked.node.id) ? selected : [asked.node.id])) : undefined} />}
    {carried && <Ghost at={carried} from={() => box.current} count={carried.ids.length} refusal={carried.refusal}>{rowOf.get(carried.ids[0]!)?.node.label ?? labels.dragging(carried.ids.length)}</Ghost>}
    {onMove && <Announce>{said}</Announce>}
  </div>;

  /** An entry called "rename" with nothing to do of its own starts the writing here. */
  function withRename(entries: MenuEntryList): MenuEntryList {
    return entries.map(entry => entry && (entry.type === undefined || entry.type === "item") && entry.id === "rename" && !entry.onSelect && onRename ? { ...entry, onSelect: () => { if (asked) setRenaming(asked.node.id); } } : entry);
  }
}

const Guides = ({ depth }: { depth: number }) => <>{Array.from({ length: depth }, (_, at) => <span key={at} className="du-navigation-row-guide" style={{ "--_at": at } as CSSProperties} aria-hidden="true" />)}</>;

export const Tick = ({ checked, disabled, onPress }: { checked: boolean | "mixed"; disabled?: boolean; onPress: (event: { shiftKey: boolean }) => void }) =>
  <span className="du-navigation-tick" data-on={checked ? "" : undefined} data-disabled={disabled ? "" : undefined} aria-hidden="true" onPointerDown={event => event.stopPropagation()}
    onDoubleClick={event => event.stopPropagation()} onClick={event => { event.stopPropagation(); if (!disabled) onPress(event); }}>{checked === "mixed" ? <Icon name="minus" /> : checked ? <Icon name="check" /> : null}</span>;
