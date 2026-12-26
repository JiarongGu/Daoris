import { cx } from "../../foundation/utils.ts";
import { useRef } from "react";
import { Button } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { useDelayed, useElementSize } from "../../foundation/hooks.ts";
import { Say } from "../core/Controls.tsx";
import { TableCards } from "./Cards.tsx";
import { TableGrid } from "./Grid.tsx";
import { useTableModel, type DataTableProps } from "./model.ts";
import "../styles/base.css";
import "../styles/table.css";

export type { DataTableProps } from "./model.ts";

/**
 * 数据表格。只画看得见的行和列，十万行照样顺滑。
 * 排序、分组、树、固定列、改列宽、挪列、勾选、展开、就地编辑、行操作都在里面，全部能只用键盘完成。
 */
export function DataTable<Row>(props: DataTableProps<Row>) {
  const model = useTableModel(props);
  const { w } = model;
  const { status = "ready", height = 480, narrow = "scroll", narrowAt = 560 } = props;
  const root = useRef<HTMLDivElement>(null);
  const size = useElementSize(root);
  const cards = narrow === "cards" && size !== undefined && size.width < narrowAt;
  const has = model.items.length > 0;
  const busy = useDelayed(status === "refreshing" || (status === "loading" && has));
  return <div ref={root} className={cx("du-data-table", props.className)} data-rows={model.view.rowHeight} data-fill={height === "fill" || undefined} style={{ ...(height === "fill" ? undefined : { maxHeight: height }), ...props.style }}>
    {busy && <><span className="du-data-progress" aria-hidden="true" /><Say>{w.refreshing}</Say></>}
    {status === "error" && has && <div className="du-data-strip" role="alert"><Icon name="alert" size="md" /><span>{props.error ?? w.failed}</span>{props.onRetry && <Button size="xs" variant="outline" onClick={props.onRetry}>{w.retry}</Button>}</div>}
    {cards ? <TableCards model={model} handle={props.ref} /> : <TableGrid model={model} handle={props.ref} />}
  </div>;
}
