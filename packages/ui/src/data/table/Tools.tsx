import { NativeSelect } from "../../foundation/input.tsx";
import { useState, type ReactNode } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { Float } from "../core/float.tsx";
import { useDataWords } from "../core/words.tsx";
import { emptyView, orderedColumns, pinOf } from "./layout.ts";
import type { DataColumn, DataTableView, RowHeight } from "./types.ts";
import "../styles/base.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { CheckInput } from "../../foundation/check.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import "../styles/table.css";

export interface DataTableToolsProps<Row> extends RootProps {
  columns: readonly DataColumn<Row>[];
  view: DataTableView;
  onViewChange: (view: DataTableView) => void;
  /** 恢复默认时回到哪里。 */
  defaultView?: Partial<DataTableView>;
  /** 显示哪几样，默认全部。 */
  show?: readonly ("sort" | "group" | "columns" | "density" | "export")[];
  onExport?: () => void;
  /** 左侧放标题、计数或筛选。 */
  children?: ReactNode;
}

const densityIcons: Record<RowHeight, IconName> = { sm: "group", md: "rows", lg: "table" };

/** 表格上方的一排：排序、分组、列、行高、导出。和表格共用同一个 view。 */
export function DataTableTools<Row>({ columns, view, onViewChange, defaultView, show = ["sort", "group", "columns", "density", "export"], onExport, children, className, style, ref }: DataTableToolsProps<Row>) {
  const w = useDataWords();
  const change = (patch: Partial<DataTableView>) => onViewChange({ ...view, ...patch });
  const groupable = columns.filter((column) => column.groupable);
  const grouped = columns.find((column) => column.key === view.groupBy);
  const first = view.sort[0], sorted = columns.find((column) => column.key === first?.key);
  return <div style={style} ref={ref} className={cx("du-data-tools", className)} role="toolbar" aria-label={w.table}>
    <div className="du-data-tools-lead">{children}</div>
    {show.includes("sort") && <MenuButton label={w.sort} icon="sort" variant="ghost" end={false} tone={first ? "accent" : undefined} align="end" entries={[
      ...columns.filter((column) => column.sortable !== false).map((column) => {
        const rule = view.sort.find((item) => item.key === column.key);
        return { id: column.key, label: column.title, checked: Boolean(rule), keepOpen: true, description: rule && <Icon name={rule.direction === "asc" ? "arrowUp" : "arrowDown"} size="sm" />,
          onSelect: () => change({ sort: !rule ? [{ key: column.key, direction: column.firstSort ?? "asc" }] : rule.direction === (column.firstSort ?? "asc") ? [{ key: column.key, direction: rule.direction === "asc" ? "desc" : "asc" }] : [] }) };
      }),
      ...(first ? [{ type: "separator" as const }, { id: ":clear", label: w.sortClear, checked: false, onSelect: () => change({ sort: [] }) }] : []),
    ]}>{sorted ? sorted.title : w.sort}</MenuButton>}
    {show.includes("group") && groupable.length > 0 && <MenuButton label={w.groupBy} icon="layers" variant="ghost" end={false} tone={grouped ? "accent" : undefined} align="end" entries={[
      { id: ":none", label: w.noGroup, checked: !grouped, onSelect: () => change({ groupBy: null }) },
      ...groupable.map((column) => ({ id: column.key, label: column.title, checked: column === grouped, onSelect: () => change({ groupBy: column.key }) })),
    ]}>{grouped ? grouped.title : w.groupBy}</MenuButton>}
    {show.includes("columns") && <ColumnPicker columns={columns} view={view} onChange={change} onReset={() => onViewChange({ ...emptyView, ...defaultView })} />}
    {show.includes("density") && <MenuButton label={w.density} icon={densityIcons[view.rowHeight]} align="end" entries={(["sm", "md", "lg"] as const).map((density) => ({ id: density, label: w.densities[density], checked: view.rowHeight === density, onSelect: () => change({ rowHeight: density }) }))} />}
    {show.includes("export") && onExport && <IconButton size="sm" icon="download" label={w.exportCsv} onClick={onExport} />}
  </div>;
}

