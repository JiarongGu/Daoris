/*
  排期：一行一个人（或组、机器），一格一天。横着拖改日期，竖着拖换人，两头拖改长短，空白处拖出新的一段。
  还没排的放在下面，拖上去就排好了。
*/
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useCalendarWords } from "./words.ts";
import { Chip } from "../foundation/Chip.tsx";
import { RangeInput } from "../foundation/Input.tsx";
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { Icon } from "../foundation/Icon.tsx";
import { Button } from "../foundation/Button.tsx";
import {
  addDays, datePart, dayNumber, diffDays, eachDate, formatDate, formatMonth, formatRange, fromDayNumber, isoWeek, isWeekend, monthOf, weekdayName, weekdayOf,
  type DateRange, type DateText,
} from "./core/dates.ts";
import type { EventHue } from "./core/events.ts";
import { laneCount, layoutLanes } from "./core/layout.ts";
import type { DayMark } from "./core/lunar.ts";
import { isComposing, trackPointer, useControlled } from "./parts/hooks.ts";
import { dismissedJustNow, Popover } from "./parts/Popover.tsx";
import { useCalendarSettings, useToday } from "./parts/Settings.tsx";
import type { Resource } from "./scheduler/Shared.tsx";
import "./styles/base.css";
import "./styles/schedule.css";
import { Segments } from "../foundation/Segments.tsx";
import "./styles/planning.css";

export type TimelineItem = {
  id: string;
  title: string;
  /** 在哪一行。没有行也没有日期的，算还没排 */
  resource?: string;
  start?: DateText;
  /** 包含这一天 */
  end?: DateText;
  hue?: EventHue;
  /** 0 到 1 */
  progress?: number;
  /** 要等这些完成才能开始 */
  after?: string[];
  /** 还没排的打算做几天，默认 3 */
  days?: number;
  tentative?: boolean;
  locked?: boolean;
  note?: string;
};

export type TimelineRow = Resource & { /** 同时能做几件，超出时提示，默认 1 */ capacity?: number };
export type TimelineZoom = "day" | "week" | "month";

export type TimelineChange =
  | { kind: "create"; item: TimelineItem }
  | { kind: "update"; before: TimelineItem; item: TimelineItem }
  | { kind: "remove"; before: TimelineItem };

export function applyTimelineChange(items: readonly TimelineItem[], change: TimelineChange): TimelineItem[] {
  if (change.kind === "create") return [...items, change.item];
  if (change.kind === "remove") return items.filter((item) => item.id !== change.before.id).map((item) => (item.after?.includes(change.before.id) ? { ...item, after: item.after.filter((id) => id !== change.before.id) } : item));
  return items.map((item) => (item.id === change.before.id ? change.item : item));
}

type Placed = TimelineItem & { resource: string; start: DateText; end: DateText };
const isPlaced = (item: TimelineItem): item is Placed => !!item.resource && !!item.start && !!item.end;

/** 前一件还没完，后一件就开始了。返回被抢先的那几件。 */
export function brokenLinks(item: TimelineItem, items: readonly TimelineItem[]): TimelineItem[] {
  if (!item.start || !item.after?.length) return [];
  return item.after.flatMap((id) => { const before = items.find((other) => other.id === id); return before?.end && before.end >= item.start! ? [before] : []; });
}

/** 某一行同时做的事超出能力的日子。 */
export function overloadedDays(row: TimelineRow, items: readonly TimelineItem[]): DateText[] {
  const counts = new Map<DateText, number>();
  for (const item of items) if (isPlaced(item) && item.resource === row.id && !item.tentative) for (const date of eachDate(item)) counts.set(date, (counts.get(date) ?? 0) + 1);
  return [...counts].filter(([, count]) => count > (row.capacity ?? 1)).map(([date]) => date).sort();
}

