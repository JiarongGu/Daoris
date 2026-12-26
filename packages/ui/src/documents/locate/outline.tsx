import { useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type HTMLAttributes, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { fold } from "../core/find.ts";
import { flattenOutline, type OutlineItem } from "../core/model.ts";
import { reveal } from "../core/dom.ts";
import { useHoverCard } from "../parts/hover-card.ts";
import { Popup } from "../parts/popup.tsx";
import { useDocumentWords } from "../words.tsx";
import { keepInView, useReadingPlace } from "./follow.ts";
import "./outline.css";

export interface DocumentOutlineProps extends Omit<HTMLAttributes<HTMLElement>, "onSelect">, Pick<RootProps<HTMLElement>, "ref"> {
  items: readonly OutlineItem[];
  /** 正在读的那一节。 */
  current?: string | undefined;
  onSelect: (id: string) => void;
  /** 标题前的编号，与正文的 numbered 用同一份。 */
  numbers?: ReadonlyMap<string, string> | undefined;
  /** 行尾的小字，例如这一节有几条批注。 */
  note?: ((id: string) => ReactNode) | undefined;
  /** 标题很多时给一个筛选框。 */
  filterable?: boolean | undefined;
  /** 有下级的标题可以收起，默认可以。 */
  collapsible?: boolean;
  /** 一开始展开到第几层，默认全部展开。 */
  depth?: number;
}

interface Row {
  item: OutlineItem;
  depth: number;
  parent?: string;
}

const deep = (items: readonly OutlineItem[], depth: number, limit: number, into: Set<string>): Set<string> => {
  for (const item of items) {
    if (depth >= limit && item.children.length > 0) into.add(item.id);
    deep(item.children, depth + 1, limit, into);
  }
  return into;
};

/** 目录。方向键走动，左右键收起展开，回车跳过去。 */
export function DocumentOutline({ items, current, onSelect, numbers, note, filterable, collapsible = true, depth = Infinity, className, ref, ...rest }: DocumentOutlineProps) {
  const words = useDocumentWords();
  const tree = useRef<HTMLDivElement>(null);
  const [closed, setClosed] = useState<ReadonlySet<string>>(() => deep(items, 1, depth, new Set()));
  const [focused, setFocused] = useState<string>();
  const [query, setQuery] = useState("");
  const wanted = fold(query.trim());

  const rows = useMemo(() => {
    const list: Row[] = [];
    const walk = (level: readonly OutlineItem[], at: number, parent: string | undefined): boolean => {
      let any = false;
      for (const item of level) {
        const place = list.length;
        const row: Row = { item, depth: at, ...(parent === undefined ? {} : { parent }) };
        list.push(row);
        // 筛选时留住对得上的，也留住它的上级
        const hidden = !wanted && collapsible && closed.has(item.id);
        const below = hidden ? false : walk(item.children, at + 1, item.id);
        if (wanted && !below && !fold(item.text).includes(wanted)) list.length = place;
        else any = true;
      }
      return any;
    };
    walk(items, 0, undefined);
    return list;
  }, [items, closed, wanted, collapsible]);

  // 正在读的那一节被收起来时，亮它看得见的上级
  const shownActive = useMemo(() => {
    if (!current) return undefined;
    const visible = new Set(rows.map((row) => row.item.id));
    if (visible.has(current)) return current;
    const path = (level: readonly OutlineItem[]): string[] | undefined => {
      for (const item of level) {
        if (item.id === current) return [item.id];
        const below = path(item.children);
        if (below) return [item.id, ...below];
      }
      return undefined;
    };
    return path(items)?.findLast((id) => visible.has(id));
  }, [current, rows, items]);

  const rowOf = (id: string) => tree.current?.querySelector<HTMLElement>(`[data-row="${CSS.escape(id)}"]`);
  const [bar, setBar] = useState<{ top: number; height: number }>();
  useLayoutEffect(() => {
    const row = shownActive === undefined ? undefined : rowOf(shownActive)?.parentElement;
    if (!row) { setBar(undefined); return; }
    setBar({ top: row.offsetTop, height: row.offsetHeight });
    keepInView(row);
  }, [shownActive, rows]);

  const toggle = (id: string, open = closed.has(id)) => {
    setClosed((old) => {
      const next = new Set(old);
      if (open) next.delete(id);
      else next.add(id);
      return next;
    });
  };
  const stop = rows.some((row) => row.item.id === focused) ? focused : shownActive ?? rows[0]?.item.id;
  const go = (id: string | undefined) => { if (id !== undefined) { setFocused(id); rowOf(id)?.focus(); } };

  const onKey = (event: KeyboardEvent<HTMLElement>) => {
    if (isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
    const at = rows.findIndex((row) => row.item.id === (event.target as HTMLElement).dataset.row);
    const row = rows[at];
    if (!row) return;
    const folds = collapsible && row.item.children.length > 0 && !wanted;
    switch (event.key) {
      case "ArrowDown": go(rows[at + 1]?.item.id); break;
      case "ArrowUp": go(rows[at - 1]?.item.id); break;
      case "Home": go(rows[0]?.item.id); break;
      case "End": go(rows[rows.length - 1]?.item.id); break;
      case "ArrowRight": if (folds && closed.has(row.item.id)) toggle(row.item.id, true); else if (rows[at + 1]?.parent === row.item.id) go(rows[at + 1].item.id); break;
      case "ArrowLeft": if (folds && !closed.has(row.item.id)) toggle(row.item.id, false); else go(row.parent); break;
      case "Enter": case " ": onSelect(row.item.id); break;
      default: return;
    }
    event.preventDefault();
  };

  const parents = useMemo(() => flattenOutline(items).filter((item) => item.children.length > 0).map((item) => item.id), [items]);
  const allClosed = parents.length > 0 && parents.every((id) => closed.has(id));

  return (
    <nav ref={ref} aria-label={words.outline} {...rest} className={cx("du-documents-outline", className)}>
      {filterable && items.length > 0 && (
        <div className="du-documents-outline-tools">
          <label className="du-documents-outline-filter">
            <Icon name="filter" size="sm" />
            <input value={query} placeholder={words.filterOutline} aria-label={words.filterOutline} onChange={(event) => setQuery(event.target.value)}
              onKeyDown={(event) => {
                if (isComposing(event)) return;
                if (event.key === "Escape" && query) { event.preventDefault(); event.stopPropagation(); setQuery(""); }
                else if (event.key === "ArrowDown") { event.preventDefault(); go(rows[0]?.item.id); }
                else if (event.key === "Enter" && wanted) { const hit = rows.find((row) => fold(row.item.text).includes(wanted)); if (hit) onSelect(hit.item.id); }
              }} />
          </label>
          {collapsible && parents.length > 0 && !wanted && (
            <IconButton size="xs" icon={allClosed ? "expand" : "shrink"} label={allClosed ? words.expandAll : words.collapseAll} onClick={() => setClosed(allClosed ? new Set() : new Set(parents))} />
          )}
        </div>
      )}
      {rows.length === 0 ? <p className="du-documents-outline-empty">{items.length === 0 ? words.noHeadings : words.outlineEmpty}</p> : (
        <div ref={tree} role="tree" aria-label={words.outline} className="du-documents-outline-tree" onKeyDown={onKey}>
          {bar && <span className="du-documents-outline-bar" aria-hidden="true" style={{ translate: `0 ${bar.top}px`, height: bar.height }} />}
          {rows.map(({ item, depth: at }) => {
            const folds = collapsible && item.children.length > 0 && !wanted;
            const open = !closed.has(item.id);
            const extra = note?.(item.id);
            return (
              <div key={item.id} className="du-documents-outline-row" style={{ "--_depth": at } as CSSProperties} data-depth={at} data-current={item.id === shownActive || undefined}>
                <div role="treeitem" data-row={item.id} aria-level={at + 1} aria-selected={item.id === shownActive} aria-current={item.id === current ? "location" : undefined}
                  {...(folds ? { "aria-expanded": open } : {})} tabIndex={item.id === stop ? 0 : -1} title={item.text}
                  onFocus={() => setFocused(item.id)} onClick={() => onSelect(item.id)}>
                  {numbers?.get(item.id) && <span className="du-documents-outline-number">{numbers.get(item.id)}</span>}
                  <span className="du-documents-outline-text">{item.text}</span>
                  {extra !== undefined && extra !== null && extra !== false && <span className="du-documents-outline-note">{extra}</span>}
                </div>
                {folds && (
                  <button type="button" tabIndex={-1} aria-label={open ? words.collapseSection(item.text) : words.expandSection(item.text)} data-open={open || undefined} onClick={() => toggle(item.id)}>
                    <Icon name="chevronRight" size="sm" />
                  </button>
                )}
              </div>
            );
          })}
        </div>
      )}
    </nav>
  );
}

export interface OutlineRailProps extends Omit<DocumentOutlineProps, "filterable" | "note" | "ref">, Pick<RootProps, "ref"> {
  /** 展开的目录在哪一边。 */
  side?: "left" | "right";
}

/** 窄地方的目录：平时只是一列短线，停上去或按下才展开。 */
export function OutlineRail({ items, current, onSelect, numbers, side = "right", className, ref, ...rest }: OutlineRailProps) {
  const words = useDocumentWords();
  const button = useRef<HTMLButtonElement>(null);
  const card = useHoverCard(90);
  const flat = useMemo(() => flattenOutline(items), [items]);
  if (flat.length === 0) return null;
  // 标题太多时抽着画，正在读的那条一定在
  const step = Math.ceil(flat.length / 36);
  const lines = flat.filter((item, at) => at % step === 0 || item.id === current);
  return (
    <div ref={ref} className={cx("du-documents-rail", className)}>
      <button ref={button} type="button" aria-label={words.outline} aria-expanded={card.state !== "closed"} {...card.trigger}>
        {lines.map((item) => <span key={item.id} data-level={Math.min(3, item.level)} data-current={item.id === current || undefined} />)}
      </button>
      {card.state !== "closed" && (
        <Popup key={card.state} anchor={button.current} side={side} align="center" onClose={card.close} takeFocus={card.state === "pinned"} className="du-documents-rail-card" {...card.card}>
          <DocumentOutline {...rest} items={items} current={current} numbers={numbers} onSelect={(id) => { onSelect(id); card.close(); }} />
        </Popup>
      )}
    </div>
  );
}

export interface ReadingProgressProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  /** 量谁的进度。 */
  root: RefObject<HTMLElement | null>;
  version?: unknown;
}

/** 顶上一条细线，读到哪里走到哪里。一屏放得下时不出现。 */
export function ReadingProgress({ root, version, className, ref, ...rest }: ReadingProgressProps) {
  const words = useDocumentWords();
  const { progress, short } = useReadingPlace(root, version);
  if (short) return null;
  return (
    <div ref={ref} role="progressbar" aria-label={words.progress} aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(progress * 100)} {...rest} className={cx("du-documents-progress", className)}>
      <span style={{ transform: `scaleX(${progress})` }} />
    </div>
  );
}

/** 离开开头一屏之后出现，按下回到开头。 */
export function BackToTop({ root, version, className, ref, ...rest }: ReadingProgressProps) {
  const words = useDocumentWords();
  const { away } = useReadingPlace(root, version);
  return (
    <div ref={ref} {...rest} className={cx("du-documents-top", className)} data-shown={away || undefined} inert={!away}>
      <IconButton variant="outline" round icon="arrowUp" label={words.backToTop} onClick={() => { if (root.current) reveal(root.current, { align: true, at: 0 }); }} />
    </div>
  );
}
