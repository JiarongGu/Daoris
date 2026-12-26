import type { HTMLAttributes, ReactNode } from "react";
import { useDelayed } from "./hooks.ts";
import { formatShare } from "./format.ts";
import { Spinner } from "./Spinner.tsx";
import { cx, length, type Tone, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./loading.css";

export interface LoadingProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  /** 在等什么。写具体的事，不写“加载中”。 */
  label?: ReactNode;
  /** 等多久才出现，毫秒。很快就好的事不闪一下。 */
  delay?: number;
  /** block 在区域中间，inline 跟在文字里。 */
  layout?: "block" | "inline";
}

export function Loading({ label, delay = 180, layout = "block", className, ref, ...rest }: LoadingProps) {
  const words = useWords();
  const shown = useDelayed(true, delay);
  return (
    <div ref={ref} role="status" {...rest} className={cx("du-foundation-loading", `du-foundation-loading-${layout}`, className)}>
      {shown && <><Spinner size={layout === "block" ? "xl" : "md"} /><span>{label ?? words.loading}</span></>}
    </div>
  );
}

export interface SkeletonProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  width?: number | string;
  height?: number | string;
  shape?: "text" | "block" | "circle";
}

/** 内容到来之前先占住它的位置。对读屏隐藏，由外层的 Pending 说明正在加载。 */
export function Skeleton({ width, height, shape = "text", className, style, ref, ...rest }: SkeletonProps) {
  return (
    <span ref={ref} aria-hidden="true" {...rest} className={cx("du-foundation-skeleton", `du-foundation-skeleton-${shape}`, className)}
      style={{ width: length(width ?? (shape === "circle" ? 32 : undefined)), height: length(height ?? (shape === "circle" ? width ?? 32 : undefined)), ...style }} />
  );
}

export interface SkeletonTextProps extends RootProps<HTMLSpanElement> {
  lines?: number;
}

const lineWidths = ["96%", "100%", "91%", "98%", "86%"];

/** 几行文字的样子，最后一行短一些。 */
export function SkeletonText({ lines = 3, className, style, ref }: SkeletonTextProps) {
  return (
    <span style={style} ref={ref} aria-hidden="true" className={cx("du-foundation-skeleton-lines", className)}>
      {Array.from({ length: lines }, (_, at) => <Skeleton key={at} width={at === lines - 1 && lines > 1 ? "58%" : lineWidths[at % lineWidths.length] ?? "100%"} />)}
    </span>
  );
}

export interface SkeletonRowsProps extends RootProps {
  rows?: number;
  /** 读屏听到的话，说在等什么。 */
  label?: string | undefined;
}

/** 一列还没到的条目：每行一个圆、两条字。 */
export function SkeletonRows({ rows = 4, label, className, style, ref }: SkeletonRowsProps) {
  const words = useWords();
  return (
    <div style={style} ref={ref} role="status" aria-label={label ?? words.loading} className={cx("du-foundation-skeleton-rows", className)}>
      {Array.from({ length: rows }, (_, at) => (
        <div key={at} aria-hidden="true"><Skeleton shape="circle" width={20} /><span><Skeleton width={["62%", "78%", "48%", "70%"][at % 4]!} /><Skeleton width={["38%", "26%", "44%", "30%"][at % 4]!} /></span></div>
      ))}
    </div>
  );
}

export interface PendingProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  busy: boolean;
  /** 第一次加载时的占位，通常是几个 Skeleton。不给就把旧内容压淡，留在原处。 */
  placeholder?: ReactNode;
  /** 读屏听到的话。 */
  label?: string;
  delay?: number;
}

/** 包住会重新加载的内容。有占位就换成占位，没有就让旧内容淡下去，画面不跳。 */
export function Pending({ busy, placeholder, label, delay = 180, className, children, ref, ...rest }: PendingProps) {
  const words = useWords();
  const shown = useDelayed(busy, delay);
  const replaced = placeholder !== undefined && (busy || shown);
  return (
    <div ref={ref} {...rest} aria-busy={busy} className={cx("du-foundation-pending", className)}>
      <span role="status" className="du-foundation-hidden">{shown ? label ?? words.loading : ""}</span>
      {replaced
        ? <div className={cx("du-foundation-pending-placeholder", shown && "du-foundation-pending-shown")}>{placeholder}</div>
        : <div className="du-foundation-pending-content" inert={shown} data-dim={shown || undefined}>{children}</div>}
    </div>
  );
}