export type ScheduleTimelineProps = {
  rows: readonly TimelineRow[];
  items: readonly TimelineItem[];
  onChange?: (change: TimelineChange) => void;
  /** 能看到的整段日期，默认是今天前两周到后十周 */
  range?: DateRange;
  zoom?: TimelineZoom;
  defaultZoom?: TimelineZoom;
  onZoomChange?: (zoom: TimelineZoom) => void;
  onOpen?: (item: TimelineItem) => void;
  /** 点开一段时浮层里放什么。不写就用自带的说明 */
  renderDetails?: (item: TimelineItem, close: () => void) => ReactNode;
  marks?: readonly DayMark[];
  readOnly?: boolean;
  actions?: ReactNode;
  label?: string;
  empty?: string;
} & Pick<RootProps, "className">;

const WIDTHS: Record<TimelineZoom, number> = { day: 44, week: 24, month: 9 };
const LANE = 30;
const PAD = 6;
const STEPS: Record<string, [number, number]> = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };

type Ghost = { id: string | null; resource: string; first: number; last: number; title: string; hue?: EventHue };

let made = 0;

export function ScheduleTimeline(props: ScheduleTimelineProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const today = useToday();
  const { rows, items, onChange, onOpen, renderDetails, marks = settings.marks, actions, label = w.plan, empty = w.noOneToPlan } = props;
  const readOnly = props.readOnly || !onChange;
  const [zoom, setZoom] = useControlled<TimelineZoom>(props.zoom, props.defaultZoom ?? "week", props.onZoomChange);
  const width = WIDTHS[zoom];
  const range = useMemo(() => props.range ?? { start: addDays(today, -14), end: addDays(today, 70) }, [props.range?.start, props.range?.end, today]);
  const origin = dayNumber(range.start);
  const dates = useMemo(() => eachDate(range), [range]);
  const scroller = useRef<HTMLDivElement>(null);
  const plot = useRef<HTMLDivElement>(null);
  const [ghost, setGhost] = useState<Ghost | null>(null);
  const [open, setOpen] = useState<string | null>(null);
  const [spoken, setSpoken] = useState("");
  const markOf = useMemo(() => new Map(marks.map((mark) => [mark.date, mark])), [marks]);

  const layout = useMemo(() => {
    let top = 0;
    const placed = rows.map((row) => {
      const own = items.filter(isPlaced).filter((item) => item.resource === row.id && item.end >= range.start && item.start <= range.end)
        .map((item) => ({ key: item.id, item, first: dayNumber(item.start) - origin, last: dayNumber(item.end) - origin }));
      const lanes = layoutLanes(own);
      const height = Math.max(1, laneCount(lanes)) * LANE + PAD * 2;
      const result = { row, own, lanes, top, height, over: new Set(overloadedDays(row, items)) };
      top += height;
      return result;
    });
    return { placed, height: top };
  }, [rows, items, range, origin]);
  const waiting = items.filter((item) => !isPlaced(item));

  const showDay = useCallback((date: DateText, smooth = false) => {
    const node = scroller.current;
    if (node) node.scrollTo({ left: (dayNumber(date) - origin) * width - node.clientWidth / 4, behavior: smooth ? "smooth" : "instant" });
  }, [origin, width]);
  useLayoutEffect(() => { showDay(today); }, [showDay, today]);

  /* ---------- 指针 ---------- */

  const locate = (x: number, y: number) => {
    const box = plot.current!.getBoundingClientRect();
    const at = y - box.top;
    const found = layout.placed.find((row) => at >= row.top && at < row.top + row.height) ?? layout.placed[at < 0 ? 0 : layout.placed.length - 1];
    return { day: Math.max(0, Math.min(dates.length - 1, Math.floor((x - box.left) / width))), resource: found.row.id, inside: x >= scroller.current!.getBoundingClientRect().left && at >= 0 && at < layout.height };
  };
  const place = (item: TimelineItem, target: Ghost): TimelineItem => ({ ...item, resource: target.resource, start: fromDayNumber(origin + target.first), end: fromDayNumber(origin + target.last) });
  const describe = (target: Ghost) => `${rows.find((row) => row.id === target.resource)?.name ?? ""}，${formatRange(w, { start: fromDayNumber(origin + target.first), end: fromDayNumber(origin + target.last) })}`;
  const commit = (item: TimelineItem, target: Ghost) => {
    onChange?.({ kind: "update", before: item, item: place(item, target) });
    setSpoken(`${item.title}，${describe(target)}`);
  };

  const drag = (event: PointerEvent, item: Placed, side?: "start" | "end") => {
    if (event.button !== 0) return;
    event.stopPropagation();
    const start = locate(event.clientX, event.clientY);
    const base: Ghost = { id: item.id, resource: item.resource, first: dayNumber(item.start) - origin, last: dayNumber(item.end) - origin, title: item.title, hue: item.hue };
    const fixed = readOnly || item.locked;
    let last = base;
    trackPointer(event.nativeEvent, {
      scroller: scroller.current,
      onStart: () => setOpen(null),
      onMove: ({ x, y }) => {
        if (fixed) return;
        const point = locate(x, y);
        const shift = point.day - start.day;
        last = side === "start" ? { ...base, first: Math.min(base.last, base.first + shift) }
          : side === "end" ? { ...base, last: Math.max(base.first, base.last + shift) }
            : { ...base, resource: point.resource, first: base.first + shift, last: base.last + shift };
        setGhost(last);
      },
      onEnd: (moved) => {
        setGhost(null);
        if (!moved) { if (!side) show(item); return; }
        if (last.first !== base.first || last.last !== base.last || last.resource !== base.resource) commit(item, last);
      },
      onCancel: () => setGhost(null),
    });
  };
  const create = (event: PointerEvent) => {
    if (event.button !== 0 || readOnly || dismissedJustNow()) return;
    const start = locate(event.clientX, event.clientY);
    let last: Ghost = { id: null, resource: start.resource, first: start.day, last: start.day, title: w.newPart };
    trackPointer(event.nativeEvent, {
      scroller: scroller.current,
      onMove: ({ x, y }) => { const { day } = locate(x, y); last = { ...last, first: Math.min(start.day, day), last: Math.max(start.day, day) }; setGhost(last); },
      onEnd: (moved) => {
        setGhost(null);
        // 只点一下不新建，横向的格子太小，误触太多。
        if (!moved) return;
        made += 1;
        const item = place({ id: `timeline-${Date.now().toString(36)}-${made}`, title: w.newPart }, last);
        onChange?.({ kind: "create", item });
        setOpen(item.id);
      },
      onCancel: () => setGhost(null),
    });
  };
  const schedule = (event: PointerEvent, item: TimelineItem) => {
    if (event.button !== 0 || readOnly) return;
    const days = Math.max(1, item.days ?? 3);
    let last: Ghost | null = null;
    trackPointer(event.nativeEvent, {
      scroller: scroller.current,
      onMove: ({ x, y }) => {
        const point = locate(x, y);
        last = point.inside ? { id: null, resource: point.resource, first: point.day, last: point.day + days - 1, title: item.title, hue: item.hue } : null;
        setGhost(last);
      },
      onEnd: (moved) => { setGhost(null); if (moved && last) commit(item, last); else if (!moved) show(item); },
      onCancel: () => setGhost(null),
    });
  };
  const show = (item: TimelineItem) => { onOpen?.(item); if (!onOpen || renderDetails) setOpen(item.id); };

  /* ---------- 键盘 ---------- */

  const onItemKey = (event: KeyboardEvent, item: TimelineItem) => {
    if (isComposing(event)) return;
    if (event.key === "Enter" || event.key === " ") { event.preventDefault(); show(item); return; }
    if ((event.key === "Delete" || event.key === "Backspace") && !readOnly && !item.locked) {
      event.preventDefault();
      onChange?.({ kind: "remove", before: item });
      setSpoken(w.deleted(item.title));
      return;
    }
    const step = STEPS[event.key];
    if (!step || readOnly || item.locked) return;
    if (!event.altKey) return;
    event.preventDefault();
    if (!isPlaced(item)) {
      // 还没排的，按 Alt 加方向键就从今天排到第一行。
      const first = Math.max(0, dayNumber(today) - origin);
      if (rows[0]) commit(item, { id: item.id, resource: rows[0].id, first, last: first + Math.max(1, item.days ?? 3) - 1, title: item.title });
      return;
    }
    const at = rows.findIndex((row) => row.id === item.resource);
    const first = dayNumber(item.start) - origin;
    const last = dayNumber(item.end) - origin;
    const target: Ghost = {
      id: item.id, title: item.title, resource: rows[Math.max(0, Math.min(rows.length - 1, at + step[1]))].id,
      first: event.shiftKey ? first : first + step[0], last: Math.max(first, last + step[0]),
    };
    commit(item, target);
    focusNext.current = item.id;
  };
  // 换行之后节点重建，焦点跟过去。
  const focusNext = useRef<string | null>(null);
  useEffect(() => {
    if (!focusNext.current) return;
    scroller.current?.querySelector<HTMLElement>(`[data-item="${CSS.escape(focusNext.current)}"]`)?.focus({ preventScroll: true });
    focusNext.current = null;
  }, [items]);

  /* ---------- 画出来 ---------- */

  const months = useMemo(() => {
    const groups: { month: string; days: number }[] = [];
    for (const date of dates) { const last = groups[groups.length - 1]; if (last?.month === monthOf(date)) last.days += 1; else groups.push({ month: monthOf(date), days: 1 }); }
    return groups;
  }, [dates]);
  const links = useMemo(() => {
    const spots = new Map(layout.placed.flatMap((row) => row.own.map(({ key, item, first, last }) => [key, { item, first, last, y: row.top + PAD + row.lanes.get(key)! * LANE + (LANE - 6) / 2 }] as const)));
    return [...spots.values()].flatMap((to) => (to.item.after ?? []).flatMap((id) => {
      const from = spots.get(id);
      if (!from) return [];
      const x1 = (from.last + 1) * width - 2;
      const x2 = to.first * width + 2;
      const middle = x2 - x1 > 16 ? x2 - 8 : x1 + 8;
      const bend = (from.y + to.y) / 2;
      const path = x2 - x1 > 16 ? `M${x1} ${from.y}H${middle}V${to.y}H${x2}` : `M${x1} ${from.y}H${middle}V${bend}H${x2 - 8}V${to.y}H${x2}`;
      return [{ key: `${id}-${to.item.id}`, path, x: x2, y: to.y, broken: from.item.end >= to.item.start }];
    }));
  }, [layout, width]);
  const current = items.find((item) => item.id === open);
  const style = { "--_day": `${width}px`, "--_days": dates.length } as CSSProperties;

  if (!rows.length) return <p className={cx("du-calendar-empty", props.className)}>{empty}</p>;
  return (
    <div className={cx("du-calendar-timeline", props.className)} role="region" aria-label={label} data-zoom={zoom} data-dragging={ghost ? "" : undefined}>
      <div className="du-calendar-toolbar">
        <Button size="sm" onClick={() => showDay(today, true)}>{w.today}</Button>
        <strong className="du-calendar-timeline-range">{formatRange(w, range)}</strong>
        <span className="du-calendar-toolbar-end">
          <Segments label={w.zoom} value={zoom} onChange={setZoom} size="md" options={[{ value: "day", label: w.day }, { value: "week", label: w.week }, { value: "month", label: w.month }]} />
          {actions}
        </span>
      </div>
      <div ref={scroller} className="du-calendar-timeline-scroll" style={style}>
        <div className="du-calendar-timeline-inner">
          <div className="du-calendar-timeline-corner" />
          <div className="du-calendar-timeline-head" aria-hidden="true">
            <div>{months.map(({ month, days }) => <span key={month} style={{ width: days * width }}><b>{days * width > 60 ? formatMonth(w, month) : ""}</b></span>)}</div>
            <div>
              {dates.map((date) => {
                const start = weekdayOf(date) === settings.weekStart;
                const mark = markOf.get(date);
                return (
                  <span key={date} data-today={date === today ? "" : undefined} data-off={isOff(date, mark) ? "" : undefined} data-week={start ? "" : undefined} title={`${formatDate(w, date, "full")}${mark?.name ? `，${mark.name}` : ""}`}>
                    {zoom === "day" ? <>{datePart(date).day}<i>{mark ? (mark.kind === "rest" ? w.off : w.on) : weekdayName(w, weekdayOf(date), "narrow")}</i></> : zoom === "week" ? datePart(date).day : start ? <em>{isoWeek(date).week}{" "}{w.week}</em> : null}
                  </span>
                );
              })}
            </div>
          </div>
          <div className="du-calendar-timeline-names">
            {layout.placed.map(({ row, own, height, over }) => (
              <div key={row.id} style={{ height }}>
                <strong>{row.name}</strong>
                <span data-tone={over.size ? "danger" : undefined}>{over.size ? w.daysTooFull(over.size) : row.note ?? (own.length ? w.items(own.length) : w.emptyRow)}</span>
              </div>
            ))}
          </div>
          <div ref={plot} className="du-calendar-timeline-plot" style={{ height: layout.height }} onPointerDown={create}>
            {dates.map((date, index) => (isOff(date, markOf.get(date)) || date === today || weekdayOf(date) === settings.weekStart) && (
              <span key={date} className="du-calendar-timeline-day" style={{ left: index * width }} data-off={isOff(date, markOf.get(date)) ? "" : undefined} data-today={date === today ? "" : undefined} data-week={weekdayOf(date) === settings.weekStart ? "" : undefined} />
            ))}
            {layout.placed.map(({ row, top, height, over }) => (
              <div key={row.id} className="du-calendar-timeline-row" style={{ top, height }}>
                {[...over].map((date) => { const at = dayNumber(date) - origin; return at >= 0 && at < dates.length && <span key={date} className="du-calendar-timeline-over" style={{ left: at * width }} />; })}
              </div>
            ))}
            <svg className="du-calendar-timeline-links" width={dates.length * width} height={layout.height} aria-hidden="true">
              {links.map((link) => <g key={link.key} data-broken={link.broken ? "" : undefined}><path d={link.path} /><path d={`M${link.x - 4} ${link.y - 3.5}L${link.x} ${link.y}L${link.x - 4} ${link.y + 3.5}`} /></g>)}
            </svg>
            {layout.placed.flatMap(({ own, lanes, top }) => own.map(({ key, item, first, last }) => {
              const from = Math.max(0, first);
              const to = Math.min(dates.length - 1, last);
              const broken = brokenLinks(item, items);
              const size = (to - from + 1) * width - 3;
              return (
                <div key={key} role="button" tabIndex={0} data-item={key} data-hue={item.hue} className="du-calendar-bar" data-dragging={ghost?.id === key ? "" : undefined} data-active={open === key ? "" : undefined}
                  data-tentative={item.tentative ? "" : undefined} data-before={first < 0 ? "" : undefined} data-after={last >= dates.length ? "" : undefined} data-movable={!readOnly && !item.locked ? "" : undefined}
                  aria-label={[item.title, formatRange(w, item), item.progress !== undefined && w.donePart(Math.round(item.progress * 100)), item.tentative && w.tentative, broken.length && w.startsBefore(w.list(broken.map((other) => other.title)))].filter(Boolean).join("，")}
                  title={w.titleRangeDays(item.title, formatRange(w, item), diffDays(item.start, item.end) + 1)} style={{ left: from * width + 1, width: size, top: top + PAD + lanes.get(key)! * LANE }}
                  onPointerDown={(event) => drag(event, item)} onKeyDown={(event) => onItemKey(event, item)}>
                  {item.progress !== undefined && <span className="du-calendar-bar-progress" style={{ width: `${Math.max(0, Math.min(1, item.progress)) * 100}%` }} />}
                  <span className="du-calendar-bar-title" data-outside={size < 48 ? "" : undefined}>{broken.length > 0 && <Icon name="warning" size="xs" />}{item.title}</span>
                  {!readOnly && !item.locked && <><span className="du-calendar-event-grip" data-side="start" onPointerDown={(event) => drag(event, item, "start")} /><span className="du-calendar-event-grip" data-side="end" onPointerDown={(event) => drag(event, item, "end")} /></>}
                </div>
              );
            }))}
            {ghost && (() => {
              const row = layout.placed.find((item) => item.row.id === ghost.resource)!;
              const lane = ghost.id && row.lanes.has(ghost.id) ? row.lanes.get(ghost.id)! : 0;
              return <div className="du-calendar-bar du-calendar-ghost" data-hue={ghost.hue} style={{ left: ghost.first * width + 1, width: (ghost.last - ghost.first + 1) * width - 3, top: row.top + PAD + lane * LANE }}>
                <span className="du-calendar-bar-title">{ghost.last - ghost.first + 1}{" "}{w.daysFrom(formatDate(w, fromDayNumber(origin + ghost.first), "short"))}</span></div>;
            })()}
          </div>
        </div>
      </div>
      {waiting.length > 0 && (
        <div className="du-calendar-timeline-waiting">
          <span className="du-calendar-caption">{w.unplanned}</span>
          <span className="du-calendar-chips">
            {waiting.map((item) => (
              <Chip key={item.id} size="xs" data-item={item.id} data-hue={item.hue} data-draggable={readOnly ? undefined : ""} title={readOnly ? undefined : w.dragToRow}
                onPointerDown={(event) => schedule(event, item)} onKeyDown={(event) => onItemKey(event, item)} onClick={() => { if (readOnly) show(item); }}>{item.title}<span>{item.days ?? 3}{" "}{w.days}</span></Chip>
            ))}
          </span>
        </div>
      )}
      <Popover key={open ?? "none"} open={!!current} anchor={() => scroller.current?.parentElement?.querySelector(`[data-item="${CSS.escape(open ?? "")}"]`)} onClose={() => setOpen(null)} label={current?.title ?? ""}>
        {current && (renderDetails?.(current, () => setOpen(null)) ?? (
          <TimelineDetails item={current} items={items} rows={rows} readOnly={readOnly || !!current.locked} onClose={() => setOpen(null)}
            onChange={(item) => onChange?.({ kind: "update", before: current, item })} onRemove={() => { setOpen(null); onChange?.({ kind: "remove", before: current }); }} />
        ))}
      </Popover>
      <span className="du-foundation-hidden" role="status">{spoken}</span>
    </div>
  );
}

