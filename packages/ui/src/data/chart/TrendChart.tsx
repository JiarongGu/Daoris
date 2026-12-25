import { useId, useMemo, useState, type KeyboardEvent, type PointerEvent } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { startOfDay, toTime } from "../../foundation/format.ts";
import { useControlled } from "../../foundation/hooks.ts";
import type { Tone } from "../../foundation/utils.ts";
import { followPointer } from "../core/drag.ts";
import { formatDate, formatNumber } from "../core/format.ts";
import { colorOf, toneColor, type DataColor } from "../core/palette.ts";
import { areaPath, clipText, linear, linePath, niceAxis, runs, textWidth, timeTicks, type Curve, type Point } from "../core/scale.ts";
import { useDataWords } from "../core/words.tsx";
import { ChartFrame, ChartLegend, ChartTip, LimitLine, stepIndex, sumKnown, toggleHidden, useChartWidth } from "./frame.tsx";
import "../styles/base.css";
import "../styles/chart.css";

export interface TrendSeries {
  key: string;
  name: string;
  /** 和 x 一一对应。null 是没有报告，线在那里断开，不补成零。 */
  values: readonly (number | null)[];
  color?: DataColor;
  dashed?: boolean;
  /** 参照线，如上一期：淡一些，不填充，也不参与堆叠。 */
  faint?: boolean;
}

export interface TrendLimit { value: number; label: string; tone?: Tone }
export interface TrendMark { at: number; label: string; tone?: Tone }
export type IndexRange = readonly [from: number, to: number];

export interface TrendChartProps {
  label: string;
  /** 日期或毫秒按真实间隔排，文字按等距排。 */
  x: readonly (Date | number | string)[];
  series: readonly TrendSeries[];
  kind?: "line" | "area" | "stack";
  curve?: Curve;
  height?: number;
  format?: (value: number) => string;
  /** 坐标轴上的短写法，默认同 format。 */
  formatAxis?: (value: number) => string;
  formatX?: (value: Date | number | string, index: number) => string;
  /** 纵轴从零开始。面积和堆叠总是从零开始。 */
  zero?: boolean;
  /** 纵轴至少到这么高。占比给 1，走势就不会被放大成满幅。 */
  max?: number;
  /** 相邻两点隔得比这更久（毫秒）就断开，不把没有读数的那段连成一条线。 */
  gap?: number;
  limits?: readonly TrendLimit[];
  /** 发生过什么：在第几个点上立一根细线。 */
  marks?: readonly TrendMark[];
  legend?: boolean;
  defaultHidden?: ReadonlySet<string>;
  /** 提示里加一行合计。堆叠图默认有。 */
  total?: boolean;
  onPointOpen?: (index: number) => void;
  /** 给了就能横向拖出一段。 */
  onRangeChange?: (range: IndexRange | null) => void;
  range?: IndexRange | null;
  /** 几张图共用一个读数位置时由外面管。 */
  active?: number | null;
  onActiveChange?: (index: number | null) => void;
}

const top = 14, bottom = 26, rightPad = 14;

