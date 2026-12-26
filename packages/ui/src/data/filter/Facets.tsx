import { useId, useMemo, useRef, useState, type KeyboardEvent, type PointerEvent } from "react";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { startOfDay } from "../../foundation/format.ts";
import { Icon, renderIcon } from "../../foundation/Icon.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { MiniField } from "../core/Controls.tsx";
import { Float } from "../core/Float.tsx";
import { addDays, dayKey, formatDate, formatNumber } from "../core/format.ts";
import { colorOf } from "../core/palette.ts";
import { niceAxis } from "../core/scale.ts";
import { useDataWords } from "../core/words.tsx";
import type { FacetValue } from "./model.ts";
import { DayValue, NumberValue } from "./RuleEditor.tsx";
import "../styles/base.css";
import { CheckInput } from "../../foundation/Check.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import "../styles/filter.css";

export interface FacetListProps extends RootProps<HTMLElement> {
  title: string;
  values: readonly FacetValue[];
  selected: readonly string[];
  onChange: (chosen: string[]) => void;
  /** 先显示几个，其余收起。 */
  limit?: number;
}

/** 分面：取值、条数和长度排成一列。点文字只看这一个，点方框多选。 */
export function FacetList({ title, values, selected, onChange, limit = 6, className, style, ref }: FacetListProps) {
  const w = useDataWords();
  const id = useId();
  const [open, setOpen] = useState(true), [all, setAll] = useState(false), [query, setQuery] = useState("");
  const most = Math.max(1, ...values.map((value) => value.count));
  const found = values.filter((value) => value.label.toLowerCase().includes(query.trim().toLowerCase()));
  // 已选的即使排在后面也不会被收起。
  const shown = all || query ? found : found.filter((value, index) => index < limit || selected.includes(value.value));
  const toggle = (value: string) => onChange(selected.includes(value) ? selected.filter((item) => item !== value) : [...selected, value]);
  return <section style={style} ref={ref} className={cx("du-data-facet", className)}>
    <header><button type="button" aria-expanded={open} aria-controls={id} onClick={() => setOpen(!open)}><Icon name="chevronRight" size="xs" /><strong>{title}</strong>{selected.length > 0 && <span className="du-data-count">{selected.length}</span>}</button>
      {selected.length > 0 && <Button size="xs" variant="ghost" onClick={() => onChange([])}>{w.clear}</Button>}</header>
    {open && <div id={id}>
      {values.length > 10 && <SearchField size="sm" value={query} onChange={setQuery} label={w.searchValues} />}
      <ul>{shown.map((value) => <li key={value.value} data-chosen={selected.includes(value.value) || undefined} data-none={value.count === 0 || undefined}>
        <CheckInput checked={selected.includes(value.value)} aria-label={value.label} onChange={() => toggle(value.value)} />
        <button type="button" onClick={() => onChange(selected.length === 1 && selected[0] === value.value ? [] : [value.value])}>
          <i className="du-data-facet-bar" style={{ width: `${(value.count / most) * 100}%`, background: value.color !== undefined ? colorOf(value.color) : undefined }} />
          {renderIcon(value.icon, "sm")}<span>{value.label}</span><small>{value.count.toLocaleString(w.locale)}</small>
        </button>
      </li>)}</ul>
      {!found.length && <p className="du-data-quiet">{w.noValues}</p>}
      {!query && found.length > limit && <Button size="xs" variant="ghost" onClick={() => setAll(!all)}>{all ? w.showLess : w.showAll(found.length)}</Button>}
    </div>}
  </section>;
}

export type NumberRange = readonly [number | null, number | null];

export interface RangeHistogramProps extends RootProps<HTMLElement> {
  title?: string;
  /** 当前其他条件下的全部数值。 */
  values: readonly number[];
  range: NumberRange;
  onChange: (range: NumberRange) => void;
  /** 横轴范围，默认取数据的首尾。筛选会改变数据时最好固定。 */
  domain?: readonly [number, number];
  bins?: number;
  format?: (value: number) => string;
  /** 方向键一次移动多少，默认一格。 */
  step?: number;
}

