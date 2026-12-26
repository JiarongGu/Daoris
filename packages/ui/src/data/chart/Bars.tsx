import { useState, type ReactNode } from "react";
import { Button } from "../../foundation/Button.tsx";
import { formatShare } from "../../foundation/format.ts";
import { MeterTrack, toneOfShare } from "../../foundation/MeterTrack.tsx";
import { cx, type Tone, type RootProps } from "../../foundation/utils.ts";
import { formatNumber, formatPercent } from "../core/format.ts";
import { colorOf, toneColor, type DataColor } from "../core/palette.ts";
import { useDataWords } from "../core/words.tsx";
import "../styles/base.css";
import "../styles/chart.css";

export interface RankItem {
  key: string;
  name: string;
  /** null 是没有报告：排在最后，画斜纹，不写占比。 */
  value: number | null;
  /** 用来对比的另一个数，画成一根刻线，例如上一期、预计。叫什么由 beforeName 说。 */
  before?: number;
  /** 代替默认的数值写法。 */
  text?: string;
  /** 这一条由哪几段组成，颜色和旁边的图对上。 */
  parts?: readonly { key: string; value: number | null; color?: DataColor }[];
  note?: ReactNode;
  icon?: ReactNode;
  color?: DataColor;
  /** 这一条说的是好是坏时用，代替 color。 */
  tone?: Tone;
}

export interface RankBarsProps extends RootProps {
  /** 这份排行的名字。外层已经有标题、又没有更多可说时不给。 */
  label?: string;
  items: readonly RankItem[];
  format?: (value: number) => string;
  /** 先显示几名。 */
  limit?: number;
  /** 长度按最大值算，还是按合计算（读作占比）。 */
  basis?: "max" | "total";
  /** 保留给定次序，不按数值重排。 */
  keepOrder?: boolean;
  /** 刻线代表什么，默认“上期”。 */
  beforeName?: string;
  /** 选中的几条。给了它，每一条就是能按下和松开的按钮。 */
  selected?: readonly string[];
  onItemOpen?: (key: string) => void;
}

/** 排行。名字、长度、数字各在一列，窄处名字自己换行。没有报告的留在最后，不当作零。 */
export function RankBars({ label, items, format, limit = 6, basis = "max", keepOrder, beforeName, selected, onItemOpen, className, style, ref }: RankBarsProps) {
  const w = useDataWords();
  const [all, setAll] = useState(false);
  const sorted = keepOrder ? items : [...items].sort((a, b) => (b.value ?? -Infinity) - (a.value ?? -Infinity) || 0);
  // 只多出一条时直接写出来：“另外 1 项”自己也要占一行。
  const folded = items.length > limit + 1, shown = all || !folded ? sorted : sorted.slice(0, limit);
  const whole = (basis === "total" ? items.reduce((sum, item) => sum + (item.value ?? 0), 0) : Math.max(...items.map((item) => Math.max(item.value ?? 0, item.before ?? 0)), 0)) || 1;
  const say = (value: number | null) => value === null ? w.unreported : format?.(value) ?? formatNumber(value, {}, w.locale);
  const wide = (value: number) => `${Math.min(100, Math.max(0, (value / whole) * 100))}%`;
  return <div style={style} ref={ref} className={cx("du-data-rank", className)}>
    <ol aria-label={label}>{shown.map((item) => {
      const inside = <>
        <span className="du-data-rank-name">{item.icon}<span>{item.name}</span></span>
        <span className="du-data-rank-value" data-none={item.value === null || undefined}>{item.text ?? say(item.value)}{basis === "total" && item.value !== null && <small>{formatShare(item.value / whole, w.locale)}</small>}</span>
        <span className="du-data-rank-track" data-none={item.value === null || undefined} aria-hidden="true">
          {item.value !== null && (item.parts ?? [{ key: item.key, value: item.value, color: item.tone ? toneColor(item.tone) : item.color }]).map((part, index) => !!part.value && <i key={part.key} style={{ width: wide(part.value), background: part.color !== undefined ? colorOf(part.color, index) : undefined }} />)}
          {item.before !== undefined && item.before > 0 && <b title={`${beforeName ?? w.previous} ${say(item.before)}`} style={{ left: wide(item.before) }} />}</span>
        {item.note && <small className="du-data-rank-note">{item.note}</small>}
      </>;
      const dim = !!selected?.length && !selected.includes(item.key) || undefined;
      return <li key={item.key} data-dim={dim}>{onItemOpen ? <button type="button" aria-pressed={selected && selected.includes(item.key)} onClick={() => onItemOpen(item.key)}>{inside}</button> : <div>{inside}</div>}</li>;
    })}</ol>
    {folded && <Button size="xs" variant="ghost" aria-expanded={all} onClick={() => setAll(!all)}>{all ? w.showLess : w.others(items.length - limit)}</Button>}
  </div>;
}

export interface FunnelStep { key: string; name: string; value: number; note?: ReactNode }

export interface FunnelChartProps extends RootProps<HTMLOListElement> { label: string; steps: readonly FunnelStep[]; format?: (value: number) => string; onStepOpen?: (key: string) => void; }