/** 随时间的变化：折线、面积、堆叠面积。 */
export function TrendChart({ label, x, series, kind = "line", curve = "smooth", height = 240, format, formatAxis, formatX, zero, max, gap, limits = [], marks = [], legend = series.length > 1, defaultHidden, total = kind === "stack",
  onPointOpen, onRangeChange, range = null, active: givenActive, onActiveChange }: TrendChartProps) {
  const w = useDataWords();
  const id = useId();
  const [hidden, setHidden] = useState<ReadonlySet<string>>(defaultHidden ?? new Set());
  const [hover, setHover] = useState<string | null>(null);
  const [active, setActive] = useControlled<number | null>(givenActive, null, onActiveChange);
  const [said, say] = useState("");
  const [sweep, setSweep] = useState<IndexRange | null>(null);
  const plot = useChartWidth(), width = plot[0];

  const time = typeof x[0] !== "string";
  const at = useMemo(() => x.map((value, index) => time ? toTime(value) : index), [x, time]);
  const colors = useMemo(() => new Map(series.map((item, index) => [item.key, item.faint && item.color === undefined ? "var(--du-faint)" : colorOf(item.color, index)])), [series]);
  const shown = series.filter((item) => !hidden.has(item.key));
  const stacked = kind === "stack" ? shown.filter((item) => !item.faint) : [];

  const { axis, floors, ceilings } = useMemo(() => {
    const floorOf = new Map<string, number[]>(), ceilingOf = new Map<string, number[]>();
    let running = x.map(() => 0);
    for (const item of stacked) {
      floorOf.set(item.key, running);
      running = running.map((sum, index) => sum + (item.values[index] ?? 0));
      ceilingOf.set(item.key, running);
    }
    let low = Infinity, high = -Infinity;
    const see = (value: number | null | undefined) => { if (value !== null && value !== undefined && Number.isFinite(value)) { low = Math.min(low, value); high = Math.max(high, value); } };
    for (const item of shown) (ceilingOf.get(item.key) ?? item.values).forEach(see);
    for (const limit of limits) see(limit.value);
    if (zero ?? kind !== "line") see(0);
    see(max);
    return { axis: niceAxis(low, high, Math.max(2, Math.round((height - top - bottom) / 52))), floors: floorOf, ceilings: ceilingOf };
    // shown 与 stacked 都由下面这几项决定。
  }, [series, hidden, kind, zero, max, limits, height, x]);

  const say1 = (value: number | null | undefined) => value === null || value === undefined ? w.unreported : format?.(value) ?? formatNumber(value, {}, w.locale);
  const sayAxis = formatAxis ?? format ?? ((value: number) => formatNumber(value, { compact: true }, w.locale));
  const sayX = (index: number) => { const value = x[index]!; return formatX?.(value, index) ?? (time ? formatDate(at[index]!, at.length === 1 ? (startOfDay(at[0]!) === at[0] ? "weekday" : "minute") : step >= 86_400_000 ? "weekday" : step < 60_000 ? "second" : "minute", w.locale) : String(value)); };

  const left = Math.ceil(Math.max(...axis.ticks.map((tick) => textWidth(sayAxis(tick), 11)))) + 10;
  const span: [number, number] = at.length > 1 ? [at[0]!, at[at.length - 1]!] : [(at[0] ?? 0) - 1, (at[0] ?? 0) + 1];
  const step = at.length > 1 ? (span[1] - span[0]) / (at.length - 1) : 86_400_000;
  const xs = linear(span, [left, Math.max(left + 1, width - rightPad)]);
  const ys = linear(axis.domain, [height - bottom, top]);
  const nearest = (pixel: number) => {
    let best = 0;
    for (let index = 1; index < at.length; index++) if (Math.abs(xs.to(at[index]!) - pixel) < Math.abs(xs.to(at[best]!) - pixel)) best = index;
    return best;
  };
  const describe = (index: number) => `${sayX(index)}：${shown.map((item) => `${item.name} ${say1(item.values[index])}`).join("，")}`;
  const settle = (next: IndexRange | null) => onRangeChange?.(next && next[0] !== next[1] ? [Math.min(...next), Math.max(...next)] : null);

  const keyed = (event: KeyboardEvent) => {
    if (event.key === "Enter" && active !== null && onPointOpen) { event.preventDefault(); onPointOpen(active); return; }
    if (event.key === "Escape") { if (active !== null || range) { event.preventDefault(); event.stopPropagation(); setActive(null); if (range) settle(null); } return; }
    const next = stepIndex(event.key, active, x.length);
    if (next === null) return;
    event.preventDefault();
    if (event.shiftKey && onRangeChange && active !== null) { const pivot = range ? (range[0] === active ? range[1] : range[0]) : active; settle([pivot, next]); }
    setActive(next);
    say(describe(next));
  };

  const pressed = (event: PointerEvent<HTMLDivElement>, px: number) => {
    if (event.button !== 0 || px < left - 8) return;
    const start = nearest(px), target = event.currentTarget, edge = event.clientX - px;
    let swept: IndexRange | null = null;
    followPointer(event, {
      slack: 5,
      onMove: (next) => { if (onRangeChange) setSweep(swept = [start, nearest(next.clientX - edge)]); },
      onEnd: ({ dragged, canceled, event: last }) => {
        setSweep(null);
        if (canceled) return;
        if (swept) settle(swept);
        else if (!dragged && target.contains(last.target as Node)) onPointOpen?.(start);
      },
    });
  };

  const ticks = (room: number): { x: number; text: string }[] => {
    if (time && at.length > 1) {
      const { ticks: list, step: apart } = timeTicks(span[0], span[1], Math.max(2, Math.floor(room / 92)));
      return list.map((tick) => ({ x: xs.to(tick), text: apart >= 28 * 86_400_000 ? formatDate(tick, "month", w.locale) : apart >= 86_400_000 || new Date(tick).getHours() + new Date(tick).getMinutes() === 0 ? formatDate(tick, "day", w.locale) : formatDate(tick, apart < 60_000 ? "second" : "time", w.locale) }));
    }
    const texts = x.map((value, index) => formatX?.(value, index) ?? (time ? formatDate(at[index]!, startOfDay(at[index]!) === at[index] ? "day" : "minute", w.locale) : String(value)));
    const every = Math.max(1, Math.ceil((Math.max(...texts.map((text) => textWidth(text, 11))) + 18) / Math.max(1, room / Math.max(1, x.length))));
    return texts.flatMap((text, index) => index % every ? [] : [{ x: xs.to(at[index]!), text }]);
  };

  const view = sweep ?? range;
  const points = (item: TrendSeries, from: number, to: number, source?: readonly number[]): Point[] => {
    const list: Point[] = [];
    for (let index = from; index <= to; index++) list.push([xs.to(at[index]!), ys.to(source?.[index] ?? item.values[index] ?? 0)]);
    return list;
  };
  const sum = active === null ? undefined : sumKnown(shown.filter((item) => !item.faint).map((item) => item.values[active]));
  /** 连得起来的几段：中间没有缺读数，也没有隔得太久。 */
  const joined = (values: readonly (number | null)[]) => runs(values).flatMap(([from, to]): [number, number][] => {
    if (gap === undefined || !time) return [[from, to]];
    const cut: [number, number][] = [];
    for (let index = from, start = from; index <= to; index++) if (index === to || at[index + 1]! - at[index]! > gap) { cut.push([start, index]); start = index + 1; }
    return cut;
  });

  return <ChartFrame label={label} plot={plot} height={height} blank={!x.length || !series.some((item) => item.values.some((value) => value !== null))} said={said} pressable={Boolean(onPointOpen)} onKeyDown={keyed}
    onPointerMove={(_, px) => { const next = nearest(px); if (next !== active) setActive(next); }} onPointerDown={pressed} onLeave={() => setActive(null)}
    legend={legend && <ChartLegend items={series.map((item) => ({ key: item.key, name: item.name, color: colors.get(item.key)!, dashed: item.dashed }))} hidden={hidden} onHover={setHover}
      onToggle={(key, solo) => setHidden(toggleHidden(hidden, series.map((item) => item.key), key, solo))} />}
    table={() => ({ head: [w.period, ...shown.map((item) => item.name)], rows: x.map((_, index) => [sayX(index), ...shown.map((item) => say1(item.values[index]))]) })}
    overlay={<>
      {active !== null && active < x.length && !sweep && <ChartTip x={xs.to(at[active]!)} width={width} title={sayX(active)} note={marks.filter((mark) => mark.at === active).map((mark) => mark.label).join("，") || undefined} lines={[
        ...[...shown].reverse().filter(() => kind === "stack"), ...(kind === "stack" ? [] : shown)].map((item) => ({ key: item.key, name: item.name, value: say1(item.values[active]), color: colors.get(item.key)!, dashed: item.dashed, faint: item.faint || (hover !== null && hover !== item.key) }))
        .concat(total && shown.length > 1 ? [{ key: ":total", name: w.total, value: sum?.partial ? w.atLeast(say1(sum.value)) : say1(sum?.value), color: "", dashed: undefined, faint: false }] : [])} />}
      {range && !sweep && <span className="du-data-range-clear" style={{ left: xs.to(at[Math.min(range[1], at.length - 1)]!) }}><IconButton size="xs" icon="close" label={w.clearRange} onClick={() => settle(null)} /></span>}
    </>}>
    <defs>{shown.map((item, index) => <linearGradient key={item.key} id={`${id}-${index}`} x1="0" x2="0" y1="0" y2="1"><stop offset="0%" stopColor={colors.get(item.key)} stopOpacity={kind === "stack" ? 0.42 : 0.2} /><stop offset="100%" stopColor={colors.get(item.key)} stopOpacity={kind === "stack" ? 0.26 : 0.01} /></linearGradient>)}</defs>
    <g className="du-data-axis">
      {axis.ticks.map((tick) => <g key={tick}><line x1={left} x2={width - rightPad} y1={ys.to(tick)} y2={ys.to(tick)} data-zero={tick === 0 || undefined} /><text x={left - 8} y={ys.to(tick)} dy="0.34em" textAnchor="end">{sayAxis(tick)}</text></g>)}
      {ticks(width - left - rightPad).map((tick) => { const half = textWidth(tick.text, 11) / 2; return <text key={tick.x} x={Math.min(width - half - 1, Math.max(half, tick.x))} y={height - 7} textAnchor="middle">{tick.text}</text>; })}
    </g>
    {view && <rect className="du-data-swept" x={xs.to(at[Math.min(...view)]!)} width={Math.max(1, xs.to(at[Math.min(at.length - 1, Math.max(...view))]!) - xs.to(at[Math.min(...view)]!))} y={top} height={height - top - bottom} />}
    <g className="du-data-draw">
      {/* 堆叠时先画上面的：某一层是零就和下面那层的边重合，露出来的应当是真有数的那条。 */}
      {(kind === "stack" ? [...shown].reverse() : shown).map((item) => {
        const index = shown.indexOf(item);
        const color = colors.get(item.key)!, dim = hover !== null && hover !== item.key;
        const ceiling = ceilings.get(item.key), floor = floors.get(item.key);
        const parts = ceiling ? [[0, x.length - 1] as [number, number]] : joined(item.values);
        return <g key={item.key} opacity={dim ? 0.22 : 1} className="du-data-line" data-faint={item.faint || undefined}>
          {parts.map(([from, to]) => {
            const line = points(item, from, to, ceiling);
            const under = floor ? points(item, from, to, floor) : line.map(([px]) => [px, ys.to(Math.max(0, axis.domain[0]))] as const);
            return <g key={from}>
              {!item.faint && kind !== "line" && line.length > 1 && <path d={areaPath(line, under, curve)} fill={`url(#${id}-${index})`} />}
              {line.length > 1 ? <path d={linePath(line, curve)} fill="none" stroke={color} strokeWidth={item.faint ? 1.4 : 2} strokeDasharray={item.dashed ? "4 4" : undefined} strokeLinejoin="round" strokeLinecap="round" /> : <circle cx={line[0]![0]} cy={line[0]![1]} r="2.5" fill={color} />}
            </g>;
          })}
        </g>;
      })}
    </g>
    {limits.map((limit) => <LimitLine key={limit.label} x1={left} x2={width - rightPad} y1={ys.to(limit.value)} y2={ys.to(limit.value)} x={width - rightPad - 4} y={ys.to(limit.value) - 7} end label={limit.label} tone={limit.tone} />)}
    {marks.map((mark) => { const px = xs.to(at[mark.at] ?? span[0]), right = px > width * 0.72; return <g key={mark.at + mark.label} className="du-data-mark" style={{ color: toneColor(mark.tone) }}><line x1={px} x2={px} y1={top} y2={height - bottom} /><circle cx={px} cy={top} r="3" /><text x={px + (right ? -7 : 7)} y={top + 4} textAnchor={right ? "end" : "start"}>{clipText(mark.label, 130, 11)}</text></g>; })}
    {active !== null && active < x.length && <g className="du-data-cross">
      <line x1={xs.to(at[active]!)} x2={xs.to(at[active]!)} y1={top} y2={height - bottom} />
      {shown.map((item) => { const value = ceilings.get(item.key)?.[active] ?? item.values[active]; return value === null || value === undefined ? null : <circle key={item.key} cx={xs.to(at[active]!)} cy={ys.to(value)} r={item.faint ? 3 : 4} fill={colors.get(item.key)} />; })}
    </g>}
  </ChartFrame>;
}