function ColumnPicker<Row>({ columns, view, onChange, onReset }: { columns: readonly DataColumn<Row>[]; view: DataTableView; onChange: (patch: Partial<DataTableView>) => void; onReset: () => void }) {
  const w = useDataWords();
  const [anchor, setAnchor] = useState<Element | null>(null);
  const [query, setQuery] = useState("");
  const ordered = orderedColumns(columns, view.order);
  const shown = ordered.filter((column) => !view.hidden.includes(column.key));
  const found = ordered.filter((column) => column.title.toLowerCase().includes(query.trim().toLowerCase()));
  const shift = (key: string, step: number) => {
    const order = ordered.map((column) => column.key), from = order.indexOf(key);
    order.splice(from, 1);
    order.splice(from + step, 0, key);
    onChange({ order });
  };
  return <>
    <Button size="sm" variant="ghost" icon="columns" aria-haspopup="dialog" aria-expanded={anchor !== null} onClick={(event) => { setAnchor(anchor ? null : event.currentTarget); setQuery(""); }}>{w.columns}{shown.length < columns.length && <span className="du-data-count">{shown.length}/{columns.length}</span>}</Button>
    {anchor && <Float anchor={anchor} onClose={() => setAnchor(null)} label={w.columns} align="end" width={272} className="du-data-picker">
      {columns.length > 8 && <SearchField size="sm" value={query} onChange={setQuery} />}
      <ul>{found.map((column) => {
        const at = ordered.indexOf(column), visible = !view.hidden.includes(column.key), pin = pinOf(column, view);
        return <li key={column.key}>
          <label><CheckInput checked={visible} disabled={column.hideable === false || (visible && shown.length === 1)} onChange={() => onChange({ hidden: visible ? [...view.hidden, column.key] : view.hidden.filter((key) => key !== column.key) })} /><span>{column.title}</span></label>
          {!query && column.movable !== false && <span className="du-data-picker-acts" data-pinned={pin ? "" : undefined}>
            <IconButton size="xs" icon="chevronUp" label={w.moveUp} disabled={at === 0} onClick={() => shift(column.key, -1)} />
            <IconButton size="xs" icon="chevronDown" label={w.moveDown} disabled={at === ordered.length - 1} onClick={() => shift(column.key, 1)} />
            <IconButton size="xs" pressed={Boolean(pin)} icon="pin" label={pin ? w.unpin : w.pinLeft} onClick={() => onChange({ pins: { ...view.pins, [column.key]: pin ? "none" : "left" } })} />
          </span>}
        </li>;
      })}</ul>
      <footer><Button size="xs" variant="ghost" onClick={() => { onReset(); }}>{w.resetView}</Button></footer>
    </Float>}
  </>;
}

export interface BulkBarProps extends RootProps { count: number; onClear: () => void; children?: ReactNode; }

/** 选中之后浮在表格底部的一条。没有选中就不出现，也不占地方。 */
export function BulkBar({ count, onClear, children, className, style, ref }: BulkBarProps) {
  const w = useDataWords();
  if (!count) return null;
  return <div style={style} ref={ref} className={cx("du-data-bulk", className)} role="toolbar" aria-label={w.selected(count)}>
    <strong aria-live="polite">{w.selected(count)}</strong><span className="du-data-bulk-acts">{children}</span><IconButton size="sm" icon="close" label={w.clearSelection} shortcut="Esc" onClick={onClear} />
  </div>;
}

export interface DataPagerProps extends RootProps<HTMLElement> {
  page: number;
  pageSize: number;
  total: number;
  onPageChange: (page: number) => void;
  pageSizes?: readonly number[];
  onPageSizeChange?: (size: number) => void;
}

/** 首尾两页总在，当前页左右各留一页，其余收成省略号。 */
export function pageNumbers(page: number, pages: number): (number | "gap")[] {
  if (pages <= 7) return Array.from({ length: pages }, (_, index) => index + 1);
  const from = Math.max(2, Math.min(page - 1, pages - 4)), to = Math.min(pages - 1, Math.max(page + 1, 5));
  return [1, ...(from > 2 ? ["gap" as const] : []), ...Array.from({ length: to - from + 1 }, (_, index) => from + index), ...(to < pages - 1 ? ["gap" as const] : []), pages];
}

/** 分页。page 从 1 起。数据能一次给全时不需要它，表格自己会虚拟滚动。 */
export function DataPager({ page, pageSize, total, onPageChange, pageSizes, onPageSizeChange, className, style, ref }: DataPagerProps) {
  const w = useDataWords();
  const pages = Math.max(1, Math.ceil(total / pageSize)), at = Math.min(pages, Math.max(1, page));
  const go = (next: number) => { if (next >= 1 && next <= pages && next !== at) onPageChange(next); };
  return <nav style={style} ref={ref} className={cx("du-data-pager", className)} aria-label={w.page(at, pages)}>
    <span className="du-data-pager-count">{total ? `${((at - 1) * pageSize + 1).toLocaleString(w.locale)}–${Math.min(total, at * pageSize).toLocaleString(w.locale)} / ` : ""}{w.rows(total)}</span>
    {onPageSizeChange && pageSizes && <label className="du-data-pager-size">{w.perPage}<NativeSelect size="xs" value={pageSize} onChange={(next) => onPageSizeChange(Number(next))}>{pageSizes.map((size) => <option key={size}>{size}</option>)}</NativeSelect></label>}
    <span className="du-data-pager-pages">
      <IconButton size="xs" icon="chevronLeft" label={w.previousPage} disabled={at === 1} onClick={() => go(at - 1)} />
      {pageNumbers(at, pages).map((item, index) => item === "gap" ? <span key={`gap${index}`} className="du-data-pager-gap" aria-hidden="true">…</span>
        : <button key={item} type="button" className="du-data-page" aria-current={item === at ? "page" : undefined} aria-label={w.page(item, pages)} onClick={() => go(item)}>{item}</button>)}
      <IconButton size="xs" icon="chevronRight" label={w.nextPage} disabled={at === pages} onClick={() => go(at + 1)} />
    </span>
  </nav>;
}