/** 一步步剩下多少。每两步之间写明留存，流失最多的那一步标出来。 */
export function FunnelChart({ label, steps, format, onStepOpen, className, style, ref }: FunnelChartProps) {
  const w = useDataWords();
  const first = steps[0]?.value || 1;
  const say = (value: number) => format?.(value) ?? formatNumber(value, {}, w.locale);
  const kept = steps.map((step, index) => index ? step.value / (steps[index - 1]!.value || 1) : 1);
  const worst = kept.length > 1 ? kept.indexOf(Math.min(...kept.slice(1)), 1) : -1;
  return <ol style={style} ref={ref} className={cx("du-data-funnel", className)} aria-label={label}>{steps.map((step, index) => {
    const inside = <>
      <span className="du-data-funnel-bar" aria-hidden="true"><i style={{ width: `${Math.max(1, (step.value / first) * 100)}%`, opacity: 1 - (index / Math.max(1, steps.length)) * 0.5 }} /></span>
      <span className="du-data-funnel-words"><strong>{step.name}</strong>{step.note && <small>{step.note}</small>}</span>
      <span className="du-data-funnel-value"><strong>{say(step.value)}</strong><small>{formatPercent(step.value / first, { digits: 0 }, w.locale)}</small></span>
    </>;
    return <li key={step.key}>
      {index > 0 && <span className="du-data-funnel-kept" data-worst={index === worst && kept[index]! < 0.98 || undefined}>{w.kept} {formatPercent(kept[index]!, { digits: 0 }, w.locale)}<i>{w.dropped(say(steps[index - 1]!.value - step.value))}</i></span>}
      {onStepOpen ? <button type="button" onClick={() => onStepOpen(step.key)}>{inside}</button> : <div>{inside}</div>}
    </li>;
  })}</ol>;
}

export interface MeterProps extends RootProps {
  label: ReactNode;
  /** 没有读数就不给，画成斜纹，写明没有报告。 */
  value?: number | undefined;
  /** 不知道总量就不给，只写已用多少，不画比例。 */
  max?: number | undefined;
  format?: (value: number) => string;
  /** 到这个比例变成提醒和告急。默认八成五与九成五；传 null 不变色。 */
  thresholds?: readonly [warning: number, danger: number] | null;
  tone?: Tone;
  /** 右侧文字，默认“已用 / 总量”。 */
  text?: ReactNode;
  description?: ReactNode;
  size?: "sm" | "md";
}

/** 用了多少、还剩多少。快满时颜色和文字一起变。 */
export function Meter({ label, value, max, format, thresholds = [0.85, 0.95], tone, text: detail, description, size = "md", className, style, ref }: MeterProps) {
  const w = useDataWords();
  const say = (amount: number) => format?.(amount) ?? formatNumber(amount, {}, w.locale);
  const share = value === undefined || !max ? undefined : value / max;
  const text = value === undefined ? w.unreported : max === undefined ? say(value) : `${say(value)} / ${say(max)}`;
  const state = tone ?? (thresholds && share !== undefined ? toneOfShare(share, thresholds) : "accent");
  return <div style={style} ref={ref} className={cx("du-data-meter", className)} data-tone={state} data-size={size}>
    <div className="du-data-meter-head"><span>{label}</span><span>{detail ?? (value === undefined ? text : <><strong>{say(value)}</strong>{max !== undefined && <> / {say(max)}</>}</>)}</span></div>
    <MeterTrack label={typeof label === "string" ? label : text} share={share} text={text} tone={state} size={size} />
    {description !== undefined && <div className="du-data-meter-note">{description}</div>}
  </div>;
}

export interface SplitPart { key: string; name: string; value: number; color?: DataColor }
export interface SplitMeterProps extends RootProps { label: string; parts: readonly SplitPart[]; /** 给了就显示剩余的空白。 */ max?: number; /** 空白叫什么，默认“剩余”。 */ rest?: string; format?: (value: number) => string; onPartOpen?: (key: string) => void; }

/** 一条里分几段：整体由什么组成，还空着多少。 */
export function SplitMeter({ label, parts, max, rest, format, onPartOpen, className, style, ref }: SplitMeterProps) {
  const w = useDataWords();
  const [active, setActive] = useState<string | null>(null);
  const used = parts.reduce((sum, part) => sum + part.value, 0), whole = Math.max(max ?? 0, used) || 1;
  const say = (value: number) => format?.(value) ?? formatNumber(value, {}, w.locale);
  const enter = (key: string | null) => () => setActive(key);
  return <div style={style} ref={ref} className={cx("du-data-split", className)}>
    <div className="du-data-meter-head"><span>{label}</span><span><strong>{say(used)}</strong>{max !== undefined && <> / {say(max)}</>}</span></div>
    <div className="du-data-split-track" aria-hidden="true">{parts.map((part, index) => part.value > 0 && <i key={part.key} data-dim={active !== null && active !== part.key || undefined} onPointerEnter={enter(part.key)} onPointerLeave={enter(null)} title={`${part.name} ${say(part.value)}`} style={{ flexGrow: part.value / whole, background: colorOf(part.color, index) }} />)}
      {whole > used && <span style={{ flexGrow: (whole - used) / whole }} />}</div>
    <ul>{parts.map((part, index) => { const inside = <><i style={{ background: colorOf(part.color, index) }} /><span>{part.name}</span><strong>{say(part.value)}</strong></>; const shared = { onPointerEnter: enter(part.key), onPointerLeave: enter(null) };
      return <li key={part.key}>{onPartOpen ? <button type="button" {...shared} onFocus={enter(part.key)} onBlur={enter(null)} onClick={() => onPartOpen(part.key)}>{inside}</button> : <span {...shared}>{inside}</span>}</li>; })}
      {max !== undefined && max > used && <li><span><i data-rest="" />{rest ? <><span>{rest}</span><strong>{say(max - used)}</strong></> : <span>{w.left(say(max - used))}</span>}</span></li>}</ul>
  </div>;
}
