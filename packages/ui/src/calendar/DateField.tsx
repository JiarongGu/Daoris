/* 日期、日期区间、日期加时刻的输入。直接敲数字，也可以打开月历点选，粘贴“下周三”也认得。 */
import { useRef, useState, type ReactNode } from "react";
import { TextButton } from "../foundation/button.tsx";
import {
  addDays, addMonths, datePart, diffDays, formatDate, formatRange, joinDateTime, lastOfMonth, makeDate, monthOf, startOfWeek, timeOf, dateOf,
  weekdayName, weekdayOf, type Clock, type DateRange, type DateText, type DateTimeText, type TimeText, type Weekday,
} from "./core/dates.ts";
import type { DayMark } from "./core/lunar.ts";
import { readDateRange, readMoment } from "./core/moments.ts";
import { convertWall, toWall, wallStatus, zoneCity } from "./core/zones.ts";
import { Calendar, type DayDot } from "./Calendar.tsx";
import { useControlled, useDraft } from "./parts/hooks.ts";
import { Popover } from "./parts/Popover.tsx";
import { DigitSegments, type Segment } from "./parts/Segments.tsx";
import { useCalendarSettings, useToday } from "./parts/settings.tsx";
import { Shell, useShellIds, type FieldProps } from "./parts/Shell.tsx";
import { changeTime, draftTime, isBlank, timeDraft, timeSegments, TimeColumns, useLeft, type TimeDraft } from "./TimeField.tsx";
import { ZonePicker } from "./ZonePicker.tsx";
import "./styles/base.css";

type DateDraft = { year: number | null; month: number | null; day: number | null };

const dateDraft = (date: DateText | null | undefined): DateDraft => (date ? datePart(date) : { year: null, month: null, day: null });
const draftDate = ({ year, month, day }: DateDraft): DateText | null =>
  (year === null || month === null || day === null ? null : makeDate(year, month, day));

function dateSegments(draft: DateDraft, today: DateText, prefix = ""): Segment[] {
  const now = datePart(today);
  return [
    {
      kind: "number", key: `${prefix}year`, label: "年", value: draft.year, min: 1000, max: 9999, digits: 4, placeholder: "年", initial: now.year, plain: true,
      page: 10, spoken: `${draft.year ?? 0} 年`,
    },
    { kind: "text", text: "/" },
    { kind: "number", key: `${prefix}month`, label: "月", value: draft.month, min: 1, max: 12, digits: 2, placeholder: "月", initial: now.month, page: 3, spoken: `${draft.month ?? 0} 月` },
    { kind: "text", text: "/" },
    { kind: "number", key: `${prefix}day`, label: "日", value: draft.day, min: 1, max: 31, digits: 2, placeholder: "日", initial: now.day, page: 7, spoken: `${draft.day ?? 0} 日` },
  ];
}

const DATE_KEYS: Record<string, keyof DateDraft> = { year: "year", month: "month", day: "day" };
const changeDate = (draft: DateDraft, key: string, value: number | null): DateDraft => ({ ...draft, [DATE_KEYS[key]]: value });

type Limits = { min?: DateText; max?: DateText; isDisabled?: (date: DateText) => boolean | string };

function dateProblem(draft: DateDraft, left: boolean, { min, max, isDisabled }: Limits): string | null {
  const { year, month, day } = draft;
  if (year === null || month === null || day === null || year < 1000) return left && !isBlank(draft) ? "日期还没写完" : null;
  const date = draftDate(draft);
  if (!date) return month === 2 && day === 29 ? `${year} 年 2 月没有 29 日` : `${month} 月没有 ${day} 日`;
  if (min && date < min) return `最早可选 ${formatDate(min)}`;
  if (max && date > max) return `最晚可选 ${formatDate(max)}`;
  const answer = isDisabled?.(date);
  return answer ? (typeof answer === "string" ? answer : "这天不能选") : null;
}

const allowed = (date: DateText | null, { min, max, isDisabled }: Limits): DateText | null =>
  (date && (!min || date >= min) && (!max || date <= max) && !isDisabled?.(date) ? date : null);

export type DatePreset = { label: string; date: DateText | ((today: DateText) => DateText) };
export type DateRangePreset = { label: string; range: DateRange | ((today: DateText, weekStart: Weekday) => DateRange) };

