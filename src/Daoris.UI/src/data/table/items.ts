import { formatDate, formatNumber } from "../core/format.ts";
import type { CellValue, DataColumn, SortRule } from "./types.ts";

export interface RowItem<Row> {
  kind: "row";
  key: string;
  row: Row;
  depth: number;
  /** 第几条，从 1 起，分组行不算。 */
  position: number;
  branch?: "open" | "closed";
  parent?: string;
}

export interface GroupItem<Row> {
  kind: "group";
  key: string;
  label: string;
  value: CellValue;
  rows: readonly Row[];
  open: boolean;
}

export type TableItem<Row> = RowItem<Row> | GroupItem<Row>;

export function valueOf<Row>(column: DataColumn<Row>, row: Row): CellValue {
  return column.value ? column.value(row) : (row as Record<string, CellValue>)[column.key];
}

export function textOf<Row>(column: DataColumn<Row>, row: Row, locale: string, words: { yes: string; no: string }): string {
  const value = valueOf(column, row);
  if (column.format) return column.format(value, row);
  if (value === null || value === undefined) return "";
  if (typeof value === "number") return formatNumber(value, {}, locale);
  if (typeof value === "boolean") return value ? words.yes : words.no;
  return value instanceof Date ? formatDate(value, "minute", locale) : value;
}

const collators = new Map<string, Intl.Collator>();
function collatorFor(locale: string): Intl.Collator {
  let known = collators.get(locale);
  if (!known) collators.set(locale, known = new Intl.Collator(locale, { numeric: true, sensitivity: "base" }));
  return known;
}

const isBlank = (value: CellValue) => value === null || value === undefined || value === "" || (typeof value === "number" && Number.isNaN(value));

/** 每个规则先把整列换成可以直接比大小的数。文字按拼音排好名次，重复的值只比一次，十万行也不卡。 */
function ranks<Row>(rows: readonly Row[], column: DataColumn<Row>, locale: string): Float64Array {
  const values = rows.map((row) => valueOf(column, row));
  const out = new Float64Array(rows.length);
  const texts = new Set<string>();
  for (const value of values) if (typeof value === "string" && value) texts.add(value);
  const place = new Map([...texts].sort(collatorFor(locale).compare).map((text, index) => [text, index]));
  values.forEach((value, index) => {
    out[index] = isBlank(value) ? NaN : typeof value === "string" ? place.get(value)! : value instanceof Date ? value.getTime() : Number(value);
  });
  return out;
}

/** 空值不论升降都在最后；同值保持原来的先后。 */
export function sortRows<Row>(rows: readonly Row[], rules: readonly SortRule[], columns: readonly DataColumn<Row>[], locale: string): readonly Row[] {
  const known = new Map(columns.map((column) => [column.key, column]));
  const steps = rules.flatMap((rule) => {
    const column = known.get(rule.key);
    if (!column) return [];
    const sign = rule.direction === "asc" ? 1 : -1;
    if (column.compare) return [(a: number, b: number) => column.compare!(rows[a]!, rows[b]!) * sign];
    const rank = ranks(rows, column, locale);
    return [(a: number, b: number) => {
      const x = rank[a]!, y = rank[b]!;
      const noX = Number.isNaN(x), noY = Number.isNaN(y);
      return noX || noY ? Number(noX) - Number(noY) : (x - y) * sign;
    }];
  });
  if (!steps.length) return rows;
  const order = rows.map((_, index) => index);
  order.sort((a, b) => {
    for (const step of steps) { const result = step(a, b); if (result) return result; }
    return a - b;
  });
  return order.map((index) => rows[index]!);
}

export interface BuildInput<Row> {
  rows: readonly Row[];
  rowKey: (row: Row) => string;
  columns: readonly DataColumn<Row>[];
  sort: readonly SortRule[];
  groupBy: string | null;
  closedGroups: ReadonlySet<string>;
  children?: (row: Row) => readonly Row[] | undefined;
  openBranches: ReadonlySet<string>;
  locale: string;
  words: { yes: string; no: string; notSet: string };
}

/** 排序、分组、展开树，合成一列从上到下的行。 */
export function buildItems<Row>({ rows, rowKey, columns, sort, groupBy, closedGroups, children, openBranches, locale, words }: BuildInput<Row>): TableItem<Row>[] {
  const items: TableItem<Row>[] = [];
  let position = 0;
  const add = (list: readonly Row[], depth: number, parent?: string) => {
    for (const row of list) {
      const key = rowKey(row);
      const inner = children?.(row);
      const branch = inner?.length ? openBranches.has(key) ? "open" as const : "closed" as const : undefined;
      items.push({ kind: "row", key, row, depth, position: ++position, ...(branch && { branch }), ...(parent !== undefined && { parent }) });
      if (branch === "open") add(sortRows(inner!, sort, columns, locale), depth + 1, key);
    }
  };
  const sorted = sortRows(rows, sort, columns, locale);
  const column = groupBy ? columns.find((item) => item.key === groupBy) : undefined;
  if (!column) { add(sorted, 0); return items; }

  const groups = new Map<string, Row[]>();
  for (const row of sorted) {
    const label = textOf(column, row, locale, words);
    const known = groups.get(label);
    if (known) known.push(row); else groups.set(label, [row]);
  }
  // 按分组列自己的值排组；正按这一列降序时组也降序。
  const heads = [...groups.values()].map((list) => list[0]!);
  const direction = sort.find((rule) => rule.key === column.key)?.direction ?? "asc";
  for (const head of sortRows(heads, [{ key: column.key, direction }], columns, locale)) {
    const label = textOf(column, head, locale, words);
    const list = groups.get(label)!;
    const key = `group:${column.key}:${label}`;
    const open = !closedGroups.has(key);
    items.push({ kind: "group", key, label: label || words.notSet, value: valueOf(column, head), rows: list, open });
    if (open) add(list, 0);
  }
  return items;
}
