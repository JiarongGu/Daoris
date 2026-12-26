/* 一年里每天做了多少。 */
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useCalendarWords } from "./words.ts";
import { useMemo, useRef, useState, type KeyboardEvent } from "react";
import { addDays, dayNumber, diffDays, formatDate, monthOf, startOfWeek, weekdayName, weekdayOrder, type DateText } from "./core/dates.ts";
import { useCalendarSettings, useToday } from "./parts/settings.tsx";
import "./styles/base.css";
import "./styles/planning.css";

export type ActivityCalendarProps = {
  /** 每天的数量，没写的当作 0 */
  values: Readonly<Record<DateText, number>>;
  /** 最后一天，默认今天 */
  end?: DateText;
  /** 显示几周，默认 53 */
  weeks?: number;
  /** 数量后面的单位，例如“次对话” */
  unit?: string;
  value?: DateText | null;
  onSelect?: (date: DateText) => void;
  /** 四档的下限。不写就按数据分布来定 */
  levels?: readonly [number, number, number, number];
  label?: string;
} & RootProps;

export function ActivityCalendar({ values, end: given, weeks = 53, unit: ownUnit, value, onSelect, levels: fixed, label: ownLabel, className, style, ref }: ActivityCalendarProps) {
  const w = useCalendarWords();
  const unit = ownUnit ?? w.times;
  const label = ownLabel ?? w.dailyActivity;
  const { weekStart } = useCalendarSettings();
  const today = useToday();
  const end = given ?? today;
  const first = addDays(startOfWeek(end, weekStart), -7 * (weeks - 1));
  const root = useRef<HTMLDivElement>(null);
  const [cursor, setCursor] = useState(end);
  const [hover, setHover] = useState<DateText | null>(null);
  const current = cursor < first || cursor > end ? end : cursor;
  const levels = useMemo(() => {
    if (fixed) return fixed;
    // 用四分位分档，个别特别忙的日子不会把其余的都压成最浅。
    const sorted = Object.entries(values).filter(([date, count]) => count > 0 && date >= first && date <= end).map(([, count]) => count).sort((a, b) => a - b);
    const at = (part: number) => sorted[Math.floor((sorted.length - 1) * part)] ?? 1;
    return [1, at(0.4) + 1, at(0.7) + 1, at(0.92) + 1] as const;
  }, [values, fixed, first, end]);
  const levelOf = (count: number) => (count < levels[0] ? 0 : count >= levels[3] ? 4 : count >= levels[2] ? 3 : count >= levels[1] ? 2 : 1);
  const columns = Array.from({ length: weeks }, (_, week) => Array.from({ length: 7 }, (_, day) => addDays(first, week * 7 + day)));
  const total = Object.entries(values).reduce((sum, [date, count]) => (date >= first && date <= end ? sum + count : sum), 0);
  const read = hover ?? value ?? null;

  const onKeyDown = (event: KeyboardEvent) => {
    const step: Record<string, number> = { ArrowUp: -1, ArrowDown: 1, ArrowLeft: -7, ArrowRight: 7, Home: diffDays(current, first), End: diffDays(current, end) };
    if (!(event.key in step)) return;
    event.preventDefault();
    const next = addDays(current, step[event.key]);
    if (next < first || next > end) return;
    setCursor(next);
    setHover(next);
    root.current?.querySelector<HTMLElement>(`[data-date="${next}"]`)?.focus();
  };
  return (
    <div style={style} ref={ref} className={cx("du-calendar-activity", className)}>
      <div className="du-calendar-activity-scroll">
        <div className="du-calendar-activity-months" aria-hidden="true">
          <span />{columns.map((week, index) => {
            const month = monthOf(week[0]);
            const fresh = index === 0 ? columns[1] && monthOf(columns[2]?.[0] ?? columns[1][0]) === month : month !== monthOf(columns[index - 1][0]);
            return <span key={week[0]}>{fresh && <b>{w.monthShort(Number(month.slice(5)))}</b>}</span>;
          })}
        </div>
        <div className="du-calendar-activity-body">
          <div className="du-calendar-activity-days" aria-hidden="true">{weekdayOrder(weekStart).map((weekday, index) => <span key={weekday}>{index % 2 === 0 ? weekdayName(w, weekday, "narrow") : ""}</span>)}</div>
          <div ref={root} className="du-calendar-activity-grid" role="group" aria-label={w.activityOf(label, total, unit)} onKeyDown={onKeyDown} onPointerLeave={() => setHover(null)}>
            {columns.flat().map((date) => {
              if (date > end) return <span key={date} />;
              const count = values[date] ?? 0;
              return (
                <button key={date} type="button" data-date={date} data-level={levelOf(count)} data-today={date === today ? "" : undefined} aria-pressed={onSelect ? date === value : undefined}
                  tabIndex={dayNumber(date) === dayNumber(current) ? 0 : -1} aria-label={`${formatDate(w, date, "full")}，${count ? `${count} ${unit}` : w.none}`}
                  onPointerEnter={() => setHover(date)} onFocus={() => { setCursor(date); setHover(date); }} onBlur={() => setHover(null)} onClick={() => onSelect?.(date)} />
              );
            })}
          </div>
        </div>
      </div>
      <div className="du-calendar-activity-foot">
        <span>{read ? `${formatDate(w, read)}，${values[read] ? `${values[read]} ${unit}` : w.none}` : w.inThisTime(total, unit)}</span>
        <span className="du-calendar-activity-key" aria-hidden="true">{w.less}{[0, 1, 2, 3, 4].map((level) => <i key={level} data-level={level} />)}{w.more}</span>
      </div>
    </div>
  );
}
