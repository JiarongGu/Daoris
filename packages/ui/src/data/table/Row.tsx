import { memo, type CSSProperties, type ReactNode } from "react";
import { Spinner } from "../../foundation/spinner.tsx";
import { Icon } from "../../foundation/icon.tsx";
import type { DataWords } from "../core/words.tsx";
import { CellEdit, type EditState } from "./CellEdit.tsx";
import { textOf, type TableItem } from "./items.ts";
import type { PlacedColumn, TableLayout } from "./layout.ts";
import "../styles/base.css";
import { CheckInput } from "../../foundation/check.tsx";
import "../styles/table.css";

export function cellStyle<Row>(place: PlacedColumn<Row>): CSSProperties {
  return { width: place.width, ...(place.region === "left" && { left: place.inset }), ...(place.region === "right" && { right: place.inset }) };
}

/** 左固定区、看得见的中间列、右固定区，中间用两块空白补齐宽度。 */
export function lineUp<Row>(layout: TableLayout<Row>, range: readonly [number, number], draw: (place: PlacedColumn<Row>, index: number) => ReactNode): ReactNode {
  const [first, last] = layout.center, [from, until] = range;
  const spanOf = (a: number, b: number) => { let sum = 0; for (let index = a; index < b; index++) sum += layout.columns[index]!.width; return sum; };
  const cells = (a: number, b: number) => layout.columns.slice(a, b).map((place, index) => draw(place, a + index));
  return <>
    {cells(0, first)}
    {from > first && <span className="du-data-gap" style={{ width: spanOf(first, from) }} />}
    {cells(from, until)}
    {until < last && <span className="du-data-gap" style={{ width: spanOf(until, last) }} />}
    <span className="du-data-fill" />
    {cells(last, layout.columns.length)}
  </>;
}

export interface RowProps<Row> {
  item: TableItem<Row>;
  index: number;
  /** 整张表的最后一行，下面没有别的了。 */
  last: boolean;
  top: number;
  height: number;
  uid: string;
  layout: TableLayout<Row>;
  from: number;
  until: number;
  room: number;
  selected: boolean;
  selectable: boolean;
  selecting: boolean;
  /** 整张表是树，没有下级的行也要留出展开键的位置。 */
  tree: boolean;
  current: boolean;
  expanded: boolean;
  tone?: string;
  activeKey?: string;
  edit?: EditState;
  /** 正在保存的格子，值是刚填的内容。 */
  saving?: ReadonlyMap<string, string>;
  detail?: ReactNode;
  measure?: (node: HTMLElement | null) => (() => void) | void;
  onEdit: (draft: string, then: "stay" | "next" | "back") => void;
  onEditCancel: () => void;
  w: DataWords & { locale: string };
}

function RowView<Row>(props: RowProps<Row>) {
  const { item, index, last, top, height, uid, layout, from, until, room, selected, selectable, selecting, tree, current, expanded, tone, activeKey, edit, saving, detail, measure, w } = props;
  const treeKey = layout.columns.find((place) => place.column)?.key;
  const group = item.kind === "group";

  const content = (place: PlacedColumn<Row>): ReactNode => {
    if (place.special === "select") return group ? null : <CheckInput checked={selected} disabled={!selectable} readOnly tabIndex={-1} aria-label={w.selectRow} />;
    if (place.special === "expand") return group ? null : <button type="button" className="du-data-fold" tabIndex={-1} aria-expanded={expanded} aria-label={w.rowDetail}><Icon name="chevronRight" size="sm" /></button>;
    if (place.special === "actions") return group ? null : <button type="button" className="du-data-row-more" tabIndex={-1} aria-haspopup="menu" aria-label={w.rowActions}><Icon name="more" /></button>;
    const column = place.column!;
    if (group) {
      if (place.key !== treeKey) return column.summary?.(item.rows);
      return <span className="du-data-group-name"><button type="button" className="du-data-fold" tabIndex={-1} aria-expanded={item.open} aria-label={item.open ? w.collapse : w.expand}><Icon name="chevronRight" size="sm" /></button>
        <strong>{item.label}</strong><span className="du-data-count">{item.rows.length}</span></span>;
    }
    if (edit?.column === place.key) return <CellEdit column={column} state={edit} onCommit={props.onEdit} onCancel={props.onEditCancel} />;
    const pending = saving?.get(place.key);
    if (pending !== undefined) return <span className="du-data-saving"><span className="du-data-cell-text">{column.edit?.options?.find((option) => option.value === pending)?.label ?? pending}</span><Spinner size="xs" /></span>;
    const shown = column.render ? column.render(item.row, { active: activeKey === place.key, selected, width: place.width }) : <span className="du-data-cell-text">{textOf(column, item.row, w.locale, w)}</span>;
    if (place.key !== treeKey || !tree) return shown;
    return <span className="du-data-tree" style={{ paddingInlineStart: item.depth * 16 }}>
      {item.branch ? <button type="button" className="du-data-fold" data-branch="" tabIndex={-1} aria-expanded={item.branch === "open"} aria-label={item.branch === "open" ? w.collapse : w.expand}><Icon name="chevronRight" size="sm" /></button> : <span className="du-data-fold-space" />}
      {shown}
    </span>;
  };

  return <div ref={measure} role="row" className="du-data-row" data-index={index} data-last={last || undefined} data-kind={item.kind} data-selected={selected || undefined} data-current={current || undefined} data-tone={tone}
    aria-rowindex={index + 2} aria-selected={selecting && !group ? selected : undefined} aria-level={tree && item.kind === "row" ? item.depth + 1 : undefined}
    aria-expanded={group ? item.open : item.branch ? item.branch === "open" : undefined} style={{ top }}>
    <div className="du-data-cells" role="presentation" style={{ height }}>
      {lineUp(layout, [from, until], (place, at) => <div key={place.key} id={`${uid}-${index}-${at}`} role="gridcell" aria-colindex={at + 1} className="du-data-cell" data-col={place.key}
        data-special={place.special} data-align={place.column?.align} data-pin={place.region === "center" ? undefined : place.region} data-edge={place.edge || undefined}
        data-active={activeKey === place.key || undefined} data-editing={edit?.column === place.key || undefined} data-edit={place.column?.edit && !group ? "" : undefined} style={cellStyle(place)}>
        {content(place)}
      </div>)}
    </div>
    {detail !== undefined && <div className="du-data-detail" style={{ width: room || undefined }} data-du-stop="">{detail}</div>}
  </div>;
}

export const TableRow = memo(RowView) as typeof RowView;
