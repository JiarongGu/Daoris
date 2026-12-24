import type { DataColumn, DataTableView, Density, PinSide } from "./types.ts";

export const rowHeights: Record<Density, number> = { compact: 30, cozy: 38, roomy: 50 };
export const headHeight = 36;

export const emptyView: DataTableView = { sort: [], order: [], hidden: [], widths: {}, pins: {}, groupBy: null, density: "cozy" };

/** 表格自己加的列：勾选、展开、行操作。 */
export type Special = "select" | "expand" | "actions";
const specialWidth: Record<Special, number> = { select: 40, expand: 34, actions: 44 };

export interface PlacedColumn<Row> {
  key: string;
  special?: Special;
  column?: DataColumn<Row>;
  width: number;
  /** 从左数的位置，固定列以外的滚动都按它算。 */
  start: number;
  region: PinSide | "center";
  /** 固定列离自己那一侧的距离。 */
  inset: number;
  /** 固定区靠近中间的那一列，滚动时在这里落影子。 */
  edge: boolean;
}

export interface TableLayout<Row> {
  columns: PlacedColumn<Row>[];
  at: Map<string, number>;
  total: number;
  left: number;
  right: number;
  /** 中间区首末列的下标，末尾不含。 */
  center: [from: number, until: number];
}

export function orderedColumns<Row>(columns: readonly DataColumn<Row>[], order: readonly string[]): DataColumn<Row>[] {
  const known = new Map(columns.map((column) => [column.key, column]));
  const first = order.flatMap((key) => known.get(key) ?? []);
  const placed = new Set(first);
  // 视图里没提到的列插回它声明时的前一列之后。
  const result = [...first];
  columns.forEach((column, index) => {
    if (placed.has(column)) return;
    const before = columns[index - 1];
    const at = before ? result.indexOf(before) : -1;
    result.splice(at + 1, 0, column);
  });
  return result;
}

export const pinOf = <Row,>(column: DataColumn<Row>, view: DataTableView): PinSide | undefined => {
  const own = view.pins[column.key];
  return own === "none" ? undefined : own ?? column.pin;
};

export const clampWidth = <Row,>(column: DataColumn<Row>, width: number): number =>
  Math.round(Math.min(column.maxWidth ?? 960, Math.max(column.minWidth ?? 64, width)));

export function layoutColumns<Row>(columns: readonly DataColumn<Row>[], view: DataTableView, room: number, specials: readonly Special[]): TableLayout<Row> {
  const visible = orderedColumns(columns, view.order).filter((column) => !view.hidden.includes(column.key));
  const width = new Map(visible.map((column) => [column, clampWidth(column, view.widths[column.key] ?? column.width ?? 150)]));
  const extra = specials.reduce((sum, name) => sum + specialWidth[name], 0);

  const spare = room - extra - [...width.values()].reduce((sum, value) => sum + value, 0);
  const growers = visible.filter((column) => column.grow && view.widths[column.key] === undefined);
  if (spare > 0 && growers.length) {
    const shares = growers.reduce((sum, column) => sum + (column.grow ?? 0), 0);
    let left = Math.floor(spare);
    growers.forEach((column, index) => {
      const more = index === growers.length - 1 ? left : Math.floor(spare * (column.grow ?? 0) / shares);
      left -= more;
      width.set(column, width.get(column)! + more);
    });
  }

  // 固定的列占掉大半个表面时中间就没法看了，这时只留第一列；连它也太宽就全部放开。
  const pinned = visible.filter((column) => pinOf(column, view));
  const sumOf = (list: readonly DataColumn<Row>[]) => list.reduce((sum, column) => sum + width.get(column)!, 0);
  const allowed = room <= 0 || sumOf(pinned) + extra <= room * 0.62 ? pinned
    : pinned.filter((column) => pinOf(column, view) === "left").slice(0, 1).filter((column) => width.get(column)! + extra <= room * 0.62);
  const side = (column: DataColumn<Row>) => allowed.includes(column) ? pinOf(column, view) : undefined;

  const special = (name: Special): Pick<PlacedColumn<Row>, "key" | "special" | "width"> => ({ key: `:${name}`, special: name, width: specialWidth[name] });
  const plain = (column: DataColumn<Row>): Pick<PlacedColumn<Row>, "key" | "column" | "width"> => ({ key: column.key, column, width: width.get(column)! });
  const lefts = [...specials.filter((name) => name !== "actions").map(special), ...visible.filter((column) => side(column) === "left").map(plain)];
  const centers = visible.filter((column) => !side(column)).map(plain);
  const rights = [...visible.filter((column) => side(column) === "right").map(plain), ...specials.filter((name) => name === "actions").map(special)];

  let start = 0;
  const placed: PlacedColumn<Row>[] = [];
  const put = (list: readonly Pick<PlacedColumn<Row>, "key" | "special" | "column" | "width">[], region: PinSide | "center") => {
    const from = start;
    list.forEach((item, index) => {
      placed.push({ ...item, start, region, inset: region === "left" ? start - from : 0, edge: region === "left" ? index === list.length - 1 : region === "right" && index === 0 });
      start += item.width;
    });
    return start - from;
  };
  const left = put(lefts, "left");
  put(centers, "center");
  const right = put(rights, "right");
  for (const item of placed) if (item.region === "right") item.inset = start - item.start - item.width;
  return { columns: placed, at: new Map(placed.map((item, index) => [item.key, index])), total: start, left, right, center: [lefts.length, lefts.length + centers.length] };
}

/** 横向滚动时只画看得见的中间列。 */
export function visibleColumns<Row>(layout: TableLayout<Row>, scrollLeft: number, room: number): [from: number, until: number] {
  const [first, last] = layout.center;
  if (room <= 0) return [first, last];
  const near = scrollLeft + layout.left - 120, far = scrollLeft + room - layout.right + 120;
  let from = first, until = last;
  while (from < last && layout.columns[from]!.start + layout.columns[from]!.width < near) from++;
  while (until > from && layout.columns[until - 1]!.start > far) until--;
  return [from, until];
}

/** 把一列挪到另一列的前面或后面，只在同一个固定区里挪。 */
export function moveColumn<Row>(columns: readonly DataColumn<Row>[], view: DataTableView, key: string, target: string, after: boolean): string[] {
  const order = orderedColumns(columns, view.order).map((column) => column.key).filter((item) => item !== key);
  const at = order.indexOf(target);
  if (at < 0) return orderedColumns(columns, view.order).map((column) => column.key);
  order.splice(after ? at + 1 : at, 0, key);
  return order;
}
