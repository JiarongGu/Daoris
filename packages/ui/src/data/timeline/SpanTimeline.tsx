import { useEffect, useId, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { toTime, type Moment } from "../../foundation/format.ts";
import { Icon } from "../../foundation/icon.tsx";
import { useControlled, useLatest } from "../../foundation/hooks.ts";
import { cx, isComposing, type Tone } from "../../foundation/utils.ts";
import { useChartWidth, ChartTip } from "../chart/frame.tsx";
import { Say } from "../core/controls.tsx";
import { followPointer } from "../core/drag.ts";
import { formatDate, formatDuration } from "../core/format.ts";
import { colorOf, toneColor, type DataColor } from "../core/palette.ts";
import { linear, textWidth, timeTicks } from "../core/scale.ts";
import { useDataWords } from "../core/words.tsx";
import { DataNotice } from "../state/DataNotice.tsx";
import "../styles/base.css";
import "../styles/table.css";
import "../styles/timeline.css";

export interface Span {
  key: string;
  name: string;
  start: Moment;
  /** 不给就是还在进行，画到现在。 */
  end?: Moment | null;
  /** 属于哪一段之下，排成可收起的层级。 */
  parent?: string;
  note?: ReactNode;
  /** 条旁边写什么，默认写持续了多久。朗读时也说它。 */
  text?: string;
  color?: DataColor;
  tone?: Tone;
  /** 中途发生的事。 */
  marks?: readonly { at: Moment; label: string; tone?: Tone }[];
}

export interface SpanTimelineProps {
  label: string;
  spans: readonly Span[];
  now?: Moment;
  height?: number;
  /** 左侧名字一栏多宽。窄处会自动收窄。 */
  nameWidth?: number;
  current?: string | null;
  onSpanOpen?: (key: string) => void;
  /** 看到的时间窗，毫秒。 */
  window?: readonly [number, number] | null;
  onWindowChange?: (window: readonly [number, number] | null) => void;
  defaultClosed?: ReadonlySet<string>;
  className?: string;
}

interface Row { span: Span; depth: number; start: number; end: number; live: boolean; kids: number; color: string }
const line = 30;

/**
 * 一段段持续的事并排看：谁先谁后，哪里在等，哪里最久。
 * Ctrl 加滚轮或加减键缩放，拖动平移，下方总览里拖动选窗；上下键换行，左右键收起展开。
 */
export function SpanTimeline({ label, spans, now = Date.now(), height = 320, nameWidth = 200, current, onSpanOpen, window: givenWindow, onWindowChange, defaultClosed, className }: SpanTimelineProps) {
  const w = useDataWords(), uid = useId();
  const [width, measure] = useChartWidth();
  const scroller = useRef<HTMLDivElement>(null);
  const dragged = useRef(false);
  const [closed, setClosed] = useState<ReadonlySet<string>>(defaultClosed ?? new Set());
  const [view, setView] = useControlled<readonly [number, number] | null>(givenWindow, null, onWindowChange);
  const [active, setActive] = useState<string | null>(null);
  const [tip, setTip] = useState<{ row: Row; x: number; y: number } | null>(null);
  const [said, say] = useState("");
  const at = toTime(now);

  const { rows, whole } = useMemo(() => {
    const kids = new Map<string | undefined, Span[]>(), known = new Set(spans.map((span) => span.key));
    for (const span of spans) { const parent = span.parent && known.has(span.parent) ? span.parent : undefined; const list = kids.get(parent); if (list) list.push(span); else kids.set(parent, [span]); }
    const list: Row[] = [];
    let low = Infinity, high = -Infinity;
    for (const span of spans) { low = Math.min(low, toTime(span.start)); high = Math.max(high, span.end === undefined || span.end === null ? at : toTime(span.end)); }
    const walk = (parent: string | undefined, depth: number, inherited?: string) => (kids.get(parent) ?? []).sort((a, b) => toTime(a.start) - toTime(b.start)).forEach((span, index) => {
      const live = span.end === undefined || span.end === null;
      const color = span.tone ? toneColor(span.tone) : span.color !== undefined ? colorOf(span.color) : inherited ?? colorOf(undefined, index);
      list.push({ span, depth, start: toTime(span.start), end: live ? at : toTime(span.end!), live, kids: kids.get(span.key)?.length ?? 0, color });
      if (!closed.has(span.key)) walk(span.key, depth + 1, color);
    });
    walk(undefined, 0);
    const pad = Math.max(1, (high - low) * 0.02);
    return { rows: list, whole: [low - pad, high + pad] as const };
  }, [spans, closed, at]);

  const names = width < 480 ? Math.min(nameWidth, 116) : Math.min(nameWidth, width * 0.38);
  const room = Math.max(1, width - names - 12);
  const seen = view ?? whole;
  const xs = linear(seen, [0, room]);
  const least = Math.max(20, (whole[1] - whole[0]) / 4000);
  const bound = (from: number, to: number): readonly [number, number] | null => {
    const size = Math.min(whole[1] - whole[0], Math.max(least, to - from));
    if (size >= (whole[1] - whole[0]) * 0.999) return null;
    const start = Math.min(whole[1] - size, Math.max(whole[0], from));
    return [start, start + size];
  };
  const zoom = (factor: number, around = 0.5) => { const size = (seen[1] - seen[0]) * factor, middle = seen[0] + (seen[1] - seen[0]) * around; setView(bound(middle - size * around, middle + size * (1 - around))); };
  const slide = (share: number) => { const shift = (seen[1] - seen[0]) * share; setView(bound(seen[0] + shift, seen[1] + shift)); };

  // 浏览器默认把 Ctrl 加滚轮当整页缩放，要拦下来只能挂非被动监听。
  const wheel = useLatest((event: WheelEvent) => {
    const box = scroller.current?.getBoundingClientRect();
    if (!box) return;
    if (event.ctrlKey || event.metaKey) { event.preventDefault(); zoom(Math.exp(Math.max(-60, Math.min(60, event.deltaY)) * 0.006), Math.min(1, Math.max(0, (event.clientX - box.left - names) / room))); }
    else if (view && (event.shiftKey || Math.abs(event.deltaX) > Math.abs(event.deltaY))) { event.preventDefault(); slide((event.deltaX || event.deltaY) / room); }
  });
  const blank = spans.length === 0;
  useEffect(() => {
    const node = scroller.current;
    if (!node) return;
    node.addEventListener("wheel", wheel, { passive: false });
    return () => node.removeEventListener("wheel", wheel);
  }, [wheel, blank]);

  const pan = (event: PointerEvent<HTMLElement>) => {
    if (event.button !== 0 || !view || (event.target as Element).closest("button, [data-names]")) return;
    const from = event.clientX, first = view;
    followPointer(event, {
      slack: 4,
      onMove: (next) => { const shift = ((from - next.clientX) / room) * (first[1] - first[0]); setTip(null); dragged.current = true; setView(bound(first[0] + shift, first[1] + shift)); },
      // 拖完松手会跟着一次点击，那一次不算选中。
      onEnd: () => setTimeout(() => { dragged.current = false; }),
    });
  };
  const brush = (event: PointerEvent<HTMLElement>) => {
    if (event.button !== 0) return;
    event.preventDefault();
    const target = event.currentTarget, box = target.getBoundingClientRect(), scale = linear(whole, [box.left, box.right]);
    const start = scale.from(event.clientX), first = view, inside = first && start >= first[0] && start <= first[1];
    target.setPointerCapture(event.pointerId);
    const move = (next: globalThis.PointerEvent) => {
      const value = scale.from(next.clientX);
      if (inside) setView(bound(first[0] + value - start, first[1] + value - start));
      else if (Math.abs(next.clientX - event.clientX) > 3) setView(bound(Math.min(start, value), Math.max(start, value)));
    };
    const up = () => { target.removeEventListener("pointermove", move); target.removeEventListener("lostpointercapture", up); };
    target.addEventListener("pointermove", move); target.addEventListener("lostpointercapture", up);
  };

  const lasting = (row: Row) => formatDuration(row.end - row.start, w.locale);
  const toggle = (key: string) => setClosed((old) => { const next = new Set(old); if (!next.delete(key)) next.add(key); return next; });
  const go = (index: number) => {
    const row = rows[Math.max(0, Math.min(rows.length - 1, index))], node = scroller.current;
    if (!row || !node) return;
    setActive(row.span.key);
    say(`${row.span.name}，${formatDate(row.start, "second", w.locale)}，${row.span.text ?? lasting(row)}${row.live ? `，${w.running}` : ""}`);
    const top = rows.indexOf(row) * line;
    if (top < node.scrollTop) node.scrollTop = top; else if (top + line * 2 > node.scrollTop + node.clientHeight) node.scrollTop = top + line * 2 - node.clientHeight;
  };
  const keyed = (event: KeyboardEvent<HTMLElement>) => {
    if (isComposing(event) || event.target !== event.currentTarget) return;
    const index = rows.findIndex((row) => row.span.key === active), row = rows[index];
    const run = (work: () => void) => { event.preventDefault(); work(); };
    switch (event.key) {
      case "ArrowDown": run(() => go(index + 1)); break;
      case "ArrowUp": run(() => go(Math.max(0, index - 1))); break;
      case "Home": run(() => go(0)); break;
      case "End": run(() => go(rows.length - 1)); break;
      case "ArrowLeft": case "ArrowRight": run(() => {
        const left = event.key === "ArrowLeft";
        if (event.shiftKey) slide(left ? -0.2 : 0.2);
        else if (row?.kids && closed.has(row.span.key) !== left) toggle(row.span.key);
        else if (left && row?.span.parent) go(rows.findIndex((one) => one.span.key === row.span.parent));
      }); break;
      case "+": case "=": run(() => zoom(0.6)); break;
      case "-": run(() => zoom(1 / 0.6)); break;
      case "0": run(() => setView(null)); break;
      case "Enter": if (row && onSpanOpen) run(() => onSpanOpen(row.span.key)); break;
      case "Escape": if (view) run(() => { event.stopPropagation(); setView(null); }); break;
    }
  };

  if (blank) return <DataNotice kind="empty" small />;
  const { ticks, step } = timeTicks(seen[0], seen[1], Math.max(2, Math.floor(room / 88)));
  const relative = seen[1] - seen[0] < 5000;
  const tickText = (tick: number) => relative ? formatDuration(tick - whole[0], w.locale) : step < 60_000 ? formatDate(tick, "second", w.locale) : step < 86_400_000 ? formatDate(tick, "time", w.locale) : formatDate(tick, "day", w.locale);
  const mini = linear(whole, [0, 100]);
  const inView = (row: Row) => row.end >= seen[0] && row.start <= seen[1];
  return <div ref={measure} className={cx("du-data-spans", className)}>
    <div className="du-data-spans-head"><span style={{ width: names }}>{formatDuration(seen[1] - seen[0], w.locale)}</span>
      <svg width={room} height={26} aria-hidden="true">{ticks.map((tick) => { const x = xs.to(tick), text = tickText(tick); return x + textWidth(text, 11) > room - 76 ? null : <text key={tick} x={x + 4} y={17}>{text}</text>; })}</svg>
      <span className="du-data-spans-zoom"><IconButton size="xs" icon="minus" label={w.zoomOut} shortcut="-" disabled={!view} onClick={() => zoom(1 / 0.6)} /><IconButton size="xs" icon="plus" label={w.zoomIn} shortcut="+" onClick={() => zoom(0.6)} /><IconButton size="xs" icon="expand" label={w.zoomFit} shortcut="0" disabled={!view} onClick={() => setView(null)} /></span>
    </div>
    <div ref={scroller} className="du-data-spans-scroll" style={{ maxHeight: height }} tabIndex={0} role="tree" aria-label={label} aria-activedescendant={active !== null ? `${uid}-${rows.findIndex((row) => row.span.key === active)}` : undefined} data-zoomed={view ? "" : undefined}
      onKeyDown={keyed} onPointerDown={pan} onPointerLeave={() => setTip(null)}>
      <div className="du-data-spans-grid" aria-hidden="true" style={{ left: names, width: room, height: rows.length * line }}>{ticks.map((tick) => <i key={tick} style={{ left: xs.to(tick) }} />)}{at >= seen[0] && at <= seen[1] && rows.some((row) => row.live) && <b style={{ left: xs.to(at) }} title={w.now} />}</div>
      {rows.map((row, index) => {
        const { span } = row, open = !closed.has(span.key), left = xs.to(Math.max(seen[0], row.start)), long = Math.max(3, xs.to(Math.min(seen[1], row.end)) - left);
        const text = span.text ?? lasting(row), wide = textWidth(text, 11) + 14, inside = long > wide, after = left + long + wide < room;
        return <div key={span.key} id={`${uid}-${index}`} className="du-data-span-row" role="treeitem" aria-level={row.depth + 1} aria-expanded={row.kids ? open : undefined} aria-selected={current === span.key} data-active={active === span.key || undefined} data-current={current === span.key || undefined} style={{ height: line }}
          onClick={(event) => { if (dragged.current || (event.target as Element).closest("button")) return; setActive(span.key); onSpanOpen?.(span.key); }}>
          <span className="du-data-span-name" data-names="" style={{ width: names, paddingInlineStart: 8 + row.depth * 16 }}>
            {row.kids ? <button type="button" className="du-data-fold" tabIndex={-1} aria-expanded={open} aria-label={open ? w.collapse : w.expand} onClick={() => toggle(span.key)}><Icon name="chevronRight" size="sm" /></button> : <span className="du-data-fold-space" />}
            <span className="du-data-cell-text" title={span.name}>{span.name}</span>
          </span>
          <span className="du-data-span-track" style={{ width: room }} onPointerMove={(event) => { const box = event.currentTarget.getBoundingClientRect(); setTip({ row, x: names + event.clientX - box.left, y: event.currentTarget.offsetTop - (scroller.current?.scrollTop ?? 0) }); }}>
            {inView(row) && <>
              <i className="du-data-span-bar" data-live={row.live || undefined} data-parent={row.kids > 0 || undefined} style={{ left, width: long, "--tint": row.color } as CSSProperties} />
              {(inside || after || left > wide) && <small data-in={inside || undefined} style={inside ? { left: left + 7 } : after ? { left: left + long + 6 } : { left: left - wide + 6 }}>{text}</small>}
            </>}
            {span.marks?.map((mark) => { const x = xs.to(toTime(mark.at)); return x < 0 || x > room ? null : <b key={mark.label + x} className="du-data-span-mark" title={mark.label} style={{ left: x, background: toneColor(mark.tone ?? "warning") }} />; })}
          </span>
        </div>;
      })}
    </div>
    {tip && <ChartTip x={tip.x} y={tip.y + 62} width={width} title={tip.row.span.name} note={tip.row.span.note} lines={[{ key: "start", name: w.from, value: formatDate(tip.row.start, "second", w.locale) }, { key: "end", name: w.to, value: tip.row.live ? w.running : formatDate(tip.row.end, "second", w.locale) }, { key: "long", name: w.spans, value: lasting(tip.row), strong: true }]} />}
    <div className="du-data-spans-mini" aria-hidden="true" style={{ marginInlineStart: names, width: room }} onPointerDown={brush} onDoubleClick={() => setView(null)}>
      {rows.filter((row) => row.depth < 2).slice(0, 40).map((row, index, all) => <i key={row.span.key} style={{ left: `${mini.to(row.start)}%`, width: `${Math.max(0.4, mini.to(row.end) - mini.to(row.start))}%`, top: 4 + (index / Math.max(1, all.length)) * 18, background: row.color }} />)}
      <span data-on={view ? "" : undefined} style={{ left: `${mini.to(seen[0])}%`, right: `${100 - mini.to(seen[1])}%` }} />
    </div>
    <Say>{said}</Say>
  </div>;
}
