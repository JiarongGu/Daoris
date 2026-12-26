import { use, useState, type ReactNode } from "react";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { formatNumber, formatPercent } from "../core/format.ts";
import { colorOf, type DataColor } from "../core/palette.ts";
import { arcPath } from "../core/scale.ts";
import { useDataWords } from "../core/words.tsx";
import { DataNotice } from "../state/DataNotice.tsx";
import { ChartTable, ChartViewContext } from "./Frame.tsx";
import "../styles/base.css";
import "../styles/chart.css";

export interface Slice { key: string; name: string; value: number; color?: DataColor }

export interface DonutChartProps extends Pick<RootProps, "className" | "style"> {
  label: string;
  slices: readonly Slice[];
  size?: number;
  format?: (value: number) => string;
  /** 圆心平时写什么，默认合计。 */
  center?: ReactNode;
  centerLabel?: ReactNode;
  /** 超过这么多份时，小的合成“其他”。 */
  limit?: number;
  selected?: readonly string[];
  onSliceOpen?: (key: string) => void;
}

/** 合成“其他”之后的份额，大的在前。零和负数不参与。 */
export function shareOut(slices: readonly Slice[], limit: number, other: string): Slice[] {
  const sorted = slices.filter((slice) => slice.value > 0).sort((a, b) => b.value - a.value);
  if (sorted.length <= limit) return sorted;
  const rest = sorted.slice(limit - 1);
  return [...sorted.slice(0, limit - 1), { key: ":other", name: other, value: rest.reduce((sum, slice) => sum + slice.value, 0), color: "muted" }];
}

/** 占比。读数写在旁边的清单里，不必对着扇形猜。 */
export function DonutChart({ label, slices, size = 168, format, center, centerLabel, limit = 6, selected = [], onSliceOpen, className, style }: DonutChartProps) {
  const w = useDataWords();
  const view = use(ChartViewContext);
  const [active, setActive] = useState<string | null>(null);
  const parts = shareOut(slices, limit, w.other);
  const total = parts.reduce((sum, slice) => sum + slice.value, 0);
  const say = (value: number) => format?.(value) ?? formatNumber(value, {}, w.locale);
  const share = (value: number) => formatPercent(value / total, { digits: value / total < 0.1 ? 1 : 0 }, w.locale);
  if (!total) return <DataNotice style={style} kind="empty" small description="" title={w.noData} />;
  if (view === "table") return <ChartTable style={style} label={label} data={{ head: [w.category, w.values, w.share], rows: parts.map((slice) => [slice.name, say(slice.value), share(slice.value)]) }} />;

  const radius = size / 2 - 3, hole = radius * 0.68, gap = parts.length > 1 ? 1.6 / radius : 0;
  let angle = 0;
  const arcs = parts.map((slice, index) => {
    const from = angle, sweep = (slice.value / total) * Math.PI * 2;
    angle += sweep;
    return { slice, color: colorOf(slice.color, index), from: from + Math.min(gap, sweep / 3), to: angle - Math.min(gap, sweep / 3) };
  });
  const chosen = new Set(selected), current = parts.find((slice) => slice.key === active);
  const dim = (key: string) => active !== null ? active !== key : chosen.size > 0 && !chosen.has(key);
  const open = (key: string) => { if (key !== ":other") onSliceOpen?.(key); };
  return <figure style={style} className={cx("du-data-donut", className)} aria-label={label}>
    <div className="du-data-donut-ring" style={{ width: size, height: size }}>
      <svg viewBox={`0 0 ${size} ${size}`} width={size} height={size} aria-hidden="true">
        {arcs.map(({ slice, color, from, to }) => <path key={slice.key} d={arcPath(size / 2, size / 2, radius + (active === slice.key ? 2.5 : 0), hole, from, to)} fill={color} opacity={dim(slice.key) ? 0.28 : 1}
          data-pressable={onSliceOpen && slice.key !== ":other" ? "" : undefined} onPointerEnter={() => setActive(slice.key)} onPointerLeave={() => setActive(null)} onClick={() => open(slice.key)} />)}
      </svg>
      <div className="du-data-donut-center" aria-hidden="true"><strong>{current ? say(current.value) : center ?? say(total)}</strong><span>{current ? current.name : centerLabel ?? w.total}</span></div>
    </div>
    <ul>{arcs.map(({ slice, color }) => {
      const inside = <><i style={{ background: color }} /><span>{slice.name}</span><strong>{say(slice.value)}</strong><small>{share(slice.value)}</small></>;
      const shared = { "data-dim": dim(slice.key) || undefined, onPointerEnter: () => setActive(slice.key), onPointerLeave: () => setActive(null) };
      return <li key={slice.key}>{onSliceOpen && slice.key !== ":other"
        ? <button type="button" {...shared} aria-pressed={chosen.size ? chosen.has(slice.key) : undefined} onFocus={(event) => { if (event.currentTarget.matches(":focus-visible")) setActive(slice.key); }} onBlur={() => setActive(null)} onClick={() => open(slice.key)}>{inside}</button>
        : <span className="du-data-donut-row" {...shared}>{inside}</span>}</li>;
    })}</ul>
  </figure>;
}
