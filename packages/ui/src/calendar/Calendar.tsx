/*
  月历。单选、多选、按周、区间四种选法共用一张格子。
  键盘：方向键走格子，Home 和 End 到周首尾，PageUp 和 PageDown 翻月，加 Shift 翻年，T 回今天，回车或空格选中。
*/
import { useCalendarWords } from "./words.ts";
import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { Icon } from "../foundation/Icon.tsx";
import { IconButton, TextButton } from "../foundation/Button.tsx";
import { prefersStill, type RootProps } from "../foundation/utils.ts";
import {
  addDays, addMonths, clampDate, datePart, diffDays, diffMonths, eachDate, FIRST_DATE, formatDate, formatMonth, formatRange, isDate,
  isoWeek, isWeekend, LAST_DATE, monthOf, monthWeeks, orderRange, shiftMonth, startOfWeek, weekdayName, weekdayOrder,
  type DateRange, type DateText, type MonthText, type Weekday,
} from "./core/dates.ts";
import { dayNote, festivalsOf, lunarOf, type DayMark } from "./core/lunar.ts";
import { isComposing, useControlled } from "./parts/hooks.ts";
import { useCalendarSettings, useToday } from "./parts/Settings.tsx";
import type { EventHue } from "./core/events.ts";
import "./styles/base.css";
import "./styles/month.css";

export type DayDot = { hue?: EventHue; label?: string };

type Shared = {
  /** 正在看的月份（多个月时是第一个） */
  month?: MonthText;
  defaultMonth?: MonthText;
  onMonthChange?: (month: MonthText) => void;
  /** 并排几个月 */
  months?: 1 | 2 | 3;
  min?: DateText;
  max?: DateText;
  /** 不能选的日子。返回文字时作为原因显示 */
  isDisabled?: (date: DateText) => boolean | string;
  /** 日期下面的小圆点，最多画三个 */
  dots?: (date: DateText) => readonly DayDot[] | undefined;
  marks?: readonly DayMark[];
  lunar?: boolean;
  weekNumbers?: boolean;
  weekStart?: Weekday;
  /** 显示上月末和下月初的日子，默认单个月时显示 */
  outside?: boolean;
  size?: "sm" | "md" | "lg";
  label?: string;
  /** 放进浮层时由浮层把焦点交给当前这天 */
  autoFocus?: boolean;
  disabled?: boolean;
  readOnly?: boolean;
  footer?: ReactNode;
  className?: string;
};

export type CalendarProps = Shared & (
  | { mode?: "single"; value?: DateText | null; defaultValue?: DateText | null; onChange?: (date: DateText | null) => void; /** 再点一次取消 */ toggle?: boolean }
  | { mode: "multiple"; value?: DateText[]; defaultValue?: DateText[]; onChange?: (dates: DateText[]) => void; /** 最多选几天 */ limit?: number }
  | { mode: "week"; value?: DateRange | null; defaultValue?: DateRange | null; onChange?: (range: DateRange | null) => void }
  | {
      mode: "range"; value?: DateRange | null; defaultValue?: DateRange | null; onChange?: (range: DateRange | null) => void;
      /** 最少和最多几天，两端都算 */
      minDays?: number; maxDays?: number;
      /** 区间里可以夹着不能选的日子 */
      acrossDisabled?: boolean;
    }
) & Pick<RootProps, "style" | "ref">;

type Selection = DateText[] | DateRange | null;
const isRange = (value: Selection): value is DateRange => !!value && !Array.isArray(value);