const isOff = (date: DateText, mark: DayMark | undefined) => (mark ? mark.kind === "rest" : isWeekend(date));

function TimelineDetails({ item, items, rows, readOnly, onChange, onRemove, onClose }: {
  item: TimelineItem; items: readonly TimelineItem[]; rows: readonly TimelineRow[]; readOnly: boolean; onChange: (item: TimelineItem) => void; onRemove: () => void; onClose: () => void;
}) {
  const w = useCalendarWords();
  const [title, setTitle] = useState(item.title);
  const broken = brokenLinks(item, items);
  const save = () => { const next = title.trim(); if (next && next !== item.title) onChange({ ...item, title: next }); else setTitle(item.title); };
  return (
    <div className="du-calendar-timeline-details" data-hue={item.hue}>
      {readOnly ? <strong>{item.title}</strong> : (
        <input data-autofocus="" className="du-calendar-editor-title" aria-label={w.name} value={title} onChange={(event) => setTitle(event.target.value)} onBlur={save}
          onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); save(); onClose(); } }} />
      )}
      <p>{item.start && item.end ? w.spanDays(formatRange(w, { start: item.start, end: item.end }), diffDays(item.start, item.end) + 1) : w.unplannedDays(item.days ?? 3)}</p>
      {item.resource && <p>{rows.find((row) => row.id === item.resource)?.name}</p>}
      {broken.length > 0 && <p data-tone="danger"><Icon name="warning" size="sm" />{w.mustWait(w.list(broken.map((other) => `“${other.title}”`)))}</p>}
      {item.note && <p>{item.note}</p>}
      {!readOnly && item.progress !== undefined && (
        <label className="du-calendar-timeline-progress">{w.complete}<RangeInput min={0} max={100} step={5} value={Math.round(item.progress * 100)} onChange={(next) => onChange({ ...item, progress: next / 100 })} /><span>{Math.round(item.progress * 100)}%</span></label>
      )}
      {!readOnly && <footer>{item.resource && <Button size="sm" onClick={() => { onClose(); onChange({ ...item, resource: undefined, start: undefined, end: undefined, days: item.start && item.end ? diffDays(item.start, item.end) + 1 : item.days }); }}>{w.unplan}</Button>}
        <Button size="sm" tone="danger" onClick={onRemove}>{w.delete}</Button></footer>}
    </div>
  );
}
