import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, useState, type ReactNode, type Ref } from "react";
import { useControlled } from "../../foundation/hooks.ts";
import type { Tone } from "../../foundation/utils.ts";
import { useDataWords } from "../core/words.tsx";
import { buildItems, valueOf, type RowItem, type TableItem } from "./items.ts";
import { emptyView } from "./layout.ts";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import type { DataColumn, DataTableHandle, DataTableView, MoreRows } from "./types.ts";

export interface DataTableProps<Row> extends Pick<RootProps, "className" | "style"> {
  /** 这张表是什么，读给朗读软件，也作导出文件名。 */
  label: string;
  /** 放在模块里或用 useMemo 保持同一引用，换引用会重新排序和排版。 */
  columns: readonly DataColumn<Row>[];
  rows: readonly Row[];
  rowKey: (row: Row) => string;
  /** 最高多高，超出在里面滚；"fill" 占满外层。 */
  height?: number | "fill";
  ref?: Ref<DataTableHandle>;

  view?: Partial<DataTableView>;
  defaultView?: Partial<DataTableView>;
  onViewChange?: (view: DataTableView) => void;
  /** 排序由外面（如服务器）做，这里只显示方向和报告变化。 */
  manualSort?: boolean;

  selection?: "none" | "single" | "multi";
  selected?: ReadonlySet<string>;
  defaultSelected?: ReadonlySet<string>;
  onSelectedChange?: (selected: ReadonlySet<string>) => void;
  canSelect?: (row: Row) => boolean;

  onRowOpen?: (row: Row) => void;
  openOn?: "click" | "double";
  /** 正在旁边打开着的那一行。 */
  currentRow?: string | null;
  rowActions?: (row: Row) => MenuEntryList;
  rowTone?: (row: Row) => Tone | undefined;

  /** 行下面展开的详情，高度不限。 */
  detail?: (row: Row) => ReactNode;
  openDetails?: ReadonlySet<string>;
  defaultOpenDetails?: ReadonlySet<string>;
  onOpenDetailsChange?: (expanded: ReadonlySet<string>) => void;

  /** 有下级的行显示成树。 */
  childRows?: (row: Row) => readonly Row[] | undefined;
  open?: ReadonlySet<string>;
  defaultOpen?: ReadonlySet<string>;
  onOpenChange?: (open: ReadonlySet<string>) => void;

  /** 返回 Promise 时格子显示正在保存；失败会带着原来输入的内容回到编辑。 */
  onCellEdit?: (row: Row, key: string, value: string | number | null) => void | Promise<void>;

  status?: "ready" | "loading" | "refreshing" | "error";
  error?: ReactNode;
  onRetry?: () => void;
  /** 为空是因为筛选，而不是本来就没有。 */
  filtered?: boolean;
  onClearFilters?: () => void;
  empty?: ReactNode;
  more?: MoreRows;

  /** 窄的时候横向滚动，还是换成一张张卡片。 */
  narrow?: "scroll" | "cards";
  narrowAt?: number;
}

const nothing: ReadonlySet<string> = new Set();

export function useTableModel<Row>(props: DataTableProps<Row>) {
  const { columns, rows, rowKey, childRows, canSelect, selection = "none" } = props;
  const w = useDataWords();
  const [partial, setPartial] = useControlled<Partial<DataTableView>>(props.view, props.defaultView ?? emptyView, props.onViewChange as ((view: Partial<DataTableView>) => void) | undefined);
  const view = useMemo<DataTableView>(() => ({ ...emptyView, ...partial }), [partial]);
  const [selected, setSelected] = useControlled(props.selected, props.defaultSelected ?? nothing, props.onSelectedChange);
  const [expanded, setExpanded] = useControlled(props.openDetails, props.defaultOpenDetails ?? nothing, props.onOpenDetailsChange);
  const [openBranches, setOpenBranches] = useControlled(props.open, props.defaultOpen ?? nothing, props.onOpenChange);
  const [closedGroups, setClosedGroups] = useState(nothing);
  const [said, say] = useState("");

  const sort = props.manualSort ? emptyView.sort : view.sort;
  // rowKey 与 childRows 是取值函数，常写成内联，不当作变化的理由。
  const items = useMemo(() => buildItems({ rows, rowKey, columns, sort, groupBy: view.groupBy, closedGroups, openBranches, children: childRows, locale: w.locale, words: w }),
    [rows, columns, sort, view.groupBy, closedGroups, openBranches, w]);
  const indexOf = useMemo(() => new Map(items.map((item, index) => [item.key, index])), [items]);
  const rowItems = useMemo(() => items.filter((item): item is RowItem<Row> => item.kind === "row"), [items]);
  const selectable = useMemo(() => selection === "none" ? [] : rowItems.filter((item) => canSelect?.(item.row) ?? true).map((item) => item.key), [rowItems, selection, canSelect]);
  const chosen = useMemo(() => selectable.reduce((count, key) => count + Number(selected.has(key)), 0), [selectable, selected]);

  const change = (patch: Partial<DataTableView>) => setPartial({ ...view, ...patch });
  const flip = (set: ReadonlySet<string>, key: string) => { const next = new Set(set); if (!next.delete(key)) next.add(key); return next; };

  return {
    props, w, view, change, items, indexOf, rowItems, selection, selected, setSelected, selectable, chosen, expanded, openBranches, said, say,
    allChosen: chosen > 0 && chosen === selectable.length,
    toggleExpanded: (key: string) => setExpanded(flip(expanded, key)),
    toggleBranch: (key: string) => setOpenBranches(flip(openBranches, key)),
    toggleGroup: (key: string) => setClosedGroups(flip(closedGroups, key)),
    toggleSort(column: DataColumn<Row>, add: boolean) {
      if (column.sortable === false) return;
      const first = column.firstSort ?? "asc";
      const now = view.sort.find((rule) => rule.key === column.key);
      const next = !now ? first : now.direction === first ? (first === "asc" ? "desc" : "asc") : null;
      const others = add ? view.sort.filter((rule) => rule.key !== column.key) : [];
      const at = add && now ? view.sort.indexOf(now) : others.length;
      change({ sort: next ? [...others.slice(0, at), { key: column.key, direction: next }, ...others.slice(at)] : others });
      say(`${column.title}${next ? (next === "asc" ? w.sortedAsc : w.sortedDesc) : w.sortClear}`);
    },
    toggleSelected(key: string) {
      if (!selectable.includes(key)) return;
      setSelected(selection === "single" ? new Set(selected.has(key) ? [] : [key]) : flip(selected, key));
    },
    /** 从一行选到另一行，两端都算。 */
    selectRange(from: number, to: number, base: ReadonlySet<string> = selected) {
      const able = new Set(selectable);
      const next = new Set(base);
      for (let index = Math.min(from, to); index <= Math.max(from, to); index++) {
        const key = items[index]?.key;
        if (key !== undefined && able.has(key)) next.add(key);
      }
      setSelected(next);
    },
    selectAll(on: boolean) {
      const next = new Set(selected);
      for (const key of selectable) if (on) next.add(key); else next.delete(key);
      setSelected(next);
    },
    editable: (column: DataColumn<Row> | undefined, item: TableItem<Row> | undefined) =>
      Boolean(props.onCellEdit && column?.edit && item?.kind === "row" && (column.edit.allow?.(item.row) ?? true)),
    startValue(column: DataColumn<Row>, row: Row) {
      const value = valueOf(column, row);
      return column.edit?.start?.(row) ?? (value === null || value === undefined ? "" : String(value));
    },
  };
}

export type TableModel<Row> = ReturnType<typeof useTableModel<Row>>;