export function Calendar(props: CalendarProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const today = useToday();
  const id = useId();
  const {
    months = 1, min = FIRST_DATE, max = LAST_DATE, isDisabled, dots, marks = settings.marks, lunar = settings.lunar, weekNumbers,
    weekStart = settings.weekStart, outside = months === 1, size = "md", label = w.calendar, autoFocus, disabled, readOnly, footer, className = "",
  } = props;
  const mode = props.mode ?? "single";

  const pack = (value: DateText | DateText[] | DateRange | null | undefined): Selection | undefined =>
    (value === undefined ? undefined : typeof value === "string" ? [value] : value);
  const [selection, setSelection] = useControlled<Selection>(pack(props.value), pack(props.defaultValue) ?? null, (next) => {
    if (props.mode === "multiple") props.onChange?.(Array.isArray(next) ? next : []);
    else if (props.mode === "range" || props.mode === "week") props.onChange?.(isRange(next) ? next : null);
    else props.onChange?.(Array.isArray(next) ? next[0] ?? null : null);
  });

  const chosen = isRange(selection) ? selection.start : selection?.[0];
  const origin = clampDate(chosen && isDate(chosen) ? chosen : today, min, max);
  const [first, setFirst] = useControlled(props.month, props.defaultMonth ?? monthOf(origin), props.onMonthChange);
  const visible = Array.from({ length: months }, (_, index) => shiftMonth(first, index));
  const [cursor, setCursor] = useState(origin);
  const [view, setView] = useState<"days" | "months" | "years">("days");
  /** 区间选了第一头，等第二头 */
  const [anchor, setAnchor] = useState<DateText | null>(null);
  const [hover, setHover] = useState<DateText | null>(null);
  const dragFrom = useRef<DateText | null>(null);
  const takeFocus = useRef(false);
  const body = useRef<HTMLDivElement>(null);
  const shown = useRef(first);

  const markOf = useMemo(() => new Map(marks.map((mark) => [mark.date, mark])), [marks]);
  const reasonOf = (date: DateText): string | null => {
    if (disabled) return w.calendarOff;
    if (date < min) return w.earliest(formatDate(w, min));
    if (date > max) return w.latest(formatDate(w, max));
    const answer = isDisabled?.(date);
    return answer ? (typeof answer === "string" ? answer : w.cannotPick) : null;
  };

  const rangeRule = props.mode === "range" ? props : null;
  /** 从 anchor 到 date 能不能成一个区间，不能时说明原因。 */
  const rangeProblem = (from: DateText, to: DateText): string | null => {
    const range = orderRange(from, to);
    const days = diffDays(range.start, range.end) + 1;
    if (rangeRule?.minDays && days < rangeRule.minDays) return w.atLeastDays(rangeRule.minDays);
    if (rangeRule?.maxDays && days > rangeRule.maxDays) return w.atMostDays(rangeRule.maxDays);
    if (!rangeRule?.acrossDisabled && isDisabled && days < 1000) {
      const blocked = eachDate(range).find((date) => reasonOf(date));
      if (blocked) return w.betweenBlocked(formatDate(w, blocked, "short"));
    }
    return null;
  };

  const preview: DateRange | null = anchor ? orderRange(anchor, hover ?? anchor)
    : mode === "week" && hover ? { start: startOfWeek(hover, weekStart), end: addDays(startOfWeek(hover, weekStart), 6) } : null;
  const previewBad = anchor && hover ? rangeProblem(anchor, hover) : null;

  const firstOf = (value: Selection) => (isRange(value) ? value.start : value?.[0]);
  const select = (next: Selection) => {
    known.current.own = firstOf(next);
    setSelection(next);
  };

  const finishRange = (from: DateText, to: DateText) => {
    if (reasonOf(to) || rangeProblem(from, to)) return false;
    setAnchor(null);
    setHover(null);
    select(orderRange(from, to));
    return true;
  };

  const choose = (date: DateText) => {
    setCursor(date);
    if (readOnly || reasonOf(date)) return;
    if (!visible.includes(monthOf(date))) show(monthOf(date));
    if (mode === "range") {
      if (anchor) finishRange(anchor, date);
      else { setAnchor(date); setHover(date); }
      return;
    }
    if (mode === "week") {
      const start = startOfWeek(date, weekStart);
      select({ start, end: addDays(start, 6) });
      return;
    }
    const list = Array.isArray(selection) ? selection : [];
    if (props.mode === "multiple") {
      if (list.includes(date)) select(list.filter((item) => item !== date));
      else if (!props.limit || list.length < props.limit) select([...list, date].sort());
      return;
    }
    if (props.mode === "week" || props.mode === "range") return;
    const again = list[0] === date;
    // 再点同一天也告诉使用者，浮层好借此关上。
    if (again && !props.toggle) { props.onChange?.(date); return; }
    select(again ? null : [date]);
  };

  const show = (month: MonthText) => {
    const low = monthOf(min);
    const high = monthOf(max);
    setFirst(month < low ? low : month > high ? high : month);
  };

  const go = (date: DateText) => {
    const next = clampDate(date, min, max);
    takeFocus.current = true;
    setCursor(next);
    if (anchor) setHover(next);
    const away = diffMonths(first, monthOf(next));
    if (away < 0) show(monthOf(next));
    else if (away >= months) show(shiftMonth(monthOf(next), 1 - months));
  };

  // 从外面换了值，就翻到看得见它的月份。自己点出来的不翻，免得选完区间画面跳走。
  const known = useRef<{ chosen?: DateText; own?: DateText }>({ chosen });
  useEffect(() => {
    const { chosen: before, own } = known.current;
    known.current = { chosen };
    if (chosen === before || chosen === own || !chosen || !isDate(chosen)) return;
    setCursor(chosen);
    const away = diffMonths(first, monthOf(chosen));
    if (away < 0 || away >= months) show(monthOf(chosen));
  }, [chosen]);

  // 翻月时轻轻滑一下，方向跟着时间走。节点不重建，焦点不会丢。
  useLayoutEffect(() => {
    const away = diffMonths(shown.current, first);
    shown.current = first;
    if (away && body.current && !prefersStill()) {
      for (const node of body.current.querySelectorAll(".du-calendar-weeks")) {
        node.animate([{ opacity: 0.25, transform: `translateX(${away > 0 ? 10 : -10}px)` }, { opacity: 1, transform: "none" }],
          { duration: 180, easing: "cubic-bezier(0.2, 0, 0.1, 1)" });
      }
    }
  }, [first]);

  // 鼠标翻走之后，焦点所在的那天可能不在画面里，让 Tab 仍能进得来。
  const reachable = visible.includes(monthOf(cursor)) ? cursor
    : visible.includes(monthOf(today)) ? today : `${visible[0]}-01`;

  useEffect(() => {
    if (!takeFocus.current) return;
    takeFocus.current = false;
    body.current?.querySelector<HTMLElement>(`[data-day="${cursor}"]:not([data-outside])`)?.focus();
  }, [cursor, first]);

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
    const at = (event.target as HTMLElement).dataset.day;
    if (!at) return;
    const start = startOfWeek(at, weekStart);
    const moves: Record<string, () => DateText> = {
      ArrowLeft: () => addDays(at, -1), ArrowRight: () => addDays(at, 1), ArrowUp: () => addDays(at, -7), ArrowDown: () => addDays(at, 7),
      Home: () => start, End: () => addDays(start, 6),
      PageUp: () => addMonths(at, event.shiftKey ? -12 : -1), PageDown: () => addMonths(at, event.shiftKey ? 12 : 1),
      t: () => today, T: () => today,
    };
    if (moves[event.key]) { event.preventDefault(); go(moves[event.key]()); return; }
    if (event.key === "Escape" && anchor) {
      event.preventDefault();
      event.stopPropagation();
      setAnchor(null);
      setHover(null);
    }
  };

  const bindRange = (date: DateText) => (mode !== "range" || readOnly || disabled ? {} : {
    onPointerDown: (event: PointerEvent) => {
      if (event.button !== 0 || event.pointerType === "touch" || anchor || reasonOf(date)) return;
      // 按住现有区间的一头拖，另一头不动。
      const current = isRange(selection) && selection.start !== selection.end ? selection : null;
      dragFrom.current = date === current?.start ? current.end : date === current?.end ? current.start : date;
      const release = () => { dragFrom.current = null; window.removeEventListener("pointerup", release); };
      window.addEventListener("pointerup", release);
    },
    onPointerUp: () => { if (dragFrom.current && anchor && date !== dragFrom.current) finishRange(anchor, date); },
  });

  const dayCell = (date: DateText, month: MonthText, column: number) => {
    const outer = monthOf(date) !== month;
    if (outer && !outside) return <span key={date} role="gridcell" className="du-calendar-day-blank" aria-hidden="true" />;
    const reason = reasonOf(date);
    const picked = preview ?? (isRange(selection) ? selection : null);
    const single = !isRange(selection) && !!selection?.includes(date);
    const inside = !!picked && date >= picked.start && date <= picked.end;
    const isStart = inside && date === picked!.start;
    const isEnd = inside && date === picked!.end;
    const selected = single || (isRange(selection) && date >= selection.start && date <= selection.end);
    const mark = markOf.get(date);
    const note = lunar ? dayNote(date) : null;
    const points = dots?.(date)?.slice(0, 3);
    const names = lunar ? [w.lunar(lunarOf(date).month, lunarOf(date).day), ...festivalsOf(date)] : [];
    const spoken = [
      formatDate(w, date, "full"), date === today && w.today, ...names, mark && (mark.kind === "rest" ? w.dayOff(mark.name ?? "") : w.workInstead(mark.name ?? "")),
      points?.length && w.has(w.list(points.flatMap((point) => point.label || [])) || w.plans), isStart && w.rangeStart, isEnd && w.rangeEnd, reason,
    ].filter(Boolean).join("，");
    return (
      <button key={date} type="button" role="gridcell" className="du-calendar-day" data-day={date}
        tabIndex={date === reachable && !outer ? 0 : -1} aria-label={spoken} aria-selected={selected} aria-disabled={!!reason || undefined}
        aria-current={date === today ? "date" : undefined} title={reason ?? mark?.name}
        data-autofocus={autoFocus && date === reachable && !outer ? "" : undefined}
        data-outside={outer ? "" : undefined} data-weekend={isWeekend(date) ? "" : undefined}
        data-selected={single || isStart || isEnd ? "" : undefined}
        data-band={inside && !(isStart && isEnd) ? (isStart ? "start" : isEnd ? "end" : "middle") : undefined}
        data-preview={preview ? "" : undefined} data-bad={inside && previewBad ? "" : undefined}
        data-edge={column === 0 ? "first" : column === 6 ? "last" : undefined}
        onClick={() => choose(date)} onFocus={() => { if (!outer && date !== cursor) setCursor(date); if (anchor) setHover(date); }}
        onPointerEnter={() => {
          if (dragFrom.current && !anchor && date !== dragFrom.current) setAnchor(dragFrom.current);
          if (anchor || dragFrom.current || mode === "week") setHover(date);
        }}
        {...bindRange(date)}>
        <span className="du-calendar-day-number">{datePart(date).day}</span>
        {note && <span className="du-calendar-day-note" data-kind={note.kind}>{note.text}</span>}
        {mark && <span className="du-calendar-day-mark" data-kind={mark.kind} aria-hidden="true">{mark.kind === "rest" ? w.off : w.on}</span>}
        {!!points?.length && (
          <span className="du-calendar-day-dots" aria-hidden="true">
            {points.map((point, index) => <i key={index} data-hue={point.hue} />)}
          </span>
        )}
      </button>
    );
  };

  const order = weekdayOrder(weekStart);
  const { year } = datePart(`${first}-01`);
  const decade = Math.floor(year / 12) * 12;
  const status = anchor
    ? previewBad ?? (hover && hover !== anchor ? w.rangeDays(formatRange(w, orderRange(anchor, hover)), Math.abs(diffDays(anchor, hover)) + 1) : w.pickOther)
    : mode !== "range" ? null
      : isRange(selection) ? w.rangeDays(formatRange(w, selection), diffDays(selection.start, selection.end) + 1) : w.pickStart;
  const step = (count: number) => show(view === "days" ? shiftMonth(first, count) : shiftMonth(first, count * (view === "months" ? 12 : 144)));
  const unit = view === "days" ? w.oneMonth : view === "months" ? w.year : w.years;

  return (
    <div style={props.style} ref={props.ref} className={`du-calendar-month ${className}`} data-size={size} data-lunar={lunar ? "" : undefined} data-disabled={disabled ? "" : undefined}
      role="group" aria-label={label} onPointerLeave={() => { if (!anchor) setHover(null); }}>
      <div className="du-calendar-month-bar">
        <IconButton size="sm" icon="chevronLeft" label={w.previous(unit)} onClick={() => step(-1)} disabled={disabled || (view === "days" ? first <= monthOf(min) : year <= datePart(min).year)} />
        <div className="du-calendar-month-titles">
          {view === "days" ? visible.map((month, index) => (
            <button key={month} type="button" id={`${id}-${index}`} className="du-calendar-month-title" aria-live={index ? undefined : "polite"}
              aria-label={w.changeMonth(formatMonth(w, month))} disabled={disabled} onClick={() => setView("months")}>
              {formatMonth(w, month)}<Icon name="chevronDown" size="sm" />
            </button>
          )) : (
            <button type="button" className="du-calendar-month-title" onClick={() => setView(view === "months" ? "years" : "days")}>
              {view === "months" ? w.yearOf(year) : `${decade} – ${decade + 11}`}<Icon name={view === "months" ? "chevronDown" : "chevronUp"} size="sm" />
            </button>
          )}
        </div>
        {view === "days" && !visible.includes(monthOf(today)) && today >= min && today <= max && (
          <TextButton onClick={() => { show(monthOf(today)); setCursor(today); }}>{w.today}</TextButton>
        )}
        <IconButton size="sm" icon="chevronRight" label={w.next(unit)} onClick={() => step(1)} disabled={disabled || (view === "days" ? visible[months - 1] >= monthOf(max) : year >= datePart(max).year)} />
      </div>
      {view === "days" ? (
        <div ref={body} className="du-calendar-panels" onKeyDown={onKeyDown}>
          {visible.map((month, index) => (
            <div key={index} role="grid" aria-labelledby={`${id}-${index}`} aria-multiselectable={mode !== "single" || undefined}
              className="du-calendar-panel" data-weeknumbers={weekNumbers ? "" : undefined}>
              <div role="row" className="du-calendar-week du-calendar-week-head">
                {weekNumbers && <span role="columnheader" aria-label={w.weekNumber}>{w.week}</span>}
                {order.map((weekday) => (
                  <span key={weekday} role="columnheader" aria-label={weekdayName(w, weekday, "long")} data-weekend={weekday === 0 || weekday === 6 ? "" : undefined}>
                    {weekdayName(w, weekday, "narrow")}
                  </span>
                ))}
              </div>
              <div role="rowgroup" className="du-calendar-weeks">
                {monthWeeks(month, weekStart).map((week) => (
                  <div key={week[0]} role="row" className="du-calendar-week">
                    {weekNumbers && <span role="rowheader" className="du-calendar-week-number">{isoWeek(week.find((date) => date >= startOfWeek(week[3], 1)) ?? week[0]).week}</span>}
                    {week.map((date, column) => dayCell(date, month, column))}
                  </div>
                ))}
              </div>
            </div>
          ))}
        </div>
      ) : (
        <Picker key={view} view={view} year={year} decade={decade} current={first} today={today} min={min} max={max}
          onSelect={(month) => {
            show(month);
            const day = clampDate(`${month}-01`, min, max);
            setCursor(monthOf(cursor) === month ? cursor : day);
            if (view === "months") takeFocus.current = true;
            setView(view === "years" ? "months" : "days");
          }} onBack={() => { takeFocus.current = true; setView("days"); }} />
      )}
      {(status || footer) && (
        <div className="du-calendar-month-foot">
          {status && <span className="du-calendar-month-status" data-bad={previewBad ? "" : undefined} aria-live="polite">{status}</span>}
          {footer}
        </div>
      )}
    </div>
  );
}

