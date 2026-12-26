import { createContext, use, useCallback, useState, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode, type RefCallback } from "react";
import { cx, isComposing, type Tone, type RootProps } from "../../foundation/utils.ts";
import { Say } from "../core/controls.tsx";
import { toneColor } from "../core/palette.ts";
import { textWidth } from "../core/scale.ts";
import { useDataWords } from "../core/words.tsx";
import { DataNotice } from "../state/DataNotice.tsx";
import "../styles/base.css";
import "../styles/chart.css";

/** 外层可以把里面的图表一起换成表格，读数和朗读都更直接。DataPanel 的切换用的就是它。 */
export const ChartViewContext = createContext<"chart" | "table">("chart");

export interface ChartTableData { head: readonly string[]; rows: readonly (readonly string[])[] }

export interface LegendItem { key: string; name: string; color: string; dashed?: boolean; value?: string }

export interface ChartLegendProps extends RootProps {
  items: readonly LegendItem[];
  hidden?: ReadonlySet<string>;
  onToggle?: (key: string, solo: boolean) => void;
  onHover?: (key: string | null) => void;
}

/** 图例。点一下隐藏或显示，双击或按住 Alt 只看这一条。 */
export function ChartLegend({ items, hidden, onToggle, onHover, className, style, ref }: ChartLegendProps) {
  const w = useDataWords();
  return <div style={style} ref={ref} className={cx("du-data-legend", className)} role="group" aria-label={w.legend}>
    {items.map((item) => {
      const off = hidden?.has(item.key) ?? false;
      const inside = <><i style={{ background: item.dashed ? undefined : item.color, borderColor: item.color }} data-dashed={item.dashed || undefined} /><span>{item.name}</span>{item.value !== undefined && <strong>{item.value}</strong>}</>;
      return onToggle ? <button key={item.key} type="button" aria-pressed={!off} aria-label={off ? w.showSeries(item.name) : w.hideSeries(item.name)}
        onClick={(event) => onToggle(item.key, event.altKey)} onDoubleClick={() => onToggle(item.key, true)}
        onPointerEnter={() => onHover?.(off ? null : item.key)} onPointerLeave={() => onHover?.(null)} onFocus={() => onHover?.(off ? null : item.key)} onBlur={() => onHover?.(null)}>{inside}</button>
        : <span key={item.key} className="du-data-legend-item">{inside}</span>;
    })}
  </div>;
}

/** 单选隐藏与“只看这一条”。全都被藏起来时恢复全部。 */
export function toggleHidden(hidden: ReadonlySet<string>, keys: readonly string[], key: string, solo: boolean): ReadonlySet<string> {
  if (solo) {
    const others = keys.filter((item) => item !== key);
    return others.every((item) => hidden.has(item)) && !hidden.has(key) ? new Set() : new Set(others);
  }
  const next = new Set(hidden);
  if (!next.delete(key)) next.add(key);
  return keys.every((item) => next.has(item)) ? new Set() : next;
}

export interface TipLine { key: string; name: ReactNode; value: ReactNode; color?: string; dashed?: boolean; strong?: boolean; faint?: boolean }

/** 跟着读数点走的一块。靠右时翻到左边，从不挡住正在看的点。 */
export function ChartTip({ x, y = 8, width, title, lines, note }: { x: number; y?: number; width: number; title?: ReactNode; lines?: readonly TipLine[]; note?: ReactNode }) {
  const left = x > width / 2;
  return <div className="du-data-chart-tip" aria-hidden="true" style={{ left: x, top: Math.max(4, y), transform: `translateX(${left ? "calc(-100% - 14px)" : "14px"})` }}>
    {title && <div className="du-data-chart-tip-title">{title}</div>}
    {lines?.map((line) => <div key={line.key} className="du-data-chart-tip-line" data-strong={line.strong || undefined} data-faint={line.faint || undefined}>
      {line.color && <i style={{ background: line.dashed ? undefined : line.color, borderColor: line.color }} data-dashed={line.dashed || undefined} />}<span>{line.name}</span><strong>{line.value}</strong>
    </div>)}
    {note && <div className="du-data-chart-tip-note">{note}</div>}
  </div>;
}

/** 量画布有多宽。换成表格再换回来时元素是新的，所以跟着元素走，而不是只量一次。 */
export function useChartWidth(): readonly [width: number, ref: RefCallback<HTMLElement>] {
  const [width, setWidth] = useState(0);
  const ref = useCallback((node: HTMLElement | null) => {
    if (!node) return;
    const read = () => setWidth(Math.floor(node.clientWidth));
    read();
    const observer = new ResizeObserver(read);
    observer.observe(node);
    return () => observer.disconnect();
  }, []);
  return [width, ref];
}

export interface ChartFrameProps extends Pick<RootProps, "className" | "style"> {
  label: string;
  /** 来自 useChartWidth。宽度为 0 时还没量好，先不画。 */
  plot: readonly [width: number, ref: RefCallback<HTMLElement>];
  height: number;
  blank?: boolean;
  legend?: ReactNode;
  /** 换成表格时的内容。 */
  table: () => ChartTableData;
  /** 键盘走到一个点时读出的话。 */
  said?: string;
  onKeyDown?: (event: KeyboardEvent<HTMLDivElement>) => void;
  onPointerMove?: (event: PointerEvent<HTMLDivElement>, x: number, y: number) => void;
  onPointerDown?: (event: PointerEvent<HTMLDivElement>, x: number, y: number) => void;
  /** 按下又在原处松开。右键、滚动和拖动都不算，所以点开东西用它，不用 onPointerDown。 */
  onPress?: (event: MouseEvent<HTMLDivElement>, x: number, y: number) => void;
  onLeave?: () => void;
  /** 能点开时指针变成手形。 */
  pressable?: boolean;
  overlay?: ReactNode;
  /** svg 里的内容。 */
  children: ReactNode;
}

