import { useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Button } from "../../foundation/button.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { relativeTime } from "../../foundation/time.tsx";
import { toTime, daysBetween, type Moment } from "../../foundation/format.ts";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { cx, isComposing, type Tone } from "../../foundation/utils.ts";
import { dayKey, formatDate } from "../core/format.ts";
import { useDataWords } from "../core/words.tsx";
import { DataNotice } from "../state/DataNotice.tsx";
import "../styles/base.css";
import "../styles/timeline.css";

export interface TimelineEvent {
  key: string;
  at: Moment;
  title: ReactNode;
  /** 谁做的，写在标题前。 */
  actor?: ReactNode;
  note?: ReactNode;
  icon?: IconSource;
  tone?: Tone;
  /** 正在进行。 */
  live?: boolean;
  /** 改了哪几项，写成“原来 → 现在”。没有 to 就是清空了。 */
  changes?: readonly { field: string; from?: string; to?: string }[];
  /** 展开后才看的内容。 */
  detail?: ReactNode;
  /** 右侧的附加信息，如用时。 */
  meta?: ReactNode;
  /** 相邻且同一个 similar 的几条会折成一条。 */
  similar?: string;
}

export interface TimelineProps {
  label?: string;
  events: readonly TimelineEvent[];
  /** 新的在上，还是按发生先后往下。 */
  order?: "newest" | "oldest";
  /** 按日分组并让日期吸顶。 */
  byDay?: boolean;
  /** 时间写相对还是钟点。 */
  time?: "relative" | "clock";
  now?: Moment;
  size?: "sm" | "md";
  onEventOpen?: (key: string) => void;
  current?: string | null;
  /** 先露出几条，其余点开再看。 */
  most?: number;
  /** 更早的还没取。 */
  earlier?: { state: "idle" | "loading" | "error"; load: () => void };
  /** 日期吸在滚动容器顶端多远处。 */
  stickyTop?: number;
  empty?: ReactNode;
  className?: string;
}

type Line = { kind: "event"; event: TimelineEvent } | { kind: "fold"; key: string; events: TimelineEvent[] };

/** 连着三条以上相近的活动，只留第一条，其余折起来。 */
export function foldSimilar(events: readonly TimelineEvent[], open: ReadonlySet<string>): Line[] {
  const lines: Line[] = [];
  for (let at = 0; at < events.length;) {
    const event = events[at]!;
    let end = at + 1;
    while (event.similar && events[end]?.similar === event.similar) end++;
    lines.push({ kind: "event", event });
    const rest = events.slice(at + 1, end);
    if (rest.length > 1) { lines.push({ kind: "fold", key: event.key, events: rest }); if (open.has(event.key)) lines.push(...rest.map((item): Line => ({ kind: "event", event: item }))); }
    else lines.push(...rest.map((item): Line => ({ kind: "event", event: item })));
    at = end;
  }
  return lines;
}

