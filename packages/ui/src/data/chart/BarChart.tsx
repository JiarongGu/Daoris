import type { RootProps } from "../../foundation/utils.ts";
import { useId, useMemo, useState, type KeyboardEvent } from "react";
import { formatShare } from "../../foundation/format.ts";
import { formatNumber, formatPercent } from "../core/format.ts";
import { colorOf, type DataColor } from "../core/palette.ts";
import { band, barPath, clipText, linear, niceAxis, textWidth } from "../core/scale.ts";
import { useDataWords } from "../core/words.tsx";
import { ChartFrame, ChartLegend, ChartTip, HatchPattern, LimitLine, stepIndex, sumKnown, toggleHidden, useChartWidth } from "./Frame.tsx";
import type { TrendLimit } from "./TrendChart.tsx";
import "../styles/base.css";
import "../styles/chart.css";

/** null 是没有报告，画成斜纹；0 是真的零，画成一道底线。 */
export interface BarSeries { key: string; name: string; values: readonly (number | null)[]; color?: DataColor }
export interface BarCategory {
  key: string;
  label: string;
  /** 坐标轴上的短写法，默认同 label。 */
  tick?: string;
  /** 这一类里有没报告的部分，数值只是下限。写明缺了什么，会出现在提示和朗读里。 */
  partial?: string;
}

export interface BarChartProps extends Pick<RootProps, "className" | "style"> {
  label: string;
  categories: readonly (string | BarCategory)[];
  series: readonly BarSeries[];
  /** 并排、叠起来、按占比叠满。 */
  mode?: "group" | "stack" | "share";
  orientation?: "vertical" | "horizontal";
  /** 横向时默认按类别数算高度。 */
  height?: number;
  format?: (value: number) => string;
  formatAxis?: (value: number) => string;
  legend?: boolean;
  /** 把数值写在柱子末端。 */
  values?: boolean;
  limits?: readonly TrendLimit[];
  /** 选中的类别突出显示，其余变淡。用于联动筛选。 */
  selected?: readonly string[];
  onBarOpen?: (category: string, series: string | null) => void;
}

interface Bar { category: number; series: BarSeries; from: number; to: number; slot: number; slots: number; end: boolean; value: number }