/** 坐标类图表共用的外框：量宽、键盘停靠、朗读、空状态、换成表格。 */
export function ChartFrame({ label, plot: [width, plotRef], height, blank, legend, table, said, onKeyDown, onPointerMove, onPointerDown, onPress, onLeave, pressable, overlay, children, className, style }: ChartFrameProps) {
  const w = useDataWords();
  const view = use(ChartViewContext);
  const spot = (event: MouseEvent<HTMLDivElement>) => { const box = event.currentTarget.getBoundingClientRect(); return [event.clientX - box.left, event.clientY - box.top] as const; };
  if (view === "table" && !blank) return <ChartTable label={label} data={table()} height={height} className={className} style={style} />;
  return <figure className={cx("du-data-chart", className)} style={style}>
    {legend}
    <div ref={plotRef} className="du-data-plot" style={{ height }} role="group" aria-roledescription={w.chart} aria-label={blank ? `${label}，${w.noData}` : `${label}。${w.chartKeys}`} tabIndex={blank ? undefined : 0}
      data-pressable={pressable || undefined}
      onKeyDown={(event) => { if (!isComposing(event) && event.target === event.currentTarget) onKeyDown?.(event); }}
      onPointerMove={(event) => onPointerMove?.(event, ...spot(event))} onPointerDown={(event) => { if (event.target instanceof Element && event.target.closest("button")) return; onPointerDown?.(event, ...spot(event)); }}
      onClick={onPress && ((event) => { if (event.target instanceof Element && event.target.closest("button")) return; onPress(event, ...spot(event)); })}
      onPointerLeave={onLeave} onBlur={onLeave}>
      {blank ? <DataNotice kind="empty" small description="" title={w.noData} /> : width > 0 && <svg width={width} height={height} aria-hidden="true">{children}</svg>}
      {!blank && width > 0 && overlay}
    </div>
    <Say>{said}</Say>
  </figure>;
}

export interface ChartTableProps extends RootProps { label: string; data: ChartTableData; height?: number }

export function ChartTable({ label, data, height, className, style, ref }: ChartTableProps) {
  return <div ref={ref} className={cx("du-data-chart-table", className)} style={{ maxHeight: height && Math.max(220, height + 40), ...style }} tabIndex={0} role="region" aria-label={label}>
    <table><caption className="du-foundation-hidden">{label}</caption>
      <thead><tr>{data.head.map((text, index) => <th key={index} scope="col">{text}</th>)}</tr></thead>
      <tbody>{data.rows.map((row, index) => <tr key={index}>{row.map((text, at) => at ? <td key={at}>{text}</td> : <th key={at} scope="row">{text}</th>)}</tr>)}</tbody>
    </table>
  </div>;
}

/** 左右、Home、End 在一串点里走。没有当前点时从最后一个（最新的）开始。 */
export function stepIndex(key: string, now: number | null, count: number): number | null {
  if (!count) return null;
  switch (key) {
    case "ArrowRight": case "ArrowDown": return now === null ? count - 1 : Math.min(count - 1, now + 1);
    case "ArrowLeft": case "ArrowUp": return now === null ? count - 1 : Math.max(0, now - 1);
    case "Home": return 0;
    case "End": return count - 1;
    default: return null;
  }
}

/** 没有报告的格子和柱子用的底纹。零画成一道底线，没有读数画成斜纹，两样不会看混。 */
export function HatchPattern({ id }: { id: string }) {
  return <pattern id={id} width="5" height="5" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><line x1="0" y1="0" x2="0" y2="5" stroke="var(--du-line-strong)" strokeWidth="2" /></pattern>;
}

export interface KnownSum { /** 报告过的加起来。一个都没报告时没有合计。 */ value: number | null; /** 有没有报告的，合计只是下限。 */ partial: boolean }

export function sumKnown(values: readonly (number | null | undefined)[]): KnownSum {
  const known = values.filter((value): value is number => value !== null && value !== undefined && Number.isFinite(value));
  return { value: known.length ? known.reduce((sum, value) => sum + value, 0) : null, partial: known.length > 0 && known.length < values.length };
}

/** 一条参照线和它的名字。名字自带底色，压在柱子和线上也读得清。 */
export function LimitLine({ x1, x2, y1, y2, x, y, end, label, tone = "warning" }: { x1: number; x2: number; y1: number; y2: number; x: number; y: number; end?: boolean; label: string; tone?: Tone | undefined }) {
  const wide = textWidth(label, 11) + 8;
  return <g className="du-data-limit" style={{ color: toneColor(tone) }}>
    <line x1={x1} x2={x2} y1={y1} y2={y2} />
    <rect x={end ? x - wide + 4 : x - 4} y={y - 11} width={wide} height={15} rx={3} />
    <text x={x} y={y} textAnchor={end ? "end" : "start"}>{label}</text>
  </g>;
}