export interface ProgressProps extends Omit<HTMLAttributes<HTMLDivElement>, "children">, Pick<RootProps, "ref"> {
  /** 完成多少。不给就是还不知道要多久。 */
  value?: number | undefined;
  max?: number;
  /** 必填，读屏的名字。 */
  label: string;
  /** 把名字和百分比写出来。 */
  showLabel?: boolean;
  /** 代替百分比的说法，例如“3 / 12 个文件”。 */
  valueText?: string;
  tone?: Tone;
  size?: "sm" | "md";
}

const part = (value: number | undefined, max: number) => (value === undefined || max <= 0 ? undefined : Math.min(1, Math.max(0, value / max)));

export function ProgressBar({ value, max = 100, label, showLabel, valueText, tone = "accent", size = "md", className, ref, ...rest }: ProgressProps) {
  const done = part(value, max);
  const { locale } = useWords();
  const text = valueText ?? (done === undefined ? undefined : formatShare(done, locale));
  return (
    <div ref={ref} {...rest} className={cx("du-foundation-progress", `du-foundation-progress-${size}`, `du-foundation-status-${tone}`, className)}>
      {showLabel && <div className="du-foundation-progress-head"><span>{label}</span>{text && <span>{text}</span>}</div>}
      <div role="progressbar" aria-label={label} aria-valuemin={0} aria-valuemax={max} {...(done === undefined ? {} : { "aria-valuenow": Math.min(max, Math.max(0, value ?? 0)) })}
        {...(valueText ? { "aria-valuetext": valueText } : {})} className="du-foundation-progress-track">
        <div className={cx("du-foundation-progress-fill", done === undefined && "du-foundation-progress-unknown")} style={done === undefined ? undefined : { transform: `translateX(${(done - 1) * 100}%)` }} />
      </div>
    </div>
  );
}

export interface ProgressRingProps extends Omit<ProgressProps, "size" | "showLabel" | "ref">, Pick<RootProps<HTMLSpanElement>, "ref"> {
  size?: number;
  thickness?: number;
  /** 圆心里放的东西，默认空。true 显示百分比。 */
  center?: ReactNode | true;
}

/** 圆环版的进度，能放进按钮和一行字里。旁边已经说了数目时给 aria-hidden。 */
export function ProgressRing({ value, max = 100, label, valueText, tone = "accent", size = 20, thickness, center, className, style, ref, ...rest }: ProgressRingProps) {
  const { locale } = useWords();
  const done = part(value, max);
  const line = thickness ?? Math.max(2, size * 0.1);
  const radius = (size - line) / 2;
  const middle = size / 2;
  return (
    <span ref={ref} role="progressbar" aria-label={label} aria-valuemin={0} aria-valuemax={max} {...(done === undefined ? {} : { "aria-valuenow": value })} {...(valueText ? { "aria-valuetext": valueText } : {})}
      {...rest} style={{ width: size, height: size, ...style }} className={cx("du-foundation-ring", done === undefined && "du-foundation-ring-unknown", `du-foundation-status-${tone}`, className)}>
      <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`} fill="none" strokeWidth={line} aria-hidden="true">
        <circle cx={middle} cy={middle} r={radius} className="du-foundation-ring-track" />
        <circle cx={middle} cy={middle} r={radius} className="du-foundation-ring-fill" pathLength={100} strokeLinecap="round"
          strokeDasharray={done === 0 ? "0 101" : `${(done ?? 0.28) * 100} 101`} opacity={done === 0 ? 0 : 1} transform={`rotate(-90 ${middle} ${middle})`} />
      </svg>
      {center !== undefined && <span className="du-foundation-ring-center">{center === true ? (done === undefined ? null : formatShare(done, locale)) : center}</span>}
    </span>
  );
}

/** 有光从字上缓缓扫过，表示正在想、正在写。只用在一句短话上。 */
export function Shimmer({ className, ref, ...rest }: HTMLAttributes<HTMLSpanElement> & Pick<RootProps<HTMLSpanElement>, "ref">) {
  return <span ref={ref} {...rest} className={cx("du-foundation-shimmer", className)} />;
}

/** 三个起伏的点，对方正在输入。 */
export function TypingDots({ label, className, style, ref }: { label?: string } & RootProps<HTMLSpanElement>) {
  const words = useWords();
  return <span ref={ref} role="status" aria-label={label ?? words.loading} style={style} className={cx("du-foundation-typing", className)}><i /><i /><i /></span>;
}
