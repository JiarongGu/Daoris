import { useMemo, useState, type ReactNode } from "react";
import { startOfDay, toTime, type Moment } from "../../foundation/format.ts";
import { useNow } from "../../foundation/hooks.ts";
import { cx, type Tone, type RootProps } from "../../foundation/utils.ts";
import { useChartWidth } from "../chart/frame.tsx";
import { formatDate, formatDuration } from "../core/format.ts";
import { toneColor } from "../core/palette.ts";
import { linear, textWidth, timeTicks } from "../core/scale.ts";
import { useDataWords } from "../core/words.tsx";
import "../styles/base.css";
import "../styles/timeline.css";

export interface UpcomingItem {
  key: string;
  at: Moment;
  title: ReactNode;
  note?: ReactNode;
  tone?: Tone;
}

export interface UpcomingTimelineProps extends Pick<RootProps, "className" | "style"> {
  label: string;
  items: readonly UpcomingItem[];
  /** 停住的钟，用于截图和测试。不给就跟着本机的钟走。 */
  now?: Moment;
}

const pin = 20;

/** 挨得太近的往上叠。返回每一个站在第几层。 */
function stack(places: readonly number[]): number[] {
  const ends: number[] = [];
  return places.map((place) => {
    const free = ends.findIndex((end) => end <= place), level = free < 0 ? ends.length : free;
    ends[level] = place + pin;
    return level;
  });
}

/** 接下来会发生的几件事：轴上看远近，下面逐条写明是什么、还有多久。过了时刻的自己退出。窄处只留下面的单子。 */
export function UpcomingTimeline({ label, items, now: held, className, style }: UpcomingTimelineProps) {
  const w = useDataWords();
  const [width, ref] = useChartWidth();
  const [near, point] = useState<string | null>(null);
  const live = useNow(held === undefined ? 20_000 : 0), now = held === undefined ? live : toTime(held);
  const coming = useMemo(() => items.map((item) => ({ ...item, time: toTime(item.at) })).filter((item) => item.time > now).sort((a, b) => a.time - b.time), [items, now]);
  const last = coming.at(-1);
  if (!last) return null;
  // 最后一个后面留一点轴，看得出不是到头了。
  const end = now + Math.max(60_000, (last.time - now) * 1.04), room = Math.max(1, width - pin);
  const xs = linear([now, end], [0, room]);
  const levels = stack(coming.map((item) => xs.to(item.time))), deep = Math.max(...levels) + 1;
  const { ticks, step } = timeTicks(now, end, Math.max(1, Math.floor(room / 84)));
  const tickText = (tick: number) => formatDate(tick, step >= 86_400_000 || startOfDay(tick) === tick ? "day" : "time", w.locale);
  const lit = (key: string) => ({ "data-near": near === key || undefined, onPointerEnter: () => point(key), onPointerLeave: () => point(null) });
  return <div style={style} ref={ref} className={cx("du-data-upcoming", className)}>
    {width >= 340 && <div className="du-data-upcoming-axis" aria-hidden="true">
      <div className="du-data-upcoming-pins" style={{ height: deep * pin + 6 }}>
        {coming.map((item, index) => <i key={item.key} data-near={near === item.key || undefined} style={{ left: xs.to(item.time) + pin / 2, height: levels[index]! * pin + 6 }} />)}
        {coming.map((item, index) => <b key={item.key} {...lit(item.key)} style={{ left: xs.to(item.time), bottom: levels[index]! * pin + 6, borderColor: toneColor(item.tone ?? "accent") }}>{index + 1}</b>)}
      </div>
      <svg width={width} height={20}><line x1={pin / 2} x2={width - pin / 2} y1="0.5" y2="0.5" />
        {ticks.map((tick) => { const x = xs.to(tick) + pin / 2, text = tickText(tick), half = textWidth(text, 11) / 2; return <g key={tick}><line x1={x} x2={x} y1="0" y2="4" /><text x={Math.min(width - half - 1, Math.max(half, x))} y="16" textAnchor="middle">{text}</text></g>; })}</svg>
    </div>}
    <ol aria-label={label}>{coming.map((item, index) => <li key={item.key} {...lit(item.key)}>
      <b aria-hidden="true" style={{ borderColor: toneColor(item.tone ?? "accent") }}>{index + 1}</b>
      <span className="du-data-upcoming-words"><strong>{item.title}</strong>{item.note && <small>{item.note}</small>}</span>
      <span className="du-data-upcoming-when"><strong>{w.inTime(formatDuration(Math.max(60_000, Math.floor((item.time - now) / 60_000) * 60_000), w.locale))}</strong><small>{formatDate(item.time, startOfDay(item.time) === startOfDay(now) ? "time" : "minute", w.locale)}</small></span>
    </li>)}</ol>
  </div>;
}
