import { useId, useState, type ReactNode } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { Skeleton } from "../../foundation/loading.tsx";
import { Hint } from "../../foundation/hint.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { relativeTime } from "../../foundation/time.tsx";
import { toTime, type Moment } from "../../foundation/format.ts";
import { Icon } from "../../foundation/icon.tsx";
import { useDelayed } from "../../foundation/hooks.ts";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { ChartViewContext } from "../chart/frame.tsx";
import { Say } from "../core/controls.tsx";
import { formatDate } from "../core/format.ts";
import { useDataWords } from "../core/words.tsx";
import { DataNotice } from "./DataNotice.tsx";
import "../styles/base.css";
import "../styles/panel.css";

export type DataStatus = "ready" | "loading" | "refreshing" | "empty" | "filtered" | "error" | "stale" | "offline" | "denied";

export type SkeletonShape = "chart" | "bars" | "donut" | "list" | "metrics" | "text";

/** 还没到的内容占着自己的形状。快的时候不闪。 */
export function DataSkeleton({ shape = "chart", height = 200, rows = 5, className, style, ref }: { shape?: SkeletonShape; height?: number; rows?: number } & RootProps) {
  const w = useDataWords();
  const shown = useDelayed(true, 140, 0);
  const bars = [46, 68, 54, 82, 60, 74, 90, 64, 78, 52, 70, 86];
  return <div ref={ref} className={cx("du-data-skeleton", className)} data-shape={shape} data-shown={shown || undefined} style={{ minHeight: shape === "text" || shape === "list" || shape === "metrics" ? undefined : height, ...style }}>
    <Say>{w.loading}</Say>
    <div aria-hidden="true">{shape === "chart" || shape === "bars" ? bars.map((bar, index) => <Skeleton key={index} shape="block" height={`${bar}%`} />)
      : shape === "donut" ? <><Skeleton shape="circle" width={150} className="du-data-bone-ring" /><span className="du-data-bone-lines">{[80, 64, 72, 50].map((wide) => <Skeleton key={wide} width={`${wide}%`} />)}</span></>
      : Array.from({ length: shape === "metrics" ? 4 : rows }, (_, index) => <span key={index} className="du-data-bone-row"><Skeleton width={`${[38, 52, 44, 60, 34][index % 5]}%`} /><Skeleton width={`${[82, 66, 74, 58, 88][index % 5]}%`} /></span>)}</div>
  </div>;
}

export interface DataStateProps {
  status: DataStatus;
  /** 等待时画什么形状。 */
  skeleton?: ReactNode;
  message?: ReactNode;
  onRetry?: () => void;
  onClearFilters?: () => void;
  children?: ReactNode;
}

/** 按状态决定看到什么。更新中、过期、离线时旧内容还在，只在上面说一声。 */
export function DataState({ status, skeleton, message, onRetry, onClearFilters, children }: DataStateProps) {
  const w = useDataWords();
  const has = children !== undefined && children !== null && children !== false;
  if (status === "loading") return skeleton ?? <DataSkeleton />;
  if (status === "empty" || status === "filtered" || status === "denied") return <DataNotice kind={status} description={message} onAction={status === "filtered" ? onClearFilters : undefined} />;
  if (status === "error" && !has) return <DataNotice kind="error" description={message} onAction={onRetry} />;
  if (status === "offline" && !has) return <DataNotice kind="offline" description={message} onAction={onRetry} />;
  const strip = status === "error" || status === "offline" || status === "stale";
  return <div className="du-data-state" data-status={status} aria-busy={status === "refreshing" || undefined}>
    {strip && <div className="du-data-strip" data-kind={status} role={status === "error" ? "alert" : "status"}><Icon name={status === "error" ? "alert" : status === "offline" ? "cloud" : "clock"} size="md" /><span>{message ?? (status === "error" ? w.failed : status === "offline" ? w.offline : w.stale)}</span>{onRetry && status !== "offline" && <Button size="xs" variant="outline" onClick={onRetry}>{status === "error" ? w.retry : w.refresh}</Button>}</div>}
    {children}
  </div>;
}

export interface FreshnessProps extends RootProps<HTMLSpanElement> { at: Moment; now?: Moment; busy?: boolean; /** 超过多久算旧，毫秒。 */ staleAfter?: number; onRefresh?: () => void }

/** 数据是什么时候的，能不能再取一次。 */
export function Freshness({ at, now = Date.now(), busy, staleAfter, onRefresh, className, style, ref }: FreshnessProps) {
  const w = useDataWords();
  const old = staleAfter !== undefined && toTime(now) - toTime(at) > staleAfter;
  return <span style={style} ref={ref} className={cx("du-data-fresh", className)} data-old={old || undefined}>
    <Hint content={formatDate(at, "full", w.locale)}><span>{busy ? w.refreshing : w.updated(relativeTime(at, toTime(now), w))}</span></Hint>
    {busy ? <Spinner size="sm" /> : onRefresh && <IconButton size="xs" icon="refresh" label={w.refresh} onClick={onRefresh} />}
  </span>;
}

export interface DataPanelProps extends RootProps<HTMLElement> {
  title: ReactNode;
  /** 一句话说清这张图在讲什么。 */
  description?: ReactNode;
  hint?: ReactNode;
  actions?: ReactNode;
  /** 右上角可以把图换成表格。 */
  switchable?: boolean;
  status?: DataStatus;
  skeleton?: ReactNode;
  message?: ReactNode;
  onRetry?: () => void;
  onClearFilters?: () => void;
  footer?: ReactNode;
  /** 内容贴边，表格和列表用。 */
  flush?: boolean;
  children?: ReactNode;
}

/** 装一张图或一张表的面板：标题、说明、动作、状态、脚注都有固定的位置。 */
export function DataPanel({ title, description, hint, actions, switchable, status = "ready", skeleton, message, onRetry, onClearFilters, footer, flush, children, className, style, ref }: DataPanelProps) {
  const w = useDataWords();
  const id = useId();
  const [view, setView] = useState<"chart" | "table">("chart");
  const busy = useDelayed(status === "refreshing");
  return <section style={style} ref={ref} className={cx("du-data-panel", className)} aria-labelledby={id} data-flush={flush || undefined}>
    {busy && <span className="du-data-progress" aria-hidden="true" />}
    <header><div><h3 id={id}>{title}{hint && <Hint content={hint}><span className="du-data-hint" tabIndex={0} role="note" aria-label={typeof hint === "string" ? hint : undefined}><Icon name="info" size="sm" /></span></Hint>}</h3>{description && <p>{description}</p>}</div>
      <div className="du-data-panel-acts">{actions}{switchable && <IconButton size="xs" pressed={view === "table"} icon={view === "chart" ? "table" : "chart"} label={view === "chart" ? w.asTable : w.asChart} onClick={() => setView(view === "chart" ? "table" : "chart")} />}</div></header>
    <div className="du-data-panel-body"><ChartViewContext value={view}><DataState status={status} skeleton={skeleton} message={message} onRetry={onRetry} onClearFilters={onClearFilters}>{children}</DataState></ChartViewContext></div>
    {footer && <footer>{footer}</footer>}
  </section>;
}