type CalendarLook = Limits & {
  marks?: readonly DayMark[];
  dots?: (date: DateText) => readonly DayDot[] | undefined;
  lunar?: boolean;
  weekNumbers?: boolean;
};

/* ---------- 日期 ---------- */

export type DateFieldProps = FieldProps & CalendarLook & {
  value?: DateText | null;
  defaultValue?: DateText | null;
  /** 写到一半或写错时给 null，所以表单里拿到的总和看到的一致 */
  onChange?: (date: DateText | null) => void;
  /** 月历旁边的快捷选项 */
  presets?: readonly DatePreset[];
  /** 日期后面写上周几，默认写 */
  showWeekday?: boolean;
};

export function DateField(props: DateFieldProps) {
  const { min, max, isDisabled, marks, dots, lunar, weekNumbers, presets, showWeekday = true, disabled, readOnly, label = "日期" } = props;
  const settings = useCalendarSettings();
  const today = useToday();
  const limits = { min, max, isDisabled };
  const ids = useShellIds();
  const box = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const { left, watch } = useLeft();
  const [value, setValue] = useControlled<DateText | null>(props.value, props.defaultValue ?? null, props.onChange);
  const [draft, change] = useDraft<DateDraft, DateText | null>(value, dateDraft, (next) => allowed(draftDate(next), limits), setValue);
  const problem = dateProblem(draft, left, limits);
  const written = draftDate(draft);
  return (
    <div {...watch}>
      <Shell {...props} label={label} hideLabel={props.hideLabel ?? !props.label} ids={ids} boxRef={box} icon="calendar" problem={problem} filled={!isBlank(draft)}
        onClear={() => change(dateDraft(null))} formValue={value}
        trigger={{ label: `打开${label}日历`, open, onToggle: () => setOpen(!open) }}
        popover={(
          <Popover open={open} anchor={box} onClose={() => setOpen(false)} label={`选择${label}`}>
            <div className="du-calendar-pop-body">
              {presets && (
                <Presets items={presets.map((preset) => {
                  const date = typeof preset.date === "function" ? preset.date(today) : preset.date;
                  return { label: preset.label, detail: formatDate(date, "medium"), chosen: date === value, off: !allowed(date, limits), pick: () => { change(dateDraft(date)); setOpen(false); } };
                })} />
              )}
              <Calendar value={written} min={min} max={max} isDisabled={isDisabled} marks={marks} dots={dots} lunar={lunar} weekNumbers={weekNumbers} autoFocus label={label}
                onChange={(date) => { if (date) change(dateDraft(date)); setOpen(false); }} />
            </div>
          </Popover>
        )}>
        <DigitSegments segments={dateSegments(draft, today)} label={label} disabled={disabled} readOnly={readOnly} required={props.required} invalid={!!(props.error ?? problem)}
          describedBy={ids.note} copyText={value ?? undefined} onOpen={() => setOpen(true)} onInput={(key, next) => change(changeDate(draft, key, next))}
          onPaste={(text) => {
            const date = readMoment(text, { now: toWall(settings.now(), settings.timeZone) })?.date;
            if (date) change(dateDraft(date));
            return !!date;
          }} />
        {showWeekday && written && <span className="du-calendar-box-tag">{weekdayName(weekdayOf(written))}</span>}
      </Shell>
    </div>
  );
}

function Presets({ items }: { items: { label: string; detail?: string; chosen: boolean; off?: boolean; pick: () => void }[] }) {
  return (
    <div className="du-calendar-presets" role="group" aria-label="快捷选择">
      {items.map((item) => (
        <button key={item.label} type="button" aria-pressed={item.chosen} disabled={item.off} title={item.detail} onClick={item.pick}>{item.label}</button>
      ))}
    </div>
  );
}

/* ---------- 日期区间 ---------- */

