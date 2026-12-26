import { useEffect, useRef, useState, type ReactNode } from "react";
import { Skeleton } from "../../foundation/Loading.tsx";
import { Hint } from "../../foundation/Hint.tsx";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { Icon, renderIcon, type IconSource } from "../../foundation/Icon.tsx";
import { useReducedMotion } from "../../foundation/hooks.ts";
import { cx, type Tone, type RootProps } from "../../foundation/utils.ts";
import { Sparkline, type SparklineProps } from "../chart/Sparkline.tsx";
import { blank, formatNumber, formatPercent } from "../core/format.ts";
import { useDataWords } from "../core/words.tsx";
import "../styles/base.css";
import "../styles/panel.css";

export interface DeltaProps extends RootProps<HTMLSpanElement> {
  /** 变化量。默认当比例写成百分数。 */
  value: number | null;
  format?: (value: number) => string;
  /** 涨了是好事还是坏事。费用、耗时、失败用 down；不评价用 none。 */
  better?: "up" | "down" | "none";
  /** 小于这个量当作没变。 */
  still?: number;
  description?: ReactNode;
}

/** 变化。方向用箭头，好坏用颜色，两者分开：费用下降是绿色的向下。 */
export function Delta({ value, format, better = "up", still = 0.0005, description, className, style, ref }: DeltaProps) {
  const w = useDataWords();
  if (value === null || !Number.isFinite(value)) return <span style={style} ref={ref} className={cx("du-data-delta", className)}>{blank}{description && <small>{description}</small>}</span>;
  const way = Math.abs(value) < still ? "flat" : value > 0 ? "up" : "down";
  const tone = way === "flat" || better === "none" ? undefined : way === better ? "success" : "danger";
  const text = format ? format(Math.abs(value)) : formatPercent(Math.abs(value), {}, w.locale);
  return <span style={style} ref={ref} className={cx("du-data-delta", className)} data-tone={tone}>
    <Icon name={way === "flat" ? "minus" : way === "up" ? "arrowUp" : "arrowDown"} size="xs" /><span className="du-foundation-hidden">{way === "flat" ? w.flat : way === "up" ? w.up : w.down}</span>{way === "flat" ? w.flat : text}{description && <small>{description}</small>}
  </span>;
}

export interface RollingNumberProps extends RootProps<HTMLSpanElement> { value: number; format?: (value: number) => string; duration?: number }

/** 数值变了就数过去。第一次出现不动，关掉动效时直接到位；朗读软件只听到最终的数。 */
export function RollingNumber({ value, format, duration = 480, className, style, ref }: RollingNumberProps) {
  const { locale } = useDataWords();
  const still = useReducedMotion();
  const [shown, setShown] = useState(value);
  const from = useRef(value);
  useEffect(() => {
    const start = from.current;
    if (still || start === value || !Number.isFinite(value)) { from.current = value; setShown(value); return; }
    let frame = 0;
    const began = performance.now();
    const step = (time: number) => {
      const share = Math.min(1, Math.max(0, (time - began) / duration)), eased = 1 - (1 - share) ** 3;
      from.current = share === 1 ? value : start + (value - start) * eased;
      setShown(from.current);
      if (share < 1) frame = requestAnimationFrame(step);
    };
    frame = requestAnimationFrame(step);
    return () => cancelAnimationFrame(frame);
  }, [value, duration, still]);
  const say = (amount: number) => format?.(amount) ?? formatNumber(amount, { digits: Number.isInteger(value) ? 0 : 2 }, locale);
  return <span style={style} ref={ref} className={cx("du-data-rolling", className)}><span aria-hidden="true">{say(shown)}</span><span className="du-foundation-hidden">{say(value)}</span></span>;
}

export interface MetricProps extends RootProps {
  label: string;
  /** 没有报告就给 null，写成“未报告”，不要写 0。 */
  value: ReactNode;
  unit?: ReactNode;
  /** 这个数怎么算的，停在标题旁的记号上看。 */
  hint?: ReactNode;
  icon?: IconSource;
  delta?: Omit<DeltaProps, "className">;
  trend?: SparklineProps["values"];
  trendKind?: SparklineProps["kind"];
  tone?: Tone;
  description?: ReactNode;
  /** 目标完成度，0 到 1，画成底部一条细线。 */
  goal?: { share: number; label?: ReactNode };
  status?: "ready" | "loading" | "error" | "empty";
  size?: "sm" | "md" | "lg";
  selected?: boolean;
  onOpen?: () => void;
}

/** 一个指标：叫什么、是多少、比之前怎样、走势如何。整块可以点进去。 */
export function Metric({ label, value, unit, hint, icon, delta, trend, trendKind = "area", tone, description, goal, status = "ready", size = "md", selected, onOpen, className, style, ref }: MetricProps) {
  const w = useDataWords();
  const ready = status === "ready";
  return <div style={style} ref={ref} className={cx("du-data-metric", className)} data-size={size} data-tone={tone} data-selected={selected || undefined} data-openable={onOpen ? "" : undefined} aria-busy={status === "loading" || undefined}>
    <div className="du-data-metric-label">{renderIcon(icon, "md")}{onOpen ? <button type="button" aria-pressed={selected} onClick={onOpen}>{label}</button> : <span>{label}</span>}
      {hint && <Hint content={hint}><span className="du-data-hint" tabIndex={0} role="note" aria-label={typeof hint === "string" ? hint : undefined}><Icon name="info" size="sm" /></span></Hint>}</div>
    <div className="du-data-metric-value">{status === "loading" ? <Skeleton width={"62%"} /> : ready ? <><strong data-none={value === null || value === undefined || undefined}>{value ?? w.unreported}</strong>{unit && <span>{unit}</span>}</> : <strong data-none="">{blank}</strong>}</div>
    <div className="du-data-metric-foot">{status === "loading" ? <Skeleton width={"44%"} /> : status === "error" ? <span className="du-data-bad">{w.failed}</span> : status === "empty" ? <span>{w.noData}</span> : <>{delta && <Delta {...delta} />}{description && <span>{description}</span>}</>}</div>
    {ready && trend && <Sparkline className="du-data-metric-trend" values={trend} kind={trendKind} fluid width={160} height={size === "lg" ? 52 : 34} tone={tone} />}
    {ready && goal && <div className="du-data-metric-goal"><MeterTrack label={`${label} ${w.goal}`} share={goal.share} size="sm" />{goal.label && <small>{goal.label}</small>}</div>}
  </div>;
}

export interface MetricGroupProps extends RootProps { label: string; children: ReactNode; /** 每块至少多宽，决定一行放几个。 */ minWidth?: number; /** 连成一条，用细线隔开。 */ joined?: boolean; }

/** 几个指标排在一起，宽度不够自己换行。 */
export function MetricGroup({ label, children, minWidth = 190, joined, className, style, ref }: MetricGroupProps) {
  return <div ref={ref} className={cx("du-data-metrics", className)} role="group" aria-label={label} data-joined={joined || undefined} style={{ gridTemplateColumns: `repeat(auto-fit, minmax(min(100%, ${minWidth}px), 1fr))`, ...style }}>{children}</div>;
}
