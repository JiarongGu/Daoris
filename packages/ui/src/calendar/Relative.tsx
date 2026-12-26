/* 会走的时间：多久以前，还有多久。 */
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useCalendarWords } from "./words.ts";
import { useEffect, useRef } from "react";
import { ProgressRing } from "../foundation/Loading.tsx";
import { formatDate, formatDateTime, formatTime, dateOf, relativeDay, relativeTime, timeOf, type Clock } from "./core/dates.ts";
import { toWall } from "./core/zones.ts";
import { useLatest } from "./parts/hooks.ts";
import { useCalendarSettings, useNow } from "./parts/Settings.tsx";
import "./styles/base.css";
import "./styles/planning.css";

export type RelativeTimeProps = {
  /** 毫秒数，或 ISO 时间 */
  at: number | string;
  /** relative 三分钟前；day 昨天 09:30；auto 一天以内用前者，之后用后者 */
  style?: "auto" | "relative" | "day";
  clock?: Clock;
  className?: string;
};

export function RelativeTime({ at, style = "auto", clock: given, className }: RelativeTimeProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const clock = given ?? settings.clock;
  const now = useNow();
  const instant = typeof at === "number" ? at : Date.parse(at);
  if (!Number.isFinite(instant)) return <span className={className}>{w.unknownTime}</span>;
  const wall = toWall(instant, settings.timeZone);
  const today = dateOf(toWall(now, settings.timeZone));
  const near = relativeDay(w, dateOf(wall), today);
  const day = near ? `${near} ${formatTime(w, timeOf(wall), clock)}`
    : wall.slice(0, 4) === today.slice(0, 4) ? formatDateTime(w, wall, "short", clock) : formatDate(w, dateOf(wall));
  const text = style === "relative" || (style === "auto" && Math.abs(instant - now) < 86_400_000) ? relativeTime(w, instant, now) : day;
  return <time dateTime={new Date(instant).toISOString()} title={formatDateTime(w, wall, "full", clock)} className={className}>{text}</time>;
}

export type CountdownProps = {
  /** 到哪一刻，毫秒数 */
  to: number;
  /** 从哪一刻开始算，写了就画进度 */
  from?: number;
  onDone?: () => void;
  doneText?: string;
  label?: string;
} & RootProps<HTMLSpanElement>;

/** 一小时以内按秒走，再长按分钟走。读屏软件只在整分时听到。 */
export function Countdown({ to, from, onDone, doneText: ownDoneText, label: ownLabel, className, style, ref }: CountdownProps) {
  const w = useCalendarWords();
  const doneText = ownDoneText ?? w.timeUp;
  const label = ownLabel ?? w.timeLeft;
  const settings = useCalendarSettings();
  const near = to - settings.now() < 3_600_000;
  const now = useNow(near ? 1000 : 60_000);
  const left = Math.max(0, Math.ceil((to - now) / 1000));
  const done = left === 0;
  const latest = useLatest(onDone);
  const told = useRef<number | null>(null);
  useEffect(() => { if (done && told.current !== to) { told.current = to; latest.current?.(); } }, [done, to, latest]);
  const hours = Math.floor(left / 3600);
  const minutes = Math.floor((left % 3600) / 60);
  const seconds = left % 60;
  const pad = (value: number) => String(value).padStart(2, "0");
  const text = done ? doneText : left >= 86_400 ? w.daysHours(Math.floor(left / 86_400), Math.floor((left % 86_400) / 3600)) : hours ? w.hoursMinutes(hours, minutes) : `${pad(minutes)}:${pad(seconds)}`;
  const part = from === undefined || to <= from ? null : Math.max(0, Math.min(1, (now - from) / (to - from)));
  return (
    <span style={style} ref={ref} className={cx("du-calendar-countdown", className)} data-done={done ? "" : undefined} data-urgent={!done && left <= 60 ? "" : undefined} role="timer" aria-label={`${label}：${done ? doneText : hours ? w.hoursMinutes(hours, minutes) : minutes ? w.minutes(minutes) : w.underMinute}`}>
      {part !== null && <ProgressRing aria-hidden label={label} value={1 - part} max={1} size={18} tone={!done && left <= 60 ? "danger" : "accent"} />}
      <span aria-hidden="true">{text}</span>
    </span>
  );
}