/** 常用的区间。过去的用于筛选记录，将来的用于安排。 */
export const pastRanges: readonly DateRangePreset[] = [
  { label: "今天", range: (today) => ({ start: today, end: today }) },
  { label: "昨天", range: (today) => ({ start: addDays(today, -1), end: addDays(today, -1) }) },
  { label: "最近 7 天", range: (today) => ({ start: addDays(today, -6), end: today }) },
  { label: "最近 30 天", range: (today) => ({ start: addDays(today, -29), end: today }) },
  { label: "本周", range: (today, weekStart) => ({ start: startOfWeek(today, weekStart), end: today }) },
  { label: "上周", range: (today, weekStart) => ({ start: addDays(startOfWeek(today, weekStart), -7), end: addDays(startOfWeek(today, weekStart), -1) }) },
  { label: "本月", range: (today) => ({ start: `${monthOf(today)}-01`, end: today }) },
  { label: "上月", range: (today) => { const month = monthOf(addMonths(today, -1)); return { start: `${month}-01`, end: lastOfMonth(month) }; } },
  { label: "今年", range: (today) => ({ start: `${today.slice(0, 4)}-01-01`, end: today }) },
];

export const comingRanges: readonly DateRangePreset[] = [
  { label: "本周余下", range: (today, weekStart) => ({ start: today, end: addDays(startOfWeek(today, weekStart), 6) }) },
  { label: "下周", range: (today, weekStart) => ({ start: addDays(startOfWeek(today, weekStart), 7), end: addDays(startOfWeek(today, weekStart), 13) }) },
  { label: "接下来 7 天", range: (today) => ({ start: today, end: addDays(today, 6) }) },
  { label: "接下来 14 天", range: (today) => ({ start: today, end: addDays(today, 13) }) },
  { label: "本月余下", range: (today) => ({ start: today, end: lastOfMonth(monthOf(today)) }) },
  { label: "下个月", range: (today) => { const month = monthOf(addMonths(`${monthOf(today)}-01`, 1)); return { start: `${month}-01`, end: lastOfMonth(month) }; } },
];

export type DateRangeFieldProps = FieldProps & CalendarLook & {
  value?: DateRange | null;
  defaultValue?: DateRange | null;
  onChange?: (range: DateRange | null) => void;
  presets?: readonly DateRangePreset[];
  minDays?: number;
  maxDays?: number;
  acrossDisabled?: boolean;
  /** 并排几个月，默认 2 */
  months?: 1 | 2 | 3;
};

type DateRangeDraft = { start: DateDraft; end: DateDraft };

