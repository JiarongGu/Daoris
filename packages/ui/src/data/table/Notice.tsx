import { useEffect } from "react";
import { Button } from "../../foundation/button.tsx";
import { Skeleton } from "../../foundation/loading.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { useLatest } from "../../foundation/hooks.ts";
import type { Virtual } from "../core/virtual.ts";
import { useDataWords } from "../core/words.tsx";
import { DataNotice } from "../state/DataNotice.tsx";
import type { TableLayout } from "./layout.ts";
import type { DataTableProps, TableModel } from "./model.ts";
import { cellStyle, lineUp } from "./Row.tsx";
import type { MoreRows } from "./types.ts";
import "../styles/base.css";
import "../styles/table.css";

export function TableNotice<Row>({ model, width }: { model: TableModel<Row>; width: number }) {
  const { status, error, onRetry, filtered, onClearFilters, empty } = model.props;
  return <div className="du-data-table-notice" style={{ width: width || undefined }}>
    {status === "error" ? <DataNotice kind="error" description={error} onAction={onRetry} />
      : filtered ? <DataNotice kind="filtered" onAction={onClearFilters} />
      : empty ?? <DataNotice kind="empty" />}
  </div>;
}

const lengths = [72, 54, 86, 63, 48, 78, 58];

/** 骨架沿用真正的列宽，数据到了不会跳。 */
export function TableSkeleton<Row>({ layout, height }: { layout: TableLayout<Row>; height: number }) {
  return <div className="du-data-skeleton-rows" aria-hidden="true">
    {Array.from({ length: 8 }, (_, row) => <div key={row} className="du-data-cells" style={{ height, opacity: 1 - row * 0.1 }}>
      {lineUp(layout, layout.center, (place, index) => <span key={place.key} className="du-data-cell" data-align={place.column?.align} data-pin={place.region === "center" ? undefined : place.region} style={cellStyle(place)}>
        <Skeleton width={place.special ? 16 : `${lengths[(row * 3 + index) % lengths.length]}%`} />
      </span>)}
    </div>)}
  </div>;
}

/** 看到倒数第六行就去取后面的。外框还没量过时不算，免得一挂上就多取一次。 */
export function useLoadMore(more: MoreRows | undefined, virtual: Virtual, count: number, status: DataTableProps<unknown>["status"]) {
  const near = virtual.ready && count > 0 && virtual.end >= count - 6;
  const load = useLatest(more?.load);
  useEffect(() => { if (near && more?.state === "idle" && more.auto !== false && status === "ready") load(); }, [near, count, more?.state, more?.auto, status, load]);
}

/** 列表末尾的一行：继续加载、正在加载、没加载出来、到底了。 */
export function MoreLine({ more, top, width }: { more: MoreRows; top?: number; width?: number }) {
  const w = useDataWords();
  return <div className="du-data-more" data-du-stop="" style={{ top, width: width || undefined, position: top === undefined ? "static" : undefined }} role="status">
    {more.state === "loading" ? <><Spinner />{w.loadingMore}</>
      : more.state === "error" ? <><span className="du-data-bad">{w.loadFailed}</span><Button size="xs" variant="outline" icon="refresh" onClick={more.load}>{w.retry}</Button></>
      : more.state === "end" ? w.atEnd
      : <Button size="xs" variant="ghost" onClick={more.load}>{w.loadMore}</Button>}
  </div>;
}
