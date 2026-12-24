import type { ReactNode } from "react";
import { type IconSource } from "../../foundation/icon.tsx";
import type { Tone } from "../../foundation/utils.ts";

export type CellValue = string | number | boolean | Date | null | undefined;
export type Density = "compact" | "cozy" | "roomy";
export type SortDirection = "asc" | "desc";
export type PinSide = "left" | "right";

export interface SortRule { key: string; direction: SortDirection }

/** 表格的视图：能存成 JSON，下次原样恢复，也能存成多个具名视图。 */
export interface DataTableView {
  /** 先后就是优先级。 */
  sort: SortRule[];
  /** 列的次序。没写到的列按声明次序排在后面，新增列不会丢。 */
  order: string[];
  hidden: string[];
  widths: Record<string, number>;
  /** "none" 表示取消列自己声明的固定。 */
  pins: Record<string, PinSide | "none">;
  groupBy: string | null;
  density: Density;
}

export interface CellContext { active: boolean; selected: boolean; width: number }

export interface CellEditor<Row> {
  kind: "text" | "number" | "choice";
  options?: readonly { value: string; label: string }[];
  /** 编辑框里先放什么，默认取列的值。 */
  start?: (row: Row) => string;
  /** 返回一句话说明为什么不行，返回空表示可以。 */
  check?: (draft: string, row: Row) => string | null | undefined;
  allow?: (row: Row) => boolean;
}

export interface DataColumn<Row> {
  key: string;
  title: string;
  /** 表头里额外的说明，停在标题上时出现。 */
  hint?: string;
  /** 排序、分组、复制、导出都取这个值。不给就读 row[key]。 */
  value?: (row: Row) => CellValue;
  /** 值写成什么字。不给 render 时显示它，复制与分组标题也用它。 */
  format?: (value: CellValue, row: Row) => string;
  render?: (row: Row, context: CellContext) => ReactNode;
  width?: number;
  minWidth?: number;
  maxWidth?: number;
  /** 分剩余宽度的份数。手动调过宽度的列不再参与。 */
  grow?: number;
  align?: "start" | "center" | "end";
  pin?: PinSide;
  sortable?: boolean;
  compare?: (a: Row, b: Row) => number;
  /** 第一次点表头时的方向，数字和时间常常想先看大的。 */
  firstSort?: SortDirection;
  resizable?: boolean;
  hideable?: boolean;
  movable?: boolean;
  groupable?: boolean;
  /** 底部合计行和分组行里显示什么。 */
  summary?: (rows: readonly Row[]) => ReactNode;
  edit?: CellEditor<Row>;
  /** 格子里有链接或按钮：回车先进到格子里面，Escape 回来。 */
  interactive?: boolean;
  /** 窄屏卡片里的位置。title 只有一列；hide 不显示。 */
  card?: "title" | "lead" | "detail" | "hide";
}

export interface RowAction {
  key: string;
  label: string;
  icon?: IconSource;
  hint?: ReactNode;
  danger?: boolean;
  disabled?: boolean;
  apart?: boolean;
  onSelect: () => void;
}

export interface MoreRows {
  state: "idle" | "loading" | "error" | "end";
  load: () => void;
  /** 滚到接近底部时自动加载，默认是。 */
  auto?: boolean;
}

export interface DataTableHandle {
  focus: () => void;
  scrollTo: (key: string, align?: "nearest" | "start" | "center" | "end") => void;
  /** 选中的行；没有选中时是当前筛选和次序下的全部行。 */
  toCsv: () => string;
  resetView: () => void;
}

export type RowTone<Row> = (row: Row) => Tone | undefined;
