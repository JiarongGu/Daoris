import { useId } from "react";
import { cx, type Tone, type RootProps } from "../../foundation/utils.ts";
import { colorOf, toneColor, type DataColor } from "../core/palette.ts";
import { areaPath, linear, linePath, runs, type Point } from "../core/scale.ts";
import "../styles/base.css";
import "../styles/chart.css";

export interface SparklineProps extends RootProps<SVGSVGElement> {
  values: readonly (number | null)[];
  kind?: "line" | "area" | "bars";
  width?: number;
  height?: number;
  color?: DataColor;
  tone?: Tone;
  /** 几条小图要能互相比较时给同一个范围。 */
  domain?: readonly [number, number];
  /** 末尾画一个点。 */
  dot?: boolean;
  /** 给了就读给朗读软件；旁边已有数字时不给。 */
  label?: string;
  /** 撑满外层宽度。 */
  fluid?: boolean;
}

/** 一行字那么高的走势。只看形状，不看数值，所以没有坐标轴。 */
export function Sparkline({ values, kind = "line", width = 88, height = 24, color, tone, domain, dot = kind !== "bars", label, fluid, className, style, ref }: SparklineProps) {
  const id = useId();
  const real = values.filter((value): value is number => value !== null && Number.isFinite(value));
  const paint = tone ? toneColor(tone) : colorOf(color ?? "var(--du-accent)");
  const box = { className: cx("du-data-spark", className), viewBox: `0 0 ${width} ${height}`, width: fluid ? "100%" : width, height, preserveAspectRatio: "none", ...(label ? { role: "img", "aria-label": label } : { "aria-hidden": true as const }) };
  if (!real.length) return <svg style={style} ref={ref} {...box}><line x1="0" x2={width} y1={height / 2} y2={height / 2} stroke="var(--du-line-strong)" strokeDasharray="2 3" /></svg>;
  const low = domain?.[0] ?? (kind === "bars" ? Math.min(0, ...real) : Math.min(...real)), high = domain?.[1] ?? Math.max(...real);
  const ys = linear(low === high ? [low - 1, high + 1] : [low, high], [height - 3, 3]);
  if (kind === "bars") {
    const step = width / values.length, bar = Math.max(1, step * 0.68);
    return <svg style={style} ref={ref} {...box}>{values.map((value, index) => { if (value === null) return null; const y = ys.to(Math.max(value, 0)), base = ys.to(Math.max(0, low)); return <rect key={index} x={index * step + (step - bar) / 2} y={Math.min(y, base - 1.5)} width={bar} height={Math.max(1.5, Math.abs(base - y))} rx={Math.min(1.5, bar / 2)} fill={paint} opacity={index === values.length - 1 ? 1 : 0.5} />; })}</svg>;
  }
  const xs = linear([0, Math.max(1, values.length - 1)], fluid ? [0, width] : [2, width - (dot ? 4 : 2)]);
  const parts = runs(values).map(([from, to]) => values.slice(from, to + 1).map((value, index): Point => [xs.to(from + index), ys.to(value!)]));
  const last = parts.at(-1)?.at(-1);
  return <svg style={style} ref={ref} {...box}>
    {kind === "area" && <defs><linearGradient id={id} x1="0" x2="0" y1="0" y2="1"><stop offset="0%" stopColor={paint} stopOpacity=".24" /><stop offset="100%" stopColor={paint} stopOpacity="0" /></linearGradient></defs>}
    {parts.map((points, index) => <g key={index}>
      {kind === "area" && points.length > 1 && <path d={areaPath(points, points.map(([x]) => [x, height] as const))} fill={`url(#${id})`} />}
      <path d={linePath(points)} fill="none" stroke={paint} strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" vectorEffect="non-scaling-stroke" />
    </g>)}
    {dot && last && !fluid && <circle cx={last[0]} cy={last[1]} r="2.2" fill={paint} />}
  </svg>;
}
