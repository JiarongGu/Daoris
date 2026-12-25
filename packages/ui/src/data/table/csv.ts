import type { CellValue, DataColumn } from "./types.ts";
import { valueOf } from "./items.ts";

function plain(value: CellValue): string {
  if (value === null || value === undefined) return "";
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? "" : value.toISOString();
  // 文字以这些字符开头时表格软件会当成公式执行，前面加一个撇号让它只是文字。
  return typeof value === "string" && /^[=+\-@\t\r]/u.test(value) ? `'${value}` : String(value);
}

const quote = (text: string) => /[",\r\n]/u.test(text) ? `"${text.replaceAll('"', '""')}"` : text;

/** 用原始值，不用显示的写法，拿到别处还能计算。 */
export function toCsv<Row>(rows: readonly Row[], columns: readonly DataColumn<Row>[]): string {
  return [columns.map((column) => quote(column.title)), ...rows.map((row) => columns.map((column) => quote(plain(valueOf(column, row)))))]
    .map((line) => line.join(",")).join("\r\n");
}

/** 贴进表格软件用的制表符分隔文字。 */
export function toTsv(lines: readonly (readonly string[])[]): string {
  return lines.map((line) => line.map((text) => text.replace(/[\t\r\n]+/gu, " ")).join("\t")).join("\n");
}

/** 开头的标记让表格软件认出这是中文。 */
export function downloadCsv(name: string, csv: string): void {
  const link = document.createElement("a");
  const url = URL.createObjectURL(new Blob(["\uFEFF", csv], { type: "text/csv;charset=utf-8" }));
  link.href = url;
  link.download = name.endsWith(".csv") ? name : `${name}.csv`;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