export function DateRangeField(props: DateRangeFieldProps) {
  const {
    min, max, isDisabled, marks, dots, lunar, weekNumbers, presets, minDays, maxDays, acrossDisabled, months = 2, disabled, readOnly, label = "日期区间",
  } = props;
  const settings = useCalendarSettings();
  const today = useToday();
  const limits = { min, max, isDisabled };
  const ids = useShellIds();
  const box = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const { left, watch } = useLeft();
  const [value, setValue] = useControlled<DateRange | null>(props.value, props.defaultValue ?? null, props.onChange);
  const lengthProblem = (start: DateText, end: DateText) => {
    const days = diffDays(start, end) + 1;
    return minDays && days < minDays ? `至少选 ${minDays} 天` : maxDays && days > maxDays ? `最多选 ${maxDays} 天，现在是 ${days} 天` : null;
  };
  const write = (next: DateRangeDraft): DateRange | null => {
    const start = allowed(draftDate(next.start), limits);
    const end = allowed(draftDate(next.end), limits);
    return start && end && start <= end && !lengthProblem(start, end) ? { start, end } : null;
  };
  const [draft, change] = useDraft<DateRangeDraft, DateRange | null>(value, (next) => ({ start: dateDraft(next?.start), end: dateDraft(next?.end) }), write, setValue);
  const start = draftDate(draft.start);
  const end = draftDate(draft.end);
  const now = () => toWall(settings.now(), settings.timeZone);
  const setRange = (range: DateRange) => change({ start: dateDraft(range.start), end: dateDraft(range.end) });
  const problem: ReactNode = dateProblem(draft.start, left, limits) ?? dateProblem(draft.end, left, limits)
    ?? (start && end && end < start ? (
      <>结束早于开始{!disabled && !readOnly && <TextButton onClick={() => setRange({ start: end, end: start })}>对调</TextButton>}</>
    ) : start && end ? lengthProblem(start, end) : left && start && isBlank(draft.end) ? "还没写结束日期" : null);
  return (
    <div {...watch}>
      <Shell {...props} label={label} hideLabel={props.hideLabel ?? !props.label} ids={ids} boxRef={box} icon="calendar" problem={problem}
        filled={!isBlank(draft.start) || !isBlank(draft.end)} onClear={() => change({ start: dateDraft(null), end: dateDraft(null) })}
        formValue={value ? `${value.start}/${value.end}` : null}
        trigger={{ label: `打开${label}日历`, open, onToggle: () => setOpen(!open) }}
        popover={(
          <Popover open={open} anchor={box} onClose={() => setOpen(false)} label={`选择${label}`}>
            <div className="du-calendar-pop-body">
              {presets && (
                <Presets items={presets.map((preset) => {
                  const range = typeof preset.range === "function" ? preset.range(today, settings.weekStart) : preset.range;
                  return {
                    label: preset.label, detail: formatRange(range), chosen: range.start === value?.start && range.end === value.end,
                    off: !write({ start: dateDraft(range.start), end: dateDraft(range.end) }), pick: () => { setRange(range); setOpen(false); },
                  };
                })} />
              )}
              <Calendar mode="range" months={months} value={start && end && start <= end ? { start, end } : null} min={min} max={max} isDisabled={isDisabled}
                minDays={minDays} maxDays={maxDays} acrossDisabled={acrossDisabled} marks={marks} dots={dots} lunar={lunar} weekNumbers={weekNumbers} autoFocus label={label}
                onChange={(range) => { if (range) { setRange(range); setOpen(false); } }} />
            </div>
          </Popover>
        )}>
        <DigitSegments segments={dateSegments(draft.start, today, "start-")} label="开始日期" disabled={disabled} readOnly={readOnly} required={props.required}
          invalid={!!(props.error ?? problem)} describedBy={ids.note} copyText={value ? `${value.start} – ${value.end}` : undefined} onOpen={() => setOpen(true)}
          onInput={(key, next) => change({ ...draft, start: changeDate(draft.start, key.slice(6), next) })}
          onPaste={(text) => {
            const range = readDateRange(text, { now: now() });
            const date = range ? null : readMoment(text, { now: now() })?.date;
            if (range) setRange(range);
            else if (date) change({ ...draft, start: dateDraft(date) });
            return !!(range ?? date);
          }} />
        <span className="du-calendar-dash" aria-hidden="true">–</span>
        <DigitSegments segments={dateSegments(draft.end, today, "end-")} label="结束日期" disabled={disabled} readOnly={readOnly} invalid={!!(props.error ?? problem)}
          describedBy={ids.note} onOpen={() => setOpen(true)} onInput={(key, next) => change({ ...draft, end: changeDate(draft.end, key.slice(4), next) })}
          onPaste={(text) => {
            const date = readMoment(text, { now: `${start ?? today}T09:00` })?.date;
            if (date) change({ ...draft, end: dateDraft(date) });
            return !!date;
          }} />
        {value && <span className="du-calendar-box-tag">{diffDays(value.start, value.end) + 1} 天</span>}
      </Shell>
    </div>
  );
}

/* ---------- 日期加时刻 ---------- */

export type DateTimeFieldProps = FieldProps & Omit<CalendarLook, "min" | "max"> & {
  value?: DateTimeText | null;
  defaultValue?: DateTimeText | null;
  onChange?: (value: DateTimeText | null) => void;
  min?: DateTimeText;
  max?: DateTimeText;
  step?: number;
  clock?: Clock;
  /** 时间是哪个时区的。写了就检查夏令时，并在与看的人不同时换算给他看 */
  zone?: string;
  /** 写了就能在输入框旁边换时区 */
  onZoneChange?: (zone: string) => void;
  /** 只点了日期时补上的时刻，默认 09:00 */
  defaultTime?: TimeText;
};

type DateTimeDraft = { date: DateDraft; time: TimeDraft };