/** 数值分布加两个把手。拖动把手或中间整段，点柱子选那一格，也能直接填数。 */
export function RangeHistogram({ title, values, range, onChange, domain, bins = 28, format, step, className, style, ref }: RangeHistogramProps) {
  const w = useDataWords();
  const track = useRef<HTMLDivElement>(null);
  const [low, high] = useMemo(() => {
    if (domain) return domain;
    const axis = values.length ? niceAxis(values.reduce((a, b) => Math.min(a, b)), values.reduce((a, b) => Math.max(a, b)), 8).domain : [0, 1] as const;
    return axis;
  }, [values, domain]);
  const wide = high - low || 1, size = wide / bins, stride = step ?? size;
  const counts = useMemo(() => {
    const list = new Array<number>(bins).fill(0);
    for (const value of values) if (value >= low && value <= high) list[Math.min(bins - 1, Math.floor((value - low) / size))]! += 1;
    return list;
  }, [values, low, high, size, bins]);
  const most = Math.max(1, ...counts);
  const from = range[0] ?? low, to = range[1] ?? high;
  const say = (value: number) => format?.(value) ?? formatNumber(value, {}, w.locale);
  const tidy = (value: number) => Number(value.toPrecision(6));
  const share = (value: number) => `${Math.min(100, Math.max(0, ((value - low) / wide) * 100))}%`;
  const report = (a: number, b: number) => {
    const start = Math.max(low, Math.min(a, b)), end = Math.min(high, Math.max(a, b));
    onChange([start <= low + wide * 1e-6 ? null : tidy(start), end >= high - wide * 1e-6 ? null : tidy(end)]);
  };
  const at = (clientX: number) => { const box = track.current!.getBoundingClientRect(); return low + Math.min(1, Math.max(0, (clientX - box.left) / (box.width || 1))) * wide; };

  const drag = (event: PointerEvent<HTMLElement>, part: "from" | "to" | "whole" | "new") => {
    if (event.button !== 0) return;
    event.preventDefault(); event.stopPropagation();
    const target = event.currentTarget, start = at(event.clientX), first = [from, to] as const;
    if (part === "from" || part === "to") target.focus();
    let moved = false;
    target.setPointerCapture(event.pointerId);
    const move = (next: globalThis.PointerEvent) => {
      const value = at(next.clientX);
      if (!moved && Math.abs(next.clientX - event.clientX) < 3) return;
      moved = true;
      if (part === "from") report(Math.min(value, first[1]), first[1]);
      else if (part === "to") report(first[0], Math.max(value, first[0]));
      else if (part === "new") report(start, value);
      else { const shift = Math.min(high - first[1], Math.max(low - first[0], value - start)); report(first[0] + shift, first[1] + shift); }
    };
    const up = () => {
      target.removeEventListener("pointermove", move); target.removeEventListener("lostpointercapture", up);
      if (!moved && (part === "new" || part === "whole")) { const bin = Math.min(bins - 1, Math.floor((start - low) / size)); report(low + bin * size, low + (bin + 1) * size); }
    };
    target.addEventListener("pointermove", move); target.addEventListener("lostpointercapture", up);
  };
  const keyed = (event: KeyboardEvent, end: 0 | 1) => {
    const now = end ? to : from, jump = event.shiftKey ? stride * 5 : stride;
    const next = event.key === "ArrowLeft" || event.key === "ArrowDown" ? now - jump : event.key === "ArrowRight" || event.key === "ArrowUp" ? now + jump : event.key === "Home" ? (end ? from : low) : event.key === "End" ? (end ? high : to) : null;
    if (next === null) return;
    event.preventDefault();
    if (end) report(from, Math.max(from, next)); else report(Math.min(to, next), to);
  };
  const active = range[0] !== null || range[1] !== null;

  return <section style={style} ref={ref} className={cx("du-data-histogram", className)}>
    {title && <header><strong>{title}</strong><span>{active ? `${say(from)} – ${say(to)}` : w.all}</span>{active && <IconButton size="xs" icon="close" label={w.clearRange} onClick={() => onChange([null, null])} />}</header>}
    <div ref={track} className="du-data-histogram-track" onPointerDown={(event) => drag(event, "new")}>
      <div className="du-data-histogram-bars" aria-hidden="true">{counts.map((count, index) => { const middle = low + (index + 0.5) * size; return <i key={index} data-in={middle >= from && middle <= to ? "" : undefined} style={{ height: `${count ? Math.max(4, (count / most) * 100) : 0}%` }} />; })}</div>
      <span className="du-data-histogram-span" data-active={active || undefined} style={{ left: share(from), right: `calc(100% - ${share(to)})` }} onPointerDown={(event) => drag(event, active ? "whole" : "new")} />
      {([0, 1] as const).map((end) => <span key={end} className="du-data-handle" role="slider" tabIndex={0} aria-label={`${title ?? w.range} ${end ? w.maximum : w.minimum}`} aria-valuemin={end ? from : low} aria-valuemax={end ? high : to} aria-valuenow={end ? to : from} aria-valuetext={say(end ? to : from)}
        style={{ left: share(end ? to : from) }} onPointerDown={(event) => drag(event, end ? "to" : "from")} onKeyDown={(event) => keyed(event, end)} />)}
    </div>
    <div className="du-data-histogram-ends" aria-hidden="true"><span>{say(low)}</span><span>{say(high)}</span></div>
    <div className="du-data-pair">{([0, 1] as const).map((end) => <MiniField key={end} label={end ? w.maximum : w.minimum}>{(id) => <NumberValue id={id} value={range[end]} onChange={(value) => onChange(end ? [range[0], value] : [value, range[1]])} />}</MiniField>)}</div>
  </section>;
}

