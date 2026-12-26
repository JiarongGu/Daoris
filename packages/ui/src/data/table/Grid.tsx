import { useEffect, useId, useImperativeHandle, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent, type Ref } from "react";
import { GlyphDrawing } from "../../foundation/icon.tsx";
import { useElementSize, useLatest } from "../../foundation/hooks.ts";
import { isComposing, reasonOf, writeClipboard } from "../../foundation/utils.ts";
import { type Anchor } from "../core/float.tsx";
import { Say } from "../core/controls.tsx";
import { useVirtual } from "../core/virtual.ts";
import { toCsv, toTsv } from "./csv.ts";
import type { EditState } from "./CellEdit.tsx";
import { HeaderCell } from "./Header.tsx";
import { textOf } from "./items.ts";
import { clampWidth, emptyView, headHeight, layoutColumns, moveColumn, orderedColumns, pinOf, rowHeights, visibleColumns, type Special } from "./layout.ts";
import type { TableModel } from "./model.ts";
import { MoreLine, TableNotice, TableSkeleton, useLoadMore } from "./Notice.tsx";
import { cellStyle, lineUp, TableRow } from "./Row.tsx";
import type { DataColumn, DataTableHandle } from "./types.ts";
import "../styles/base.css";
import { MenuAt, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import "../styles/table.css";

const summaryHeight = 38, moreHeight = 48;
const widthGlyph = "M3.5 4v12M16.5 4v12M6 10h8M8.2 7.7 5.9 10l2.3 2.3M11.8 7.7l2.3 2.3-2.3 2.3";
const inner = "a, button, input, select, textarea, label, [data-du-stop]";
interface Spot { row: number; column: number }

export function TableGrid<Row>({ model, handle }: { model: TableModel<Row>; handle?: Ref<DataTableHandle> }) {
  const { props, w, view, items, indexOf, selected, selection } = model;
  const { columns, rowActions, detail, more, currentRow, status = "ready" } = props;
  const uid = useId();
  const scroller = useRef<HTMLDivElement>(null);
  const head = useRef<HTMLDivElement>(null);
  const size = useElementSize(scroller);
  const room = size?.width ?? 0;
  const [stretch, setStretch] = useState<{ key: string; width: number } | null>(null);
  const [drag, setDrag] = useState<{ key: string; target?: string; after?: boolean } | null>(null);
  const dragAt = useRef<typeof drag>(null);
  const [spot, setSpot] = useState<{ row: string; column: string } | null>(null);
  const [edit, setEdit] = useState<EditState | null>(null);
  const [saving, setSaving] = useState<ReadonlyMap<string, ReadonlyMap<string, string>>>(new Map());
  const [rowMenu, setRowMenu] = useState<{ row: Row; anchor: Anchor } | null>(null);
  const [columnMenu, setColumnMenu] = useState<{ column: DataColumn<Row>; anchor: Element } | null>(null);
  const [scrollX, setScrollX] = useState(0);
  const pivot = useRef<string | null>(null);

  const multi = selection === "multi", hasDetail = Boolean(detail), hasActions = Boolean(rowActions);
  const specials = useMemo<Special[]>(() => [...(selection !== "none" ? ["select" as const] : []), ...(hasDetail ? ["expand" as const] : []), ...(hasActions ? ["actions" as const] : [])], [selection, hasDetail, hasActions]);
  const layout = useMemo(() => layoutColumns(columns, stretch ? { ...view, widths: { ...view.widths, [stretch.key]: stretch.width } } : view, room, specials), [columns, view, stretch, room, specials]);
  const range = visibleColumns(layout, scrollX, room);

  const height = rowHeights[view.rowHeight];
  const hasSummary = columns.some((column) => column.summary) && items.length > 0;
  const headRow = ":head";
  const at: Spot | null = spot && { row: spot.row === headRow ? -1 : indexOf.get(spot.row) ?? -2, column: layout.at.get(spot.column) ?? 0 };
  const virtual = useVirtual({
    count: items.length, estimate: height, scroller, before: headHeight, after: hasSummary ? summaryHeight : 0, keep: at?.row ?? -1,
    indexOf: (key) => model.expanded.has(key) ? indexOf.get(key) ?? -1 : -1,
    version: useMemo(() => ({}), [items, model.expanded, height]),
  });

  useLoadMore(more, virtual, items.length, status);

  const scrolled = () => {
    const node = scroller.current;
    if (!node) return;
    virtual.onScroll();
    // 影子直接写在元素上，横向滚动不必为它重画。
    node.toggleAttribute("data-x", node.scrollLeft > 0);
    node.toggleAttribute("data-more-x", node.scrollLeft + node.clientWidth < node.scrollWidth - 1);
    node.toggleAttribute("data-y", node.scrollTop > 0);
    setScrollX((old) => Math.abs(old - node.scrollLeft) > 60 || node.scrollLeft === 0 ? node.scrollLeft : old);
  };
  useEffect(scrolled, [layout, room]);

  const go = (row: number, column: number) => {
    const toRow = Math.max(-1, Math.min(items.length - 1, row)), toColumn = Math.max(0, Math.min(layout.columns.length - 1, column));
    const place = layout.columns[toColumn];
    if (!place) return;
    setSpot({ row: toRow < 0 ? headRow : items[toRow]!.key, column: place.key });
    if (toRow >= 0) virtual.scrollTo(toRow);
    const node = scroller.current;
    if (node && place.region === "center") {
      const left = place.start - layout.left, right = place.start + place.width + layout.right;
      if (left < node.scrollLeft) node.scrollLeft = left;
      else if (right > node.scrollLeft + node.clientWidth) node.scrollLeft = Math.min(left, right - node.clientWidth);
    }
  };
  const firstColumn = Math.max(0, layout.columns.findIndex((place) => place.column));

  const openEdit = (row: number, column: number) => {
    const item = items[row], definition = layout.columns[column]?.column;
    if (!definition || item?.kind !== "row" || !model.editable(definition, item)) return false;
    go(row, column);
    setEdit({ key: item.key, column: definition.key, start: model.startValue(definition, item.row) });
    return true;
  };

  const mark = (row: string, column: string, draft?: string) => setSaving((old) => {
    const next = new Map(old), cells = new Map(old.get(row));
    if (draft === undefined) cells.delete(column); else cells.set(column, draft);
    if (cells.size) next.set(row, cells); else next.delete(row);
    return next;
  });

  const commit = (draft: string, then: "stay" | "next" | "back") => {
    if (!edit) return;
    const row = indexOf.get(edit.key) ?? -1, item = items[row], column = columns.find((one) => one.key === edit.column);
    if (item?.kind !== "row" || !column?.edit) { setEdit(null); return; }
    const number = column.edit.kind === "number" ? (draft.trim() === "" ? null : Number(draft.replaceAll(",", ""))) : draft;
    const problem = column.edit.check?.(draft, item.row) || (Number.isNaN(number) ? w.invalid : null);
    if (problem) { setEdit({ ...edit, start: draft, error: problem }); return; }
    setEdit(null);
    if (then === "stay") { if (document.activeElement?.closest("[role=grid],[role=treegrid]") === scroller.current || document.activeElement === document.body) scroller.current?.focus({ preventScroll: true }); }
    else {
      const step = then === "next" ? 1 : -1;
      let next = (at?.column ?? 0) + step;
      while (layout.columns[next] && !model.editable(layout.columns[next]!.column, item)) next += step;
      if (!layout.columns[next] || !openEdit(row, next)) scroller.current?.focus({ preventScroll: true });
    }
    if (draft === model.startValue(column, item.row)) return;
    const result = props.onCellEdit?.(item.row, column.key, number);
    if (!(result instanceof Promise)) return;
    mark(item.key, column.key, draft);
    result.then(() => mark(item.key, column.key), (fault: unknown) => {
      mark(item.key, column.key);
      setSpot({ row: item.key, column: column.key });
      setEdit({ key: item.key, column: column.key, start: draft, error: reasonOf(fault, w.failed) });
    });
  };
  const onEdit = useLatest(commit);
  const cancelEdit = useLatest(() => { setEdit(null); scroller.current?.focus({ preventScroll: true }); });

  const choose = (row: number, extend: boolean) => {
    const key = items[row]?.key;
    if (key === undefined || items[row]?.kind !== "row") return;
    const from = pivot.current === null ? -1 : indexOf.get(pivot.current) ?? -1;
    if (extend && multi && from >= 0) model.selectRange(from, row);
    else { model.toggleSelected(key); pivot.current = key; }
  };

  const openMenu = (row: Row, anchor: Anchor) => { if (rowActions?.(row).length) setRowMenu({ row, anchor }); };

  const locate = (event: MouseEvent): (Spot & { cell: HTMLElement }) | null => {
    const cell = (event.target as Element).closest<HTMLElement>(".du-data-cell"), line = cell?.closest<HTMLElement>(".du-data-row");
    if (!cell || !line) return null;
    return { row: Number(line.dataset.index), column: layout.at.get(cell.dataset.col ?? "") ?? 0, cell };
  };

  const clicked = (event: MouseEvent) => {
    const where = locate(event);
    const item = where && items[where.row];
    if (!where || !item || edit) return;
    const target = event.target as Element, special = layout.columns[where.column]?.special;
    setSpot({ row: item.key, column: layout.columns[where.column]!.key });
    if (item.kind === "group") { model.toggleGroup(item.key); return; }
    if (special === "select") { choose(where.row, event.shiftKey); return; }
    if (special === "expand") { model.toggleExpanded(item.key); return; }
    if (special === "actions") { openMenu(item.row, where.cell); return; }
    if (target.closest("[data-branch]")) { model.toggleBranch(item.key); return; }
    const pressed = target.closest(inner);
    if (pressed && where.cell.contains(pressed)) return;
    if (selection !== "none" && (event.ctrlKey || event.metaKey || (event.shiftKey && multi))) { choose(where.row, event.shiftKey); return; }
    // 正在拖选文字，不当作打开。
    if (window.getSelection()?.toString()) return;
    if (props.onRowOpen && props.openOn !== "double") props.onRowOpen(item.row);
    else if (selection === "single") choose(where.row, false);
  };

  const copy = async () => {
    const shown = layout.columns.flatMap((place) => place.column ?? []);
    const chosen = model.rowItems.filter((item) => selected.has(item.key));
    const item = at && items[at.row], column = at && layout.columns[at.column]?.column;
    const text = chosen.length ? toTsv(chosen.map((line) => shown.map((one) => textOf(one, line.row, w.locale, w))))
      : item?.kind === "row" && column ? textOf(column, item.row, w.locale, w) : item?.kind === "group" ? item.label : "";
    if (!text) return;
    model.say(await writeClipboard(text) ? w.copiedCells : w.copyFailed);
  };

  const fit = (column: DataColumn<Row>) => {
    const cells = [...scroller.current?.querySelectorAll<HTMLElement>(`[data-col="${CSS.escape(column.key)}"]`) ?? []].filter((cell) => cell.closest("[data-kind='group']") === null);
    const before = cells.map((cell) => cell.style.width);
    for (const cell of cells) cell.style.width = "max-content";
    const widest = Math.max(0, ...cells.map((cell) => cell.offsetWidth));
    cells.forEach((cell, index) => { cell.style.width = before[index]!; });
    if (widest) model.change({ widths: { ...view.widths, [column.key]: clampWidth(column, widest + 2) } });
  };

  const shift = (column: DataColumn<Row>, step: number) => {
    const from = layout.at.get(column.key) ?? -1, neighbor = layout.columns[from + step];
    if (!neighbor?.column || neighbor.region !== layout.columns[from]?.region) return;
    model.change({ order: moveColumn(columns, view, column.key, neighbor.key, step > 0) });
    model.say(w.moved(column.title, from + step + 1));
  };

  const keyed = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event)) return;
    if (event.target !== event.currentTarget) {
      if (event.key === "Escape") { event.preventDefault(); scroller.current?.focus({ preventScroll: true }); }
      return;
    }
    const mod = event.ctrlKey || event.metaKey;
    const row = at && at.row >= -1 ? at.row : 0, column = at ? at.column : firstColumn;
    const item = items[row], place = layout.columns[column], definition = place?.column;
    const page = Math.max(1, Math.floor(((size?.height ?? 400) - headHeight) / height) - 1);
    const done = () => event.preventDefault();
    const move = (to: number) => {
      done();
      const next = Math.max(-1, Math.min(items.length - 1, to));
      if (event.shiftKey && multi && next >= 0 && row >= 0) {
        if (pivot.current === null || !indexOf.has(pivot.current)) pivot.current = items[row]!.key;
        model.selectRange(indexOf.get(pivot.current)!, next, new Set());
      }
      go(next, column);
    };
    switch (event.key) {
      case "ArrowDown": if (event.altKey && row < 0 && definition) { done(); const cell = document.getElementById(`${uid}-head-${column}`); if (cell) setColumnMenu({ column: definition, anchor: cell }); } else move(row + 1); return;
      case "ArrowUp": move(row - 1); return;
      case "PageDown": move(row + page); return;
      case "PageUp": move(Math.max(0, row - page)); return;
      case "Home": if (mod) move(0); else { done(); go(row, 0); } return;
      case "End": if (mod) move(items.length - 1); else { done(); go(row, layout.columns.length - 1); } return;
      case "ArrowLeft": case "ArrowRight": {
        done();
        const step = event.key === "ArrowLeft" ? -1 : 1;
        if (row < 0 && definition && event.shiftKey) {
          if (mod) { if (definition.movable !== false) shift(definition, step); }
          else if (definition.resizable !== false) model.change({ widths: { ...view.widths, [definition.key]: clampWidth(definition, place!.width + step * 16) } });
          return;
        }
        if (item?.kind === "group" && item.open === (step < 0)) { model.toggleGroup(item.key); return; }
        if (item?.kind === "row" && column === firstColumn) {
          if (item.branch === (step < 0 ? "open" : "closed")) { model.toggleBranch(item.key); return; }
          const parent = step < 0 && item.parent !== undefined ? indexOf.get(item.parent) : undefined;
          if (parent !== undefined) { go(parent, column); return; }
        }
        go(row, column + step);
        return;
      }
      case " ": {
        done();
        if (row < 0) { if (place?.special === "select") model.selectAll(!model.allChosen); else if (definition) model.toggleSort(definition, event.shiftKey); }
        else if (item?.kind === "group") model.toggleGroup(item.key);
        else if (item && selection !== "none") choose(row, event.shiftKey);
        else if (item && detail) model.toggleExpanded(item.key);
        return;
      }
      case "Enter": {
        done();
        if (row < 0) { if (definition) model.toggleSort(definition, event.shiftKey); else if (place?.special === "select") model.selectAll(!model.allChosen); return; }
        if (item?.kind !== "row") { if (item) model.toggleGroup(item.key); return; }
        const cell = document.getElementById(`${uid}-${row}-${column}`);
        if (place?.special === "select") choose(row, false);
        else if (place?.special === "expand") model.toggleExpanded(item.key);
        else if (place?.special === "actions") { if (cell) openMenu(item.row, cell); }
        else if (definition?.interactive) cell?.querySelector<HTMLElement>("a, button, input, select, [tabindex]")?.focus();
        else if (props.onRowOpen) props.onRowOpen(item.row);
        else if (!openEdit(row, column) && detail) model.toggleExpanded(item.key);
        return;
      }
      case "F2": done(); openEdit(row, column); return;
      case "F10": case "ContextMenu": {
        if (event.key === "F10" && !event.shiftKey) return;
        done();
        const cell = document.getElementById(row < 0 ? `${uid}-head-${column}` : `${uid}-${row}-${column}`);
        if (!cell) return;
        if (row < 0) { if (definition) setColumnMenu({ column: definition, anchor: cell }); } else if (item?.kind === "row") openMenu(item.row, cell);
        return;
      }
      case "Escape": if (selected.size && selection !== "none") { done(); event.stopPropagation(); model.setSelected(new Set()); } return;
      case "a": if (mod && multi) { done(); model.selectAll(true); } return;
      case "c": if (mod && !window.getSelection()?.toString()) { done(); void copy(); } return;
    }
  };

  const resized = useLatest((column: DataColumn<Row>, next: number | null, done: boolean) => {
    setStretch(done || next === null ? null : { key: column.key, width: next });
    if (done && next !== null) model.change({ widths: { ...view.widths, [column.key]: clampWidth(column, next) } });
  });

  const hold = (next: typeof drag) => { dragAt.current = next; setDrag(next); };
  const dragged = useLatest((key: string, event: { clientX: number } | null, done?: boolean) => {
    if (!event) {
      const drop = dragAt.current, column = columns.find((one) => one.key === key);
      if (done && column && drop?.target) {
        model.change({ order: moveColumn(columns, view, key, drop.target, Boolean(drop.after)) });
        model.say(column.title);
      }
      hold(null);
      return;
    }
    const region = layout.columns[layout.at.get(key) ?? 0]?.region;
    const cells = [...head.current?.querySelectorAll<HTMLElement>("[data-col]") ?? []].filter((cell) => { const place = layout.columns[layout.at.get(cell.dataset.col!) ?? -1]; return place?.column && place.region === region; });
    const over = cells.find((cell) => { const box = cell.getBoundingClientRect(); return event.clientX >= box.left && event.clientX < box.right; });
    const box = over?.getBoundingClientRect();
    const node = scroller.current, frame = node?.getBoundingClientRect();
    if (node && frame && region === "center") { if (event.clientX > frame.right - layout.right - 36) node.scrollLeft += 14; else if (event.clientX < frame.left + layout.left + 36) node.scrollLeft -= 14; }
    hold(over && box && over.dataset.col !== key ? { key, target: over.dataset.col!, after: event.clientX > box.left + box.width / 2 } : { key });
  });

  const columnEntries = (column: DataColumn<Row>): MenuEntryList => {
    const rule = view.sort.find((one) => one.key === column.key), pin = pinOf(column, view);
    const setSort = (direction: "asc" | "desc") => model.change({ sort: rule?.direction === direction ? view.sort.filter((one) => one !== rule) : [{ key: column.key, direction }, ...view.sort.filter((one) => one !== rule)].slice(0, 3) });
    const setPin = (side: "left" | "right" | "none") => model.change({ pins: { ...view.pins, [column.key]: side } });
    const shown = columns.filter((one) => !view.hidden.includes(one.key)).length;
    return [
      ...(column.sortable !== false ? [
        { id: "asc", label: w.sortAsc, icon: "arrowUp" as const, checked: rule?.direction === "asc", onSelect: () => setSort("asc") },
        { id: "desc", label: w.sortDesc, icon: "arrowDown" as const, checked: rule?.direction === "desc", onSelect: () => setSort("desc") }] : []),
      ...(column.groupable ? [{ type: "separator" as const }, { id: "group", label: view.groupBy === column.key ? w.ungroup : w.groupByThis, icon: "layers" as const, checked: view.groupBy === column.key, onSelect: () => model.change({ groupBy: view.groupBy === column.key ? null : column.key }) }] : []),
      { type: "separator" }, { id: "left", label: pin === "left" ? w.unpin : w.pinLeft, icon: "pin" as const, checked: pin === "left", onSelect: () => setPin(pin === "left" ? "none" : "left") },
      { id: "right", label: pin === "right" ? w.unpin : w.pinRight, icon: "pin" as const, checked: pin === "right", onSelect: () => setPin(pin === "right" ? "none" : "right") },
      ...(column.resizable !== false ? [{ type: "separator" as const }, { id: "fit", label: w.fitColumn, icon: <GlyphDrawing glyph={widthGlyph} size="md" />, checked: false, onSelect: () => fit(column) }] : []),
      ...(column.hideable !== false ? [{ id: "hide", label: w.hideColumn, icon: "eyeOff" as const, checked: false, disabled: shown < 2, onSelect: () => model.change({ hidden: [...view.hidden, column.key] }) }] : []),
    ];
  };

  useImperativeHandle(handle, () => ({
    focus: () => scroller.current?.focus(),
    scrollTo: (key, align = "center") => { const index = indexOf.get(key); if (index !== undefined) { virtual.scrollTo(index, align); setSpot({ row: key, column: layout.columns[firstColumn]?.key ?? "" }); } },
    toCsv: () => toCsv(selected.size ? model.rowItems.filter((item) => selected.has(item.key)).map((item) => item.row) : props.rows.length === model.rowItems.length ? model.rowItems.map((item) => item.row) : props.rows,
      orderedColumns(columns, view.order).filter((column) => !view.hidden.includes(column.key))),
    resetView: () => model.change({ ...emptyView, ...props.defaultView }),
  }));

  const width = Math.max(layout.total, room);
  const blank = items.length === 0;
  const tail = more && !blank ? moreHeight : 0;
  const activeId = !at || at.row < -1 ? undefined : at.row < 0 ? `${uid}-head-${at.column}` : `${uid}-${at.row}-${at.column}`;

  return <>
    <div ref={scroller} className="du-data-scroll" role={props.childRows || view.groupBy ? "treegrid" : "grid"} tabIndex={0} aria-label={props.label} aria-rowcount={more && more.state !== "end" ? -1 : items.length + 1} aria-colcount={layout.columns.length}
      aria-multiselectable={multi || undefined} aria-busy={status === "loading" || status === "refreshing" || undefined} aria-activedescendant={activeId}
      onScroll={scrolled} onKeyDown={(event) => { event.currentTarget.setAttribute("data-keys", ""); keyed(event); }} onPointerDown={(event) => event.currentTarget.removeAttribute("data-keys")}
      onFocus={(event) => { if (event.target === event.currentTarget && (!at || at.row < -1) && !blank && event.currentTarget.matches(":focus-visible")) go(virtual.start, firstColumn); }}>
      <div className="du-data-canvas" style={{ width }}>
        <div ref={head} role="rowgroup" className="du-data-head"><div role="row" aria-rowindex={1} className="du-data-cells" style={{ height: headHeight }}>
          {lineUp(layout, range, (place, index) => <HeaderCell key={place.key} place={place} id={`${uid}-head-${index}`} index={index} active={at?.row === -1 && at.column === index} sort={view.sort} w={w}
            chosen={model.allChosen ? "all" : model.chosen ? "some" : "none"} dragging={drag?.key === place.key} drop={drag?.target === place.key ? (drag.after ? "after" : "before") : undefined}
            onSort={model.toggleSort} onSelectAll={() => { if (multi) model.selectAll(!model.allChosen); }} onMenu={(column, anchor) => setColumnMenu((old) => old?.anchor === anchor ? null : { column, anchor })} onFit={fit} onDrag={dragged}
            onResize={resized} />)}
        </div></div>
        {!blank && <div role="rowgroup" className="du-data-body" data-openable={props.onRowOpen ? "" : undefined} style={{ height: virtual.total + tail }} onClick={clicked}
          onDoubleClick={(event) => {
            const where = locate(event), item = where && items[where.row];
            if (!where || item?.kind !== "row" || (event.target as Element).closest(inner)) return;
            if (!openEdit(where.row, where.column) && props.openOn === "double") props.onRowOpen?.(item.row);
          }}
          onContextMenu={(event) => {
            const where = locate(event), item = where && items[where.row];
            if (!where || item?.kind !== "row" || !rowActions || (event.target as Element).closest("input, textarea")) return;
            event.preventDefault();
            setSpot({ row: item.key, column: layout.columns[where.column]!.key });
            openMenu(item.row, { x: event.clientX, y: event.clientY });
          }}
          onPointerOver={(event) => {
            const text = (event.target as Element).closest<HTMLElement>(".du-data-cell-text");
            if (text && text.scrollWidth > text.clientWidth) text.title = text.textContent ?? ""; else text?.removeAttribute("title");
          }}>
          {virtual.indexes.map((index) => {
            const item = items[index];
            if (!item) return null;
            const line = item.kind === "row", open = line && hasDetail && model.expanded.has(item.key);
            return <TableRow key={item.key} item={item} index={index} last={index === items.length - 1 && !tail} top={virtual.offset(index)} height={height} uid={uid} layout={layout} from={range[0]} until={range[1]} room={room} w={w}
              selected={line && selected.has(item.key)} selectable={line && (props.canSelect?.(item.row) ?? true)} selecting={selection !== "none"} tree={Boolean(props.childRows)} current={currentRow === item.key} open={open}
              tone={line ? props.rowTone?.(item.row) : undefined} activeKey={at?.row === index ? layout.columns[at.column]?.key : undefined} edit={edit?.key === item.key ? edit : undefined} saving={saving.get(item.key)}
              detail={open ? detail?.(item.row) : undefined} measure={open ? virtual.measure(item.key) : undefined} onEdit={onEdit} onEditCancel={cancelEdit} />;
          })}
          {tail > 0 && more && <MoreLine more={more} top={virtual.total} width={room} />}
        </div>}
        {blank && status === "loading" && <TableSkeleton layout={layout} height={height} />}
        {hasSummary && <div role="rowgroup" className="du-data-foot"><div role="row" className="du-data-cells" style={{ height: summaryHeight }}>
          {lineUp(layout, range, (place, index) => <div key={place.key} role="gridcell" className="du-data-cell" data-align={place.column?.align} data-pin={place.region === "center" ? undefined : place.region} data-edge={place.edge || undefined} style={cellStyle(place)}>
            {place.column?.summary ? place.column.summary(props.rows) : index === firstColumn ? <span className="du-data-foot-label">{w.summary}</span> : null}
          </div>)}
        </div></div>}
      </div>
      {blank && status !== "loading" && <TableNotice model={model} width={room} />}
    </div>
    {columnMenu && <MenuAt at={columnMenu.anchor} onClose={() => setColumnMenu(null)} label={w.columnMenu(columnMenu.column.title)} entries={columnEntries(columnMenu.column)} />}
    {rowMenu && <MenuAt at={rowMenu.anchor} onClose={() => setRowMenu(null)} label={w.rowActions} entries={rowActions?.(rowMenu.row) ?? []} align={rowMenu.anchor instanceof Element ? "end" : "start"} />}
    <Say>{model.said}</Say>
  </>;
}