export function DateTimeField(props: DateTimeFieldProps) {
  const settings = useCalendarSettings();
  const {
    min, max, isDisabled, marks, dots, lunar, weekNumbers, step = 5, clock = settings.clock, zone, onZoneChange, defaultTime = "09:00", disabled, readOnly,
    label = "时间",
  } = props;
  const today = useToday(zone);
  const limits = { min: min && dateOf(min), max: max && dateOf(max), isDisabled };
  const ids = useShellIds();
  const box = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const { left, watch } = useLeft();
  const [value, setValue] = useControlled<DateTimeText | null>(props.value, props.defaultValue ?? null, props.onChange);
  const written = (next: DateTimeDraft): DateTimeText | null => {
    const date = draftDate(next.date);
    const time = draftTime(next.time);
    return date && time ? joinDateTime(date, time) : null;
  };
  const write = (next: DateTimeDraft) => {
    const wall = written(next);
    return wall && allowed(dateOf(wall), limits) && (!min || wall >= min) && (!max || wall <= max) ? wall : null;
  };
  const [draft, change] = useDraft<DateTimeDraft, DateTimeText | null>(
    value, (next) => ({ date: dateDraft(next && dateOf(next)), time: timeDraft(next && timeOf(next)) }), write, setValue,
  );
  const wall = written(draft);
  const problem = dateProblem(draft.date, left, limits)
    ?? (wall && min && wall < min ? `不能早于 ${timeOf(min)}` : wall && max && wall > max ? `不能晚于 ${timeOf(max)}` : null)
    ?? (left && (isBlank(draft.date) !== isBlank(draft.time) || (!isBlank(draft.time) && !draftTime(draft.time))) ? "日期和时刻都要写" : null);
  const status = wall && zone ? wallStatus(wall, zone) : "normal";
  const here = value && zone && zone !== settings.timeZone ? convertWall(value, zone, settings.timeZone) : null;
  const notice = status === "gap" ? `${zoneCity(zone!)}这一天拨快时钟，没有 ${timeOf(wall!)} 这一刻，会顺延一小时`
    : status === "overlap" ? `${zoneCity(zone!)}这一天拨慢时钟，${timeOf(wall!)} 会出现两次，按前一次算`
      : here ? `${zoneCity(settings.timeZone)}是 ${formatDate(dateOf(here), "medium")} ${timeOf(here)}` : null;
  const pickDate = (date: DateText) => change({ date: dateDraft(date), time: draftTime(draft.time) ? draft.time : timeDraft(defaultTime) });
  const date = draftDate(draft.date);
  return (
    <div {...watch}>
      <Shell {...props} label={label} hideLabel={props.hideLabel ?? !props.label} ids={ids} boxRef={box} icon="calendar" problem={problem} notice={notice}
        filled={!isBlank(draft.date) || !isBlank(draft.time)} onClear={() => change({ date: dateDraft(null), time: timeDraft(null) })} formValue={value}
        trigger={{ label: `打开${label}日历`, open, onToggle: () => setOpen(!open) }}
        after={onZoneChange && zone && <ZonePicker value={zone} onChange={onZoneChange} label="时区" hideLabel size="sm" quiet disabled={disabled || readOnly} at={wall ?? undefined} />}
        popover={(
          <Popover open={open} anchor={box} onClose={() => setOpen(false)} label={`选择${label}`}>
            <div className="du-calendar-pop-body">
              <Calendar value={date} min={limits.min} max={limits.max} isDisabled={isDisabled} marks={marks} dots={dots} lunar={lunar} weekNumbers={weekNumbers} autoFocus
                label={label} onChange={(next) => { if (next) pickDate(next); }} />
              <TimeColumns value={draftTime(draft.time)} step={step} clock={clock} label={`${label}的时刻`}
                min={min && date === dateOf(min) ? timeOf(min) : undefined} max={max && date === dateOf(max) ? timeOf(max) : undefined}
                onChange={(time) => change({ date: date ? draft.date : dateDraft(today), time: timeDraft(time) })} />
            </div>
          </Popover>
        )}>
        <DigitSegments label={label} disabled={disabled} readOnly={readOnly} required={props.required} invalid={!!(props.error ?? problem)} describedBy={ids.note}
          segments={[...dateSegments(draft.date, today), { kind: "text", text: "  " }, ...timeSegments(draft.time, clock, step)]}
          copyText={value?.replace("T", " ")} onOpen={() => setOpen(true)}
          onInput={(key, next) => change(DATE_KEYS[key] ? { ...draft, date: changeDate(draft.date, key, next) } : { ...draft, time: changeTime(draft.time, key, next) })}
          onPaste={(text) => {
            const moment = readMoment(text, { now: toWall(settings.now(), zone ?? settings.timeZone) });
            if (!moment) return false;
            change({ date: moment.date ? dateDraft(moment.date) : draft.date, time: moment.time ? timeDraft(moment.time) : draft.time });
            return true;
          }} />
        {date && <span className="du-calendar-box-tag">{weekdayName(weekdayOf(date))}</span>}
      </Shell>
    </div>
  );
}