type PickerProps = {
  view: "months" | "years"; year: number; decade: number; current: MonthText; today: DateText; min: DateText; max: DateText;
  onSelect: (month: MonthText) => void; onBack: () => void;
};

const PICKER_STEPS: Record<string, number> = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -3, ArrowDown: 3 };

/** 跳得远时先选年，再选月。方向键在格子里走。 */
function Picker({ view, year, decade, current, today, min, max, onSelect, onBack }: PickerProps) {
  const w = useCalendarWords();
  const root = useRef<HTMLDivElement>(null);
  const items = Array.from({ length: 12 }, (_, index) => {
    const month = view === "months" ? `${year}-${String(index + 1).padStart(2, "0")}` : `${decade + index}-${current.slice(5, 7)}`;
    return {
      month, text: view === "months" ? w.monthShort(index + 1) : `${decade + index}`,
      chosen: view === "months" ? month === current : decade + index === year,
      now: view === "months" ? month === monthOf(today) : `${decade + index}` === today.slice(0, 4),
      off: view === "months" ? month < monthOf(min) || month > monthOf(max)
        : decade + index < datePart(min).year || decade + index > datePart(max).year,
    };
  });
  useEffect(() => {
    (root.current?.querySelector<HTMLElement>("[aria-pressed=true]") ?? root.current?.querySelector<HTMLElement>("button"))?.focus();
  }, []);
  return (
    <div ref={root} className="du-calendar-picker" role="group" aria-label={view === "months" ? w.pickMonth : w.pickYear}
      onKeyDown={(event) => {
        const nodes = [...event.currentTarget.querySelectorAll<HTMLElement>("button")];
        const at = nodes.indexOf(event.target as HTMLElement);
        const step = PICKER_STEPS[event.key];
        if (step) { event.preventDefault(); nodes[at + step]?.focus(); }
        if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); onBack(); }
      }}>
      {items.map((item) => (
        <button key={item.month} type="button" aria-pressed={item.chosen} data-now={item.now ? "" : undefined} aria-disabled={item.off || undefined}
          tabIndex={item.chosen || (!items.some((other) => other.chosen) && item === items[0]) ? 0 : -1}
          onClick={() => { if (!item.off) onSelect(item.month); }}>
          {item.text}
        </button>
      ))}
    </div>
  );
}