/** 发生过的事，从上到下一条线。上下方向键逐条走，回车打开或展开。 */
export function Timeline({ label, events, order = "newest", byDay = true, time = "clock", now = Date.now(), size = "md", onEventOpen, current, most, earlier, stickyTop = 0, empty, className }: TimelineProps) {
  const w = useDataWords();
  const root = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState<ReadonlySet<string>>(new Set()), [all, setAll] = useState(false);
  const [unfolded, setUnfolded] = useState<ReadonlySet<string>>(new Set());
  const flip = (set: ReadonlySet<string>, key: string) => { const next = new Set(set); if (!next.delete(key)) next.add(key); return next; };
  const cut = !all && most !== undefined && events.length > most;
  const days = useMemo(() => {
    const whole = [...events].sort((a, b) => (toTime(a.at) - toTime(b.at)) * (order === "newest" ? -1 : 1));
    const sorted = !cut ? whole : order === "newest" ? whole.slice(0, most) : whole.slice(-most!);
    if (!byDay) return [{ key: "", at: 0, lines: foldSimilar(sorted, unfolded) }];
    const groups = new Map<string, TimelineEvent[]>();
    for (const event of sorted) { const key = dayKey(event.at), list = groups.get(key); if (list) list.push(event); else groups.set(key, [event]); }
    return [...groups].map(([key, list]) => ({ key, at: toTime(list[0]!.at), lines: foldSimilar(list, unfolded) }));
  }, [events, order, byDay, unfolded, cut, most]);

  if (!events.length) return empty ?? <DataNotice kind="empty" small />;
  const dayName = (at: number) => { const gap = daysBetween(at, now); const date = formatDate(at, "weekday", w.locale); return gap === 0 ? `${w.today} · ${date}` : gap === 1 ? `${w.yesterday} · ${date}` : date; };
  const press = (event: TimelineEvent) => { if (onEventOpen) onEventOpen(event.key); else if (event.detail) setOpen(flip(open, event.key)); };
  const keyed = (event: KeyboardEvent<HTMLElement>) => {
    if (isComposing(event)) return;
    const step = event.key === "ArrowDown" ? 1 : event.key === "ArrowUp" ? -1 : 0;
    const stops = [...root.current?.querySelectorAll<HTMLElement>("[data-stop]") ?? []], at = stops.indexOf(document.activeElement as HTMLElement);
    const next = step && at >= 0 ? stops[at + step] : event.key === "Home" && at >= 0 ? stops[0] : event.key === "End" && at >= 0 ? stops.at(-1) : undefined;
    if (!next) return;
    event.preventDefault();
    next.focus();
  };
  const older = cut ? <div className="du-data-timeline-earlier"><Button size="xs" variant="ghost" icon="chevronDown" onClick={() => setAll(true)}>{w.showMore(events.length - most!)}</Button></div> : earlier && <div className="du-data-timeline-earlier">{earlier.state === "loading" ? <><Spinner />{w.loadingMore}</> : <>{earlier.state === "error" && <span className="du-data-bad">{w.loadFailed}</span>}<Button size="xs" variant="ghost" icon={earlier.state === "error" ? "refresh" : undefined} onClick={earlier.load}>{earlier.state === "error" ? w.retry : w.loadEarlier}</Button></>}</div>;

  const draw = (event: TimelineEvent) => {
    const opens = Boolean(onEventOpen || event.detail), expanded = open.has(event.key);
    const words = <><span className="du-data-event-title">{event.actor && <b>{event.actor}</b>}<span>{event.title}</span>{event.live && <em>{w.running}</em>}</span>{event.note && <span className="du-data-event-note">{event.note}</span>}
      {event.changes?.length ? <span className="du-data-event-changes">{event.changes.map((change) => <span key={change.field}>{change.field}{change.from !== undefined && <del>{change.from}</del>}<Icon name="arrowRight" size="xs" label={w.changedTo} />{change.to !== undefined ? <ins>{change.to}</ins> : <i>{w.cleared}</i>}</span>)}</span> : null}</>;
    return <li key={event.key} className="du-data-event" data-tone={event.tone} data-live={event.live || undefined} data-current={current === event.key || undefined}>
      <span className="du-data-event-mark" data-icon={event.icon ? "" : undefined} aria-hidden="true">{renderIcon(event.icon, "sm")}</span>
      <div className="du-data-event-body">
        <div className="du-data-event-head">
          {opens ? <button type="button" data-stop="" aria-expanded={!onEventOpen && event.detail ? expanded : undefined} aria-current={current === event.key || undefined} onClick={() => press(event)}>{words}</button> : <div data-stop="" tabIndex={-1}>{words}</div>}
          <span className="du-data-event-meta">{event.meta}<time dateTime={new Date(toTime(event.at)).toISOString()} title={formatDate(event.at, "full", w.locale)}>{time === "clock" ? formatDate(event.at, byDay ? "time" : "minute", w.locale) : relativeTime(event.at, toTime(now), w)}</time>
            {event.detail && <button type="button" className="du-data-fold" aria-expanded={expanded} aria-label={expanded ? w.collapse : w.expand} onClick={() => setOpen(flip(open, event.key))}><Icon name="chevronRight" size="sm" /></button>}</span>
        </div>
        {expanded && event.detail && <div className="du-data-event-detail">{event.detail}</div>}
      </div>
    </li>;
  };
  return <div ref={root} className={cx("du-data-timeline", className)} data-size={size} role="group" aria-label={label ?? w.timeline} onKeyDown={keyed}>
    {order === "oldest" && older}
    {days.map((day) => <section key={day.key}>
      {byDay && <h4 style={{ top: stickyTop }}>{dayName(day.at)}</h4>}
      <ol>{day.lines.map((line) => line.kind === "event" ? draw(line.event) : <li key={`${line.key}:fold`} className="du-data-event du-data-event-fold"><span className="du-data-event-mark" aria-hidden="true" />
        <Button size="xs" variant="ghost" data-stop="" aria-expanded={unfolded.has(line.key)} onClick={() => setUnfolded(flip(unfolded, line.key))}>{unfolded.has(line.key) ? w.hideSimilar : w.similar(line.events.length)}</Button></li>)}</ol>
    </section>)}
    {order === "newest" && older}
  </div>;
}
