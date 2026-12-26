import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, useState, type KeyboardEvent } from "react";
import { formatNumber } from "../core/format.ts";
import { colorOf, type DataColor } from "../core/palette.ts";
import { clipText, linear, niceAxis, textWidth } from "../core/scale.ts";
import { useDataWords } from "../core/words.tsx";
import { ChartFrame, ChartLegend, ChartTip, stepIndex, toggleHidden, useChartWidth } from "./frame.tsx";
import "../styles/base.css";
import "../styles/chart.css";

export interface ScatterPoint { key: string; name: string; x: number; y: number; /** 决定圆的面积。 */ size?: number; group?: string }
export interface ScatterGroup { key: string; name: string; color?: DataColor }
export interface ScatterAxis { title: string; format?: (value: number) => string; zero?: boolean }

export interface ScatterChartProps extends Pick<RootProps, "className" | "style"> {
  label: string;
  points: readonly ScatterPoint[];
  xAxis: ScatterAxis;
  yAxis: ScatterAxis;
  sizeName?: string;
  formatSize?: (value: number) => string;
  groups?: readonly ScatterGroup[];
  height?: number;
  selected?: string | null;
  onPointOpen?: (key: string) => void;
}

const top = 26, bottom = 40, right = 16;

/** 两个数量的关系。指针附近最近的点自动读数，不必对准。 */
export function ScatterChart({ label, points, xAxis, yAxis, sizeName, formatSize, groups = [], height = 300, selected, onPointOpen, className, style }: ScatterChartProps) {
  const w = useDataWords();
  const plot = useChartWidth(), width = plot[0];
  const [hidden, setHidden] = useState<ReadonlySet<string>>(new Set());
  const [hover, setHover] = useState<string | null>(null);
  const [active, setActive] = useState<string | null>(null);
  const [said, say] = useState("");
  const shown = useMemo(() => points.filter((point) => !hidden.has(point.group ?? "")).sort((a, b) => a.x - b.x), [points, hidden]);
  const colors = new Map(groups.map((group, index) => [group.key, colorOf(group.color, index)]));
  const axes = useMemo(() => {
    const reach = (read: (point: ScatterPoint) => number, zero?: boolean, count = 5) => {
      const list = points.map(read);
      return niceAxis(Math.min(...list, ...(zero ? [0] : [])), Math.max(...list, ...(zero ? [0] : [])), count);
    };
    return { x: reach((point) => point.x, xAxis.zero, 6), y: reach((point) => point.y, yAxis.zero, Math.max(2, Math.round(height / 60))), size: Math.max(0, ...points.map((point) => point.size ?? 0)) };
  }, [points, xAxis.zero, yAxis.zero, height]);
  const sayX = (value: number) => xAxis.format?.(value) ?? formatNumber(value, { compact: true }, w.locale), sayY = (value: number) => yAxis.format?.(value) ?? formatNumber(value, { compact: true }, w.locale);
  const saySize = (value: number) => formatSize?.(value) ?? formatNumber(value, {}, w.locale);
  const left = Math.max(...axes.y.ticks.map((tick) => textWidth(sayY(tick), 11))) + 12;
  const xs = linear(axes.x.domain, [left + 6, Math.max(left + 7, width - right)]), ys = linear(axes.y.domain, [height - bottom, top]);
  const radius = (point: ScatterPoint) => point.size === undefined || !axes.size ? 4.5 : 3.5 + Math.sqrt(point.size / axes.size) * 14;
  const nearest = (px: number, py: number) => {
    let best: ScatterPoint | null = null, reach = 40;
    for (const point of shown) { const gap = Math.hypot(xs.to(point.x) - px, ys.to(point.y) - py) - radius(point); if (gap < reach) { best = point; reach = gap; } }
    return best;
  };
  const keyed = (event: KeyboardEvent) => {
    const now = shown.findIndex((point) => point.key === active);
    if (event.key === "Enter" && active && onPointOpen) { event.preventDefault(); onPointOpen(active); return; }
    if (event.key === "Escape" && active) { event.preventDefault(); event.stopPropagation(); setActive(null); return; }
    const next = stepIndex(event.key, now < 0 ? null : now, shown.length), point = next === null ? undefined : shown[next];
    if (!point) return;
    event.preventDefault();
    setActive(point.key);
    say(`${point.name}：${xAxis.title} ${sayX(point.x)}，${yAxis.title} ${sayY(point.y)}`);
  };
  const current = shown.find((point) => point.key === active);
  return <ChartFrame style={style} className={className} label={label} plot={plot} height={height} blank={!points.length} said={said} onKeyDown={keyed} onLeave={() => setActive(null)} pressable={Boolean(onPointOpen && current)}
    onPointerMove={(_, px, py) => setActive(nearest(px, py)?.key ?? null)} onPointerDown={(event, px, py) => { const point = nearest(px, py); if (event.button === 0 && point) onPointOpen?.(point.key); }}
    legend={groups.length > 1 && <ChartLegend items={groups.map((group) => ({ key: group.key, name: group.name, color: colors.get(group.key)! }))} hidden={hidden} onHover={setHover} onToggle={(key, solo) => setHidden(toggleHidden(hidden, groups.map((group) => group.key), key, solo))} />}
    table={() => ({ head: [w.category, xAxis.title, yAxis.title, ...(sizeName ? [sizeName] : [])], rows: shown.map((point) => [point.name, sayX(point.x), sayY(point.y), ...(sizeName ? [saySize(point.size ?? 0)] : [])]) })}
    overlay={current && <ChartTip x={xs.to(current.x)} y={ys.to(current.y) - 30} width={width} title={current.name} lines={[{ key: "x", name: xAxis.title, value: sayX(current.x) }, { key: "y", name: yAxis.title, value: sayY(current.y) }, ...(sizeName && current.size !== undefined ? [{ key: "size", name: sizeName, value: saySize(current.size) }] : [])]} />}>
    <g className="du-data-axis">
      {axes.y.ticks.map((tick) => <g key={tick}><line x1={left} x2={width - right} y1={ys.to(tick)} y2={ys.to(tick)} /><text x={left - 8} y={ys.to(tick)} dy="0.34em" textAnchor="end">{sayY(tick)}</text></g>)}
      {axes.x.ticks.map((tick) => <text key={tick} x={xs.to(tick)} y={height - 22} textAnchor="middle">{sayX(tick)}</text>)}
      <text className="du-data-axis-title" x={left} y={11}>{clipText(yAxis.title, 200, 11)}</text>
      <text className="du-data-axis-title" x={width - right} y={height - 5} textAnchor="end">{clipText(xAxis.title, 200, 11)}</text>
    </g>
    {current && <g className="du-data-cross"><line x1={xs.to(current.x)} x2={xs.to(current.x)} y1={ys.to(current.y)} y2={height - bottom} /><line x1={left} x2={xs.to(current.x)} y1={ys.to(current.y)} y2={ys.to(current.y)} /></g>}
    <g className="du-data-points">{[...shown].sort((a, b) => radius(b) - radius(a)).map((point) => {
      const color = colors.get(point.group ?? "") ?? "var(--du-accent)", on = point.key === active || point.key === selected;
      return <circle key={point.key} cx={xs.to(point.x)} cy={ys.to(point.y)} r={radius(point)} fill={color} stroke={color} fillOpacity={on ? 0.75 : 0.34} strokeWidth={on ? 2 : 1} opacity={hover !== null && hover !== point.group ? 0.16 : 1} />;
    })}</g>
  </ChartFrame>;
}
