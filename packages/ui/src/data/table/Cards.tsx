import { useId, useImperativeHandle, useMemo, useRef, useState, type KeyboardEvent, type Ref } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { Skeleton } from "../../foundation/Loading.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { isComposing } from "../../foundation/utils.ts";
import { Say } from "../core/Controls.tsx";
import { type Anchor } from "../core/Float.tsx";
import { useVirtual } from "../core/virtual.ts";
import { toCsv } from "./csv.ts";
import { textOf } from "./items.ts";
import { emptyView, orderedColumns } from "./layout.ts";
import type { TableModel } from "./model.ts";
import { MoreLine, TableNotice, useLoadMore } from "./Notice.tsx";
import type { DataColumn, DataTableHandle } from "./types.ts";
import "../styles/base.css";
import { MenuAt } from "../../navigation/overlay/Menu.tsx";
import { CheckInput } from "../../foundation/Check.tsx";
import "../styles/table.css";

/**
 * 窄处的表格：每行一张卡片，标题列在上，其余列按“名字 值”排开。
 * 排序、筛选、勾选、行操作、展开都还在，用同一份状态，变宽时原样回到表格。
 */
export function TableCards<Row>({ model, handle }: { model: TableModel<Row>; handle?: Ref<DataTableHandle> }) {
  const { props, w, view, items, indexOf, selected, selection } = model;
  const { columns, rowActions, detail, more, status = "ready" } = props;
  const scroller = useRef<HTMLDivElement>(null);
  const [active, setActive] = useState<string | null>(null);
  const [menu, setMenu] = useState<{ row: Row; anchor: Anchor } | null>(null);
  const at = active === null ? -1 : indexOf.get(active) ?? -1;
  const virtual = useVirtual({ count: items.length, estimate: 104, scroller, overscan: 4, keep: at, indexOf: (key) => indexOf.get(key) ?? -1, version: useMemo(() => ({}), [items]) });
  useLoadMore(more, virtual, items.length, status);

  const shown = useMemo(() => orderedColumns(columns, view.order).filter((column) => !view.hidden.includes(column.key) && column.card !== "hide"), [columns, view.order, view.hidden]);
  const title = shown.find((column) => column.card === "title") ?? shown[0];
  const lead = shown.filter((column) => column !== title && column.card === "lead");
  const rest = shown.filter((column) => column !== title && column.card !== "lead");
  const draw = (column: DataColumn<Row>, row: Row) => column.render?.(row, { active: false, selected: false, width: 320 }) ?? textOf(column, row, w.locale, w);

  useImperativeHandle(handle, () => ({
    focus: () => scroller.current?.focus(),
    scrollTo: (key, align = "center") => { const index = indexOf.get(key); if (index !== undefined) { virtual.scrollTo(index, align); setActive(key); } },
    toCsv: () => toCsv(selected.size ? model.rowItems.filter((item) => selected.has(item.key)).map((item) => item.row) : props.rows, shown),
    resetView: () => model.change({ ...emptyView, ...props.defaultView }),
  }));

  const keyed = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event) || event.target !== event.currentTarget) return;
    const to = event.key === "ArrowDown" ? at + 1 : event.key === "ArrowUp" ? at - 1 : event.key === "Home" ? 0 : event.key === "End" ? items.length - 1 : null;
    const item = items[at];
    if (to !== null) {
      event.preventDefault();
      const next = Math.max(0, Math.min(items.length - 1, to));
      if (items[next]) { setActive(items[next].key); virtual.scrollTo(next); }
    } else if (event.key === "Enter" && item) {
      event.preventDefault();
      if (item.kind === "group") model.toggleGroup(item.key); else if (props.onRowOpen) props.onRowOpen(item.row); else if (detail) model.toggleExpanded(item.key);
    } else if (event.key === " " && item?.kind === "row") { event.preventDefault(); if (selection !== "none") model.toggleSelected(item.key); else if (detail) model.toggleExpanded(item.key); }
  };

  const uid = useId();
  return <>
    <div ref={scroller} className="du-data-scroll du-data-cards" role="list" tabIndex={0} aria-label={props.label} aria-busy={status === "loading" || status === "refreshing" || undefined}
      aria-activedescendant={at >= 0 ? `${uid}-${at}` : undefined} onScroll={virtual.onScroll} onKeyDown={keyed}>
      {items.length > 0 && <div className="du-data-body" style={{ height: virtual.total + (more ? 48 : 0) }}>
        {virtual.indexes.map((index) => {
          const item = items[index];
          if (!item) return null;
          const place = { ref: virtual.measure(item.key), id: `${uid}-${index}`, role: "listitem", style: { top: virtual.offset(index) }, "data-active": index === at || undefined };
          if (item.kind === "group") return <div key={item.key} {...place} className="du-data-card-group">
            <button type="button" aria-expanded={item.open} tabIndex={-1} onClick={() => model.toggleGroup(item.key)}><Icon name="chevronRight" size="sm" /><strong>{item.label}</strong><span className="du-data-count">{item.rows.length}</span></button>
          </div>;
          const open = Boolean(detail) && model.expanded.has(item.key);
          return <div key={item.key} {...place} className="du-data-card" data-selected={selected.has(item.key) || undefined} data-current={props.currentRow === item.key || undefined} data-tone={props.rowTone?.(item.row)}
            data-openable={props.onRowOpen ? "" : undefined} onClick={(event) => {
              if ((event.target as Element).closest("a, button, input, [data-du-stop]")) return;
              setActive(item.key);
              props.onRowOpen?.(item.row);
            }}>
            <div className="du-data-card-head" style={{ paddingInlineStart: item.depth * 16 }}>
              {selection !== "none" && <CheckInput checked={selected.has(item.key)} disabled={!(props.canSelect?.(item.row) ?? true)} aria-label={w.selectRow} onChange={() => model.toggleSelected(item.key)} />}
              {item.branch && <button type="button" className="du-data-fold" aria-expanded={item.branch === "open"} aria-label={item.branch === "open" ? w.collapse : w.expand} onClick={() => model.toggleBranch(item.key)}><Icon name="chevronRight" size="sm" /></button>}
              <div className="du-data-card-title">{title && draw(title, item.row)}</div>
              {lead.map((column) => <span key={column.key}>{draw(column, item.row)}</span>)}
              {detail && <IconButton size="xs" icon={open ? "chevronUp" : "chevronDown"} label={w.rowDetail} aria-expanded={open} onClick={() => model.toggleExpanded(item.key)} />}
              {rowActions && <IconButton size="xs" icon="more" label={w.rowActions} aria-haspopup="menu" onClick={(event) => setMenu({ row: item.row, anchor: event.currentTarget })} />}
            </div>
            <dl>{rest.filter((column) => textOf(column, item.row, w.locale, w) !== "").map((column) => <div key={column.key}><dt>{column.title}</dt><dd>{draw(column, item.row)}</dd></div>)}</dl>
            {open && <div className="du-data-card-detail" data-du-stop="">{detail!(item.row)}</div>}
          </div>;
        })}
        {more && <MoreLine more={more} top={virtual.total} />}
      </div>}
      {items.length === 0 && (status === "loading" ? <div className="du-data-card-bones" aria-hidden="true">{[0, 1, 2, 3].map((index) => <div key={index} className="du-data-card" style={{ opacity: 1 - index * 0.2 }}>
        <Skeleton width={"58%"} height={14} /><Skeleton width={"86%"} /><Skeleton width={"40%"} />
      </div>)}</div> : <TableNotice model={model} width={0} />)}
    </div>
    {menu && <MenuAt at={menu.anchor} onClose={() => setMenu(null)} label={w.rowActions} entries={rowActions?.(menu.row) ?? []} align="end" />}
    <Say>{model.said}</Say>
  </>;
}
