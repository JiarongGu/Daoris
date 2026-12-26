import { type PointerEvent } from "react";
import { Hint } from "../../foundation/hint.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { beginDrag } from "../../foundation/drag.ts";
import type { DataWords } from "../core/words.tsx";
import type { PlacedColumn } from "./layout.ts";
import { cellStyle } from "./Row.tsx";
import type { DataColumn, SortRule } from "./types.ts";
import "../styles/base.css";
import { CheckInput } from "../../foundation/check.tsx";
import "../styles/table.css";

export interface HeaderCellProps<Row> {
  place: PlacedColumn<Row>;
  id: string;
  index: number;
  active: boolean;
  sort: readonly SortRule[];
  chosen: "all" | "some" | "none";
  dragging: boolean;
  drop?: "before" | "after" | undefined;
  onSort: (column: DataColumn<Row>, add: boolean) => void;
  onSelectAll: () => void;
  onMenu: (column: DataColumn<Row>, anchor: Element) => void;
  /** 拖动中逐次报告；松手时 done，宽度没变则为 null。 */
  onResize: (column: DataColumn<Row>, width: number | null, done: boolean) => void;
  onFit: (column: DataColumn<Row>) => void;
  onDrag: (key: string, event: { clientX: number } | null, done?: boolean) => void;
  w: DataWords;
}

export function HeaderCell<Row>({ place, id, index, active, sort, chosen, dragging, drop, onSort, onSelectAll, onMenu, onResize, onFit, onDrag, w }: HeaderCellProps<Row>) {
  const { column } = place;
  const shared = {
    id, role: "columnheader", "aria-colindex": index + 1, className: "du-data-cell du-data-head-cell", "data-col": place.key, "data-special": place.special,
    "data-pin": place.region === "center" ? undefined : place.region, "data-edge": place.edge || undefined, "data-active": active || undefined, style: cellStyle(place),
  };
  if (!column) return <div {...shared} aria-label={place.special === "select" ? w.selectAll : place.special === "actions" ? w.rowActions : w.rowDetail} onClick={place.special === "select" ? onSelectAll : undefined}>
    {place.special === "select" && <CheckInput checked={chosen === "all"} mixed={chosen === "some"} readOnly tabIndex={-1} aria-label={w.selectAll} />}
  </div>;

  const rule = sort.find((item) => item.key === column.key);
  const sortable = column.sortable !== false;

  // 拖过几个像素才算挪列，短按仍是排序。
  const grab = (event: PointerEvent<HTMLElement>) => {
    if (column.movable === false || event.pointerType === "touch") return;
    beginDrag(event, { threshold: 6, onMove: ({ x }) => onDrag(column.key, { clientX: x }), onEnd: (kept) => onDrag(column.key, null, kept) });
  };

  const stretch = (event: PointerEvent<HTMLElement>) => {
    event.stopPropagation();
    const start = place.width, sign = place.region === "right" ? -1 : 1;
    let width = start;
    beginDrag(event, { threshold: 2, cursor: "col", onMove: ({ dx }) => { width = start + dx * sign; onResize(column, width, false); }, onEnd: (kept) => onResize(column, kept && width !== start ? width : null, true) });
  };

  const title = <span className="du-data-head-title">{column.title}</span>;
  return <div {...shared} data-align={column.align} data-sorted={rule ? "" : undefined} data-dragging={dragging || undefined} data-drop={drop} aria-sort={rule ? (rule.direction === "asc" ? "ascending" : "descending") : sortable ? "none" : undefined}
    onContextMenu={(event) => { event.preventDefault(); onMenu(column, event.currentTarget); }}>
    <div className="du-data-head-press" data-sortable={sortable || undefined} onPointerDown={grab} onClick={(event) => { if (sortable) onSort(column, event.shiftKey); }}>
      {column.hint ? <Hint content={column.hint} align="start">{title}</Hint> : title}
      {rule && <span className="du-data-sort"><Icon name={rule.direction === "asc" ? "arrowUp" : "arrowDown"} size="xs" />{sort.length > 1 && <small>{sort.indexOf(rule) + 1}</small>}</span>}
    </div>
    <button type="button" className="du-data-head-more" tabIndex={-1} aria-haspopup="menu" aria-label={w.columnMenu(column.title)} onClick={(event) => onMenu(column, event.currentTarget)}><Icon name="chevronDown" size="xs" /></button>
    {column.resizable !== false && <span className="du-data-grip" data-side={place.region === "right" ? "start" : "end"} title={w.resizeColumn(column.title)} onPointerDown={stretch} onDoubleClick={() => onFit(column)} />}
  </div>;
}