/** 类别之间的比较：竖柱或横条，分组、堆叠、占比，允许负值。 */
export function BarChart({ label, categories, series, mode = "group", orientation = "vertical", height: givenHeight, format, formatAxis, legend = series.length > 1, values, limits = [], selected = [], onBarOpen, className, style }: BarChartProps) {
  const w = useDataWords();
  const plot = useChartWidth(), width = plot[0];
  const [hidden, setHidden] = useState<ReadonlySet<string>>(new Set());
  const [hover, setHover] = useState<string | null>(null);
  const [active, setActive] = useState<number | null>(null);
  const [said, say] = useState("");
  const flat = orientation === "horizontal";
  const hatch = `${useId()}-hatch`;
  const names = useMemo(() => categories.map((item): BarCategory => typeof item === "string" ? { key: item, label: item } : item), [categories]);
  const height = givenHeight ?? (flat ? names.length * 34 + 30 : 240);
  const colors = new Map(series.map((item, index) => [item.key, colorOf(item.color ?? (series.length === 1 ? "var(--du-accent)" : undefined), index)]));
  const shown = series.filter((item) => !hidden.has(item.key));

  const { bars, axis } = useMemo(() => {
    const list: Bar[] = [];
    let low = 0, high = 0;
    names.forEach((_, category) => {
      const whole = mode === "share" ? shown.reduce((sum, item) => sum + Math.abs(item.values[category] ?? 0), 0) || 1 : 1;
      let up = 0, down = 0;
      const own: Bar[] = [];
      shown.forEach((item, slot) => {
        const raw = item.values[category];
        if (raw === null || raw === undefined) return;
        const value = raw / whole;
        const from = mode === "group" ? 0 : value < 0 ? down : up, to = from + value;
        if (mode !== "group") { if (value < 0) down = to; else up = to; }
        own.push({ category, series: item, from, to, slot: mode === "group" ? slot : 0, slots: mode === "group" ? shown.length : 1, end: mode === "group", value: raw });
        low = Math.min(low, to); high = Math.max(high, to);
      });
      if (mode !== "group") for (const negative of [true, false]) { const last = own.filter((bar) => (bar.value < 0) === negative && bar.value !== 0).at(-1); if (last) last.end = true; }
      list.push(...own);
    });
    for (const limit of limits) { low = Math.min(low, limit.value); high = Math.max(high, limit.value); }
    const count = flat ? 4 : Math.max(2, Math.round((height - 40) / 52));
    return { bars: list, axis: mode === "share" ? { domain: [0, 1] as [number, number], ticks: [0, 0.25, 0.5, 0.75, 1] } : niceAxis(values && !flat ? low * 1.06 : low, values && !flat ? high * 1.06 : high, count) };
  }, [names, series, hidden, mode, limits, height, flat, values]);

  const tell = (value: number | null | undefined) => value === null || value === undefined ? w.unreported : format?.(value) ?? formatNumber(value, {}, w.locale);
  const sayAxis = mode === "share" ? (value: number) => formatPercent(value, { digits: 0 }, w.locale) : formatAxis ?? format ?? ((value: number) => formatNumber(value, { compact: true }, w.locale));
  const totals = names.map((name, index) => {
    const { value, partial } = sumKnown(shown.map((item) => item.values[index]));
    return { value, partial: value !== null && (partial || name.partial !== undefined) };
  });
  const tellTotal = (index: number) => { const { value, partial } = totals[index]!; return partial ? w.atLeast(tell(value)) : tell(value); };
  /** 缺了什么。几段叠成的一柱里有一段没报告，也算说不全。 */
  const missing = (index: number) => names[index]!.partial ?? (mode !== "group" && totals[index]!.partial ? w.partlyRead : undefined);
  const tickOf = (name: BarCategory) => name.tick ?? name.label;

  const nameRoom = Math.min(width * 0.36, Math.max(0, ...names.map((name) => textWidth(tickOf(name), 12))) + 14);
  const left = flat ? nameRoom : Math.max(...axis.ticks.map((tick) => textWidth(sayAxis(tick), 11))) + 10;
  const endRoom = flat && values ? Math.max(0, ...bars.map((bar) => textWidth(mode === "group" ? tell(bar.value) : tellTotal(bar.category), 11))) + 12 : 14;
  const top = flat ? 2 : 14, bottom = 26;
  const bands = band(names.length, flat ? [top, height - bottom] : [left, Math.max(left + 1, width - 14)], names.length > 40 ? 0.18 : 0.34);
  const scale = linear(axis.domain, flat ? [left, Math.max(left + 1, width - endRoom)] : [height - bottom, top]);
  // 很宽的画布上柱子不无限变胖。
  const thick = Math.min(bands.width, flat ? 24 : shown.length > 1 && mode === "group" ? shown.length * 26 : 44);
  const inset = (bands.width - thick) / 2;
  const chosen = new Set(selected);
  const describe = (index: number) => [`${names[index]!.label}：${shown.map((item) => `${item.name} ${tell(item.values[index])}`).join("，")}`, mode !== "group" && shown.length > 1 && `${w.total} ${tellTotal(index)}`, missing(index)].filter(Boolean).join("，");

  const keyed = (event: KeyboardEvent) => {
    if ((event.key === "Enter" || event.key === " ") && active !== null && onBarOpen) { event.preventDefault(); onBarOpen(names[active]!.key, null); return; }
    if (event.key === "Escape" && active !== null) { event.preventDefault(); event.stopPropagation(); setActive(null); return; }
    const next = stepIndex(event.key, active, names.length);
    if (next === null) return;
    event.preventDefault();
    setActive(next);
    say(describe(next));
  };
  const labelRoom = Math.max(0, ...names.map((name) => textWidth(tickOf(name), 11))) + 6;
  const every = flat ? 1 : Math.max(1, Math.ceil(Math.min(labelRoom, 96) / Math.max(1, bands.step)));
  const line = (value: number) => flat ? { x1: scale.to(value), x2: scale.to(value), y1: top, y2: height - bottom } : { x1: left, x2: width - 14, y1: scale.to(value), y2: scale.to(value) };

  return <ChartFrame style={style} className={className} label={label} plot={plot} height={height} blank={!names.length || !series.length} said={said} pressable={Boolean(onBarOpen)} onKeyDown={keyed} onLeave={() => setActive(null)}
    onPointerMove={(_, px, py) => setActive(bands.indexAt(flat ? py : px))}
    onPress={onBarOpen && ((event, px, py) => { const index = bands.indexAt(flat ? py : px); const name = names[index]; if (name) onBarOpen(name.key, (event.target as Element).getAttribute("data-series")); })}
    legend={legend && <ChartLegend items={series.map((item) => ({ key: item.key, name: item.name, color: colors.get(item.key)! }))} hidden={hidden} onHover={setHover} onToggle={(key, solo) => setHidden(toggleHidden(hidden, series.map((item) => item.key), key, solo))} />}
    table={() => ({ head: [w.category, ...shown.map((item) => item.name), ...(mode !== "group" && shown.length > 1 ? [w.total] : [])], rows: names.map((name, index) => [name.label, ...shown.map((item) => tell(item.values[index])), ...(mode !== "group" && shown.length > 1 ? [tellTotal(index)] : [])]) })}
    overlay={active !== null && names[active] && (shown.length > 1 || !values) && <ChartTip x={flat ? Math.min(width - 40, scale.to(Math.max(0, ...bars.filter((bar) => bar.category === active).map((bar) => bar.to)))) : bands.at(active) + bands.width / 2} y={flat ? bands.at(active) - 6 : 8} width={width} title={names[active].label} note={missing(active)}
      lines={[...shown.map((item) => ({ key: item.key, name: item.name, value: mode === "share" && typeof item.values[active] === "number" && !totals[active]!.partial ? `${tell(item.values[active])} · ${formatShare(item.values[active] / (totals[active]!.value || 1), w.locale)}` : tell(item.values[active]), color: colors.get(item.key)!, faint: hover !== null && hover !== item.key })),
        ...(mode !== "group" && shown.length > 1 ? [{ key: ":total", name: w.total, value: tellTotal(active) }] : [])]} />}>
    <g className="du-data-axis">
      {axis.ticks.map((tick) => <g key={tick}><line {...line(tick)} data-zero={tick === 0 || undefined} />
        <text x={flat ? scale.to(tick) : left - 8} y={flat ? height - 8 : scale.to(tick)} dy={flat ? undefined : "0.34em"} textAnchor={flat ? "middle" : "end"}>{sayAxis(tick)}</text></g>)}
      {names.map((name, index) => (names.length - 1 - index) % every ? null : flat
        ? <text key={name.key} className="du-data-axis-name" x={left - 10} y={bands.at(index) + bands.width / 2} dy="0.34em" textAnchor="end" data-strong={chosen.has(name.key) || active === index || undefined}>{clipText(tickOf(name), nameRoom - 14, 12)}</text>
        : <text key={name.key} x={bands.at(index) + bands.width / 2} y={height - 7} textAnchor="middle" data-strong={chosen.has(name.key) || active === index || undefined}>{clipText(tickOf(name), bands.step * every - 4, 11)}</text>)}
    </g>
    {active !== null && <rect className="du-data-band" rx="6" {...(flat ? { x: 0, y: top + active * bands.step, width, height: bands.step } : { x: left + active * bands.step, y: top - 6, width: bands.step, height: height - top - bottom + 6 })} />}
    <defs><HatchPattern id={hatch} /></defs>
    <g className="du-data-draw" data-flat={flat || undefined}>
      {/* 没报告的地方画一小块斜纹，零画一道底线，都贴着零轴，占着自己的位置。 */}
      {names.flatMap((name, index) => {
        const base = scale.to(0), stub = (key: string, slot: number, slots: number, long: number, fill: string) => {
          const size = thick / slots, across = bands.at(index) + inset + slot * size;
          return <rect key={`${name.key}-${key}`} {...(flat ? { x: base, y: across, width: long, height: size } : { x: across, y: base - long, width: size, height: long })} fill={fill} />;
        };
        if (mode !== "group") return totals[index]!.value === null && shown.length ? [stub(":none", 0, 1, 10, `url(#${hatch})`)] : totals[index]!.value === 0 ? [stub(":zero", 0, 1, 2, "var(--du-line-strong)")] : [];
        return shown.flatMap((item, slot) => { const value = item.values[index]; return value === null || value === undefined ? [stub(item.key, slot, shown.length, 10, `url(#${hatch})`)] : value === 0 ? [stub(item.key, slot, shown.length, 2, colors.get(item.key)!)] : []; });
      })}
      {bars.map((bar) => {
        const a = scale.to(bar.from), b = scale.to(bar.to), size = thick / bar.slots, gap = bar.slots > 1 ? Math.min(2, size * 0.12) : 0;
        const across = bands.at(bar.category) + inset + bar.slot * size + gap / 2, seam = bar.end || Math.abs(b - a) < 3 ? 0 : 1;
        const side = !bar.end ? "none" : flat ? (bar.to < bar.from ? "left" : "right") : bar.to < bar.from ? "bottom" : "top";
        const path = flat ? barPath(Math.min(a, b), across, Math.abs(b - a) - seam, size - gap, 4, side) : barPath(across, Math.min(a, b) + seam, size - gap, Math.abs(b - a) - seam, 4, side);
        const dim = (hover !== null && hover !== bar.series.key) || (chosen.size > 0 && !chosen.has(names[bar.category]!.key));
        return <path key={`${bar.category}-${bar.series.key}`} d={path} data-series={bar.series.key} fill={colors.get(bar.series.key)} opacity={dim ? 0.28 : active === null || active === bar.category ? 1 : 0.82} />;
      })}
    </g>
    {mode === "stack" && names.map((name, index) => {
      if (missing(index) === undefined || !totals[index]!.value) return null;
      const end = scale.to(Math.max(0, ...bars.filter((bar) => bar.category === index).map((bar) => bar.to))), from = bands.at(index) + inset;
      return <line key={name.key} className="du-data-partial" {...(flat ? { x1: end + 4, x2: end + 4, y1: from, y2: from + thick } : { x1: from, x2: from + thick, y1: end - 4, y2: end - 4 })} />;
    })}
    {values && names.map((name, index) => bars.filter((bar) => bar.category === index && (mode === "group" || bar === bars.filter((one) => one.category === index).at(-1))).map((bar) => {
      const size = thick / bar.slots, middle = bands.at(index) + inset + (bar.slot + 0.5) * size, end = scale.to(bar.to), text = mode === "group" ? tell(bar.value) : tellTotal(index);
      if (!flat && textWidth(text, 11) > bands.step / bar.slots + 6) return null;
      return <text key={`${name.key}-${bar.series.key}`} className="du-data-value" x={flat ? end + (bar.to < 0 ? -6 : 6) : middle} y={flat ? middle : end + (bar.to < 0 ? 13 : -6)} dy={flat ? "0.34em" : undefined} textAnchor={flat ? (bar.to < 0 ? "end" : "start") : "middle"}>{text}</text>;
    }))}
    {limits.map((limit) => <LimitLine key={limit.label} {...line(limit.value)} x={flat ? scale.to(limit.value) + 7 : width - 18} y={flat ? top + 10 : scale.to(limit.value) - 7} end={!flat} label={limit.label} tone={limit.tone} />)}
  </ChartFrame>;
}