/** 一段日期，两端都含。null 是全部时间。 */
export type Period = { days: number } | { from: string; to: string } | null;

/** 把选择换成起止毫秒：起点含，终点不含。 */
export function periodRange(period: Period, now = Date.now()): [from: number, until: number] | null {
  if (!period) return null;
  return "days" in period ? [addDays(startOfDay(now), 1 - period.days), addDays(startOfDay(now), 1)] : [startOfDay(period.from), addDays(startOfDay(period.to), 1)];
}

export interface PeriodPickerProps extends RootProps<HTMLSpanElement> {
  value: Period;
  onChange: (value: Period) => void;
  presets?: readonly number[];
  /** 是否提供“全部时间”。 */
  allowAll?: boolean;
  now?: number;
  label?: string;
}

/** 常用的几档直接点，其余自定起止日。 */
export function PeriodPicker({ value, onChange, presets = [1, 7, 30, 90], allowAll = true, now = Date.now(), label, className, style, ref }: PeriodPickerProps) {
  const w = useDataWords();
  const [anchor, setAnchor] = useState<Element | null>(null);
  const [draft, setDraft] = useState<[string | null, string | null]>([null, null]);
  const custom = value !== null && !("days" in value);
  const today = dayKey(now);
  const ready = draft[0] && draft[1] && draft[0] <= draft[1];
  return <span style={style} ref={ref} className={cx("du-data-period", className)}>
    <Segments size="xs" label={label ?? w.period} value={value === null ? "all" : "days" in value ? String(value.days) : null} onChange={(next) => onChange(next === "all" ? null : { days: Number(next) })}
      options={[...presets.map((days) => ({ value: String(days), label: days === 1 ? w.today : w.lastDays(days) })), ...(allowAll ? [{ value: "all", label: w.allTime }] : [])]} />
    <Button size="xs" variant="ghost" icon="calendar" className={custom || anchor !== null ? "du-data-on" : undefined} aria-haspopup="dialog" aria-expanded={anchor !== null} onClick={(event) => {
      const range = periodRange(value, now);
      setDraft(range ? [dayKey(range[0]), dayKey(range[1] - 1)] : [dayKey(addDays(now, -6)), today]);
      setAnchor(anchor ? null : event.currentTarget);
    }}>{custom ? `${formatDate(value.from, "day", w.locale)} – ${formatDate(value.to, "day", w.locale)}` : w.customPeriod}</Button>
    {anchor && <Float anchor={anchor} onClose={() => setAnchor(null)} label={w.customPeriod} align="end" width={260}>
      <form className="du-data-rule" onSubmit={(event) => { event.preventDefault(); if (ready) { onChange({ from: draft[0]!, to: draft[1]! }); setAnchor(null); } }}>
        <div className="du-data-pair">{([0, 1] as const).map((end) => <MiniField key={end} label={end ? w.to : w.from}>{(id) => <DayValue id={id} value={draft[end]} min={end ? draft[0] : null} onChange={(day) => setDraft((old) => end ? [old[0], day] : [day, old[1]])} />}</MiniField>)}</div>
        <Button size="sm" variant="solid" type="submit" disabled={!ready}>{w.apply}</Button>
      </form>
    </Float>}
  </span>;
}
