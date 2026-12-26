import { use, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { startOfDay } from "../../foundation/format.ts";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { addDays, dayKey, formatDate, formatNumber } from "../core/format.ts";
import { shade } from "../core/palette.ts";
import { Say } from "../core/Controls.tsx";
import { useDataWords } from "../core/words.tsx";
import { ChartTable, ChartTip, ChartViewContext, useChartWidth } from "./Frame.tsx";
import "../styles/base.css";
import "../styles/chart.css";

export type HeatValue = number | null | "none";

export interface HeatGridProps extends Pick<RootProps, "className" | "style"> {
  label: string;
  rows: readonly string[];
  columns: readonly string[];
  /** 第几行第几列的值。null 是没有报告，画斜纹；"none" 是没有记录，画空格子；undefined 表示那一格不存在。 */
  value: (row: number, column: number) => HeatValue | undefined;
  format?: (value: number) => string;
  /** 提示和朗读里怎么称呼这一格。 */
  name?: (row: number, column: number) => string;
  /** 分几级颜色。 */
  levels?: number;
  max?: number;
  color?: string;
  /** 每格最大多宽。 */
  cell?: number;
  /** 列标题隔几个写一个，默认自动。 */
  columnLabel?: (column: number) => ReactNode;
  onCellOpen?: (row: number, column: number) => void;
  selected?: { row: number; column: number } | null;
  scale?: boolean;
}

/** 两个维度交叉的深浅，比如星期与钟点。方向键逐格走，读出每格的值。 */
export function HeatGrid({ label, rows, columns, value, format, name, levels = 5, max, color, cell = 34, columnLabel, onCellOpen, selected, scale = true, className, style }: HeatGridProps) {
  const w = useDataWords();
  const view = use(ChartViewContext);
  const grid = useRef<HTMLDivElement>(null);
  const [active, setActive] = useState<{ row: number; column: number; x: number; y: number; width: number } | null>(null);
  const [said, tell] = useState("");
  const most = useMemo(() => {
    if (max !== undefined) return max;
    let found = 0;
    for (let row = 0; row < rows.length; row++) for (let column = 0; column < columns.length; column++) { const amount = value(row, column); if (typeof amount === "number") found = Math.max(found, amount); }
    return found;
  }, [rows, columns, value, max]);
  const say = (amount: HeatValue | undefined) => amount === undefined ? "" : amount === null ? w.unreported : amount === "none" ? w.noRecord : format?.(amount) ?? formatNumber(amount, {}, w.locale);
  const nameOf = (row: number, column: number) => name?.(row, column) ?? `${rows[row]} ${columns[column]}`;
  const levelOf = (amount: number) => amount <= 0 || most <= 0 ? 0 : Math.min(levels, Math.ceil((amount / most) * levels));
  const paint = (level: number) => level === 0 ? "var(--du-muted)" : shade((level - 0.5) / levels, color);
  if (view === "table") return <ChartTable style={style} label={label} data={{ head: ["", ...columns], rows: rows.map((row, at) => [row, ...columns.map((_, column) => say(value(at, column)))]) }} />;

  const focus = (row: number, column: number, announce = false) => {
    const node = grid.current?.querySelector<HTMLElement>(`[data-at="${row}-${column}"]`);
    if (!node || !grid.current) return;
    setActive({ row, column, x: node.offsetLeft + node.offsetWidth / 2, y: node.offsetTop - 4, width: grid.current.clientWidth });
    if (announce) tell(`${nameOf(row, column)}：${say(value(row, column))}`);
  };
  const keyed = (event: KeyboardEvent) => {
    const now = active ?? { row: 0, column: 0 };
    if ((event.key === "Enter" || event.key === " ") && active && onCellOpen) { event.preventDefault(); onCellOpen(active.row, active.column); return; }
    if (event.key === "Escape" && active) { event.preventDefault(); event.stopPropagation(); setActive(null); return; }
    const steps: Record<string, [number, number]> = { ArrowUp: [-1, 0], ArrowDown: [1, 0], ArrowLeft: [0, -1], ArrowRight: [0, 1], Home: [0, -columns.length], End: [0, columns.length] };
    const step = steps[event.key];
    if (!step) return;
    event.preventDefault();
    let row = now.row, column = now.column;
    if (active) {
      row = Math.max(0, Math.min(rows.length - 1, row + step[0])); column = Math.max(0, Math.min(columns.length - 1, column + step[1]));
      while (value(row, column) === undefined && column > 0 && column < columns.length - 1) column += step[1] || -1;
    }
    if (value(row, column) !== undefined) focus(row, column, true);
  };
  const each = Math.max(1, Math.ceil(columns.length / 12));
  return <figure style={style} className={cx("du-data-heat", className)}>
    <div ref={grid} className="du-data-heat-grid" role="group" aria-roledescription={w.chart} aria-label={label} tabIndex={0} data-pressable={onCellOpen ? "" : undefined} onKeyDown={keyed} onBlur={() => setActive(null)} onPointerLeave={() => setActive(null)}
      style={{ gridTemplateColumns: `auto repeat(${columns.length}, minmax(0, ${cell}px))` }}
      onPointerOver={(event) => { const at = (event.target as HTMLElement).dataset.at?.split("-").map(Number); if (at) focus(at[0]!, at[1]!); }}
      onClick={(event) => { const at = (event.target as HTMLElement).dataset.at?.split("-").map(Number); if (at) onCellOpen?.(at[0]!, at[1]!); }}>
      {rows.map((row, at) => <div key={row} className="du-data-heat-line">
        <span className="du-data-heat-row">{row}</span>
        {columns.map((column, across) => {
          const amount = value(at, across);
          return amount === undefined ? <span key={column} /> : <i key={column} data-at={`${at}-${across}`} data-blank={amount === "none" || undefined} data-unread={amount === null || undefined} data-active={(active?.row === at && active.column === across) || undefined} data-selected={(selected?.row === at && selected.column === across) || undefined} style={{ background: typeof amount === "number" ? paint(levelOf(amount)) : undefined }} />;
        })}
      </div>)}
      <div className="du-data-heat-line du-data-heat-foot"><span />{columns.map((column, across) => <span key={column}>{columnLabel ? columnLabel(across) : across % each === 0 ? column : null}</span>)}</div>
      {active && <ChartTip x={active.x} y={active.y - 34} width={active.width} title={nameOf(active.row, active.column)} lines={[{ key: "value", name: "", value: say(value(active.row, active.column)) }]} />}
    </div>
    {scale && <div className="du-data-heat-scale" aria-hidden="true">{w.less}{Array.from({ length: levels + 1 }, (_, level) => <i key={level} style={{ background: paint(level) }} />)}{w.moreOf}</div>}
    <Say>{said}</Say>
  </figure>;
}

export interface CalendarHeatProps extends Pick<HeatGridProps, "label" | "format" | "color" | "levels" | "cell" | "className">, Pick<RootProps, "style"> {
  /** 键是 2026-12-22 这样的日子，按它自己的写法认，不换时区。没有的日子是“没有记录”，null 是那天有事却没有报告，0 是真的零。 */
  values: ReadonlyMap<string, number | null>;
  /** 到哪一天为止，默认今天。 */
  until?: Date | number | string;
  /** 最多几周。放不下时留下最近的，并写明少画了几天。 */
  weeks?: number;
  selected?: string | null;
  onDayOpen?: (day: string) => void;
}

/** 每天一格的活动日历，一列一周，周一在上。 */
export function CalendarHeat({ values, until = Date.now(), weeks: most = 26, cell = 16, selected, onDayOpen, style, ...rest }: CalendarHeatProps) {
  const w = useDataWords();
  const [width, ref] = useChartWidth();
  // 格子窄过 9px 就按不准了。
  const weeks = width ? Math.max(1, Math.min(most, Math.floor((width - 38) / 12))) : most;
  const last = startOfDay(until);
  const monday = addDays(last, -((new Date(last).getDay() + 6) % 7));
  const first = addDays(monday, -7 * (weeks - 1));
  const days = useMemo(() => Array.from({ length: weeks * 7 }, (_, index) => addDays(first, index)), [first, weeks]);
  const at = (row: number, column: number) => days[column * 7 + row]!;
  const monthAt = (column: number) => new Date(at(0, column)).getMonth();
  // 开头那个月只露出一两周时不写它，免得和下个月的名字挤在一起。
  const monthStart = (column: number) => column === 0 ? weeks < 3 || monthAt(0) === monthAt(2) : monthAt(column) !== monthAt(column - 1);
  const names = Array.from({ length: 7 }, (_, index) => new Intl.DateTimeFormat(w.locale, { weekday: "short" }).format(at(index, 0)));
  const start = dayKey(first), hidden = [...values.keys()].filter((day) => day < start).length;
  const chosen = selected ? days.findIndex((day) => dayKey(day) === selected) : -1;
  return <div style={style} ref={ref} className="du-data-calendar-room"><HeatGrid {...rest} rows={names} columns={Array.from({ length: weeks }, (_, index) => dayKey(at(0, index)))} cell={cell} className={cx("du-data-calendar", rest.className)}
    value={(row, column) => at(row, column) > last ? undefined : values.has(dayKey(at(row, column))) ? values.get(dayKey(at(row, column)))! : "none"} selected={chosen < 0 ? null : { row: chosen % 7, column: Math.floor(chosen / 7) }} name={(row, column) => formatDate(at(row, column), "weekday", w.locale)}
    columnLabel={(column) => monthStart(column) ? new Intl.DateTimeFormat(w.locale, { month: "short" }).format(at(0, column)) : null}
    onCellOpen={onDayOpen && ((row, column) => onDayOpen(dayKey(at(row, column))))} />{hidden > 0 && <p className="du-data-calendar-note">{w.earlierDays(hidden)}</p>}</div>;
}
