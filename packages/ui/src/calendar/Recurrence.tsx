/* 重复规则：常用的一点就有，其余的展开来改，下面随时列出接下来是哪几天。 */
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useCalendarWords, type CalendarWords } from "./words.ts";
import { NumberField } from "../forms/inputs/Number.tsx";
import { Chip } from "../foundation/chip.tsx";
import { NativeSelect } from "../foundation/input.tsx";
import { useId, useMemo, useState } from "react";
import { Icon } from "../foundation/icon.tsx";
import {
  addMonths, datePart, formatDate, relativeDay, weekdayName, weekdayOf, weekdayOrder, type DateText, type Weekday,
} from "./core/dates.ts";
import {
  commonRecurrences, describeRecurrence, nthName, nthOf, occurrences, recurrenceNote, recurrenceProblem, sameRecurrence, type NthPosition, type Recurrence,
} from "./core/recurrence.ts";
import { DateField } from "./DateField.tsx";
import { useControlled } from "./parts/hooks.ts";
import { useCalendarSettings, useToday } from "./parts/settings.tsx";
import "./styles/base.css";
import { Segments } from "../foundation/segments.tsx";
import "./styles/month.css";

/* ---------- 规则编辑 ---------- */

export type RecurrenceEditorProps = {
  value: Recurrence;
  onChange: (rule: Recurrence) => void;
  /** 第一次发生的日期，规则的默认值都从它来 */
  start: DateText;
  /** 列出接下来几次，默认 5，写 0 就不列 */
  preview?: number;
  disabled?: boolean;
} & RootProps;

const UNITS = (w: CalendarWords) => ((["day", "week", "month", "year"] as const).map((value) => ({ value, label: w.units[value] })));
const POSITIONS: NthPosition[] = [1, 2, 3, 4, -1];

export function RecurrenceEditor({ value, onChange, start, preview = 5, disabled, className, style, ref }: RecurrenceEditorProps) {
  const w = useCalendarWords();
  const id = useId();
  const settings = useCalendarSettings();
  const today = useToday();
  const { month, day } = datePart(start);
  const change = (part: Partial<Recurrence>) => onChange({ ...value, ...part });
  const switchUnit = (every: Recurrence["every"]) => {
    const kept: Recurrence = { every, interval: value.interval, end: value.end };
    if (every === "week") kept.weekdays = [weekdayOf(start)];
    if (every === "month") kept.monthDays = [day];
    if (every === "year") { kept.months = [month]; kept.monthDays = [day]; }
    onChange(kept);
  };
  const next = useMemo(() => (preview ? occurrences(value, start, { limit: preview + 1 }) : []), [value, start, preview]);
  const problem = recurrenceProblem(w, value, start);
  const note = recurrenceNote(w, value);
  const weekdays = value.weekdays ?? [weekdayOf(start)];
  const monthDays = value.monthDays?.length ? value.monthDays : [day];
  const endKind = value.end?.kind ?? "never";
  const byWeekday = !!value.nth;

  return (
    <div style={style} ref={ref} className={cx("du-calendar-rule", className)} role="group" aria-label={w.repeatRule}>
      <div className="du-calendar-rule-row">
        <span className="du-calendar-rule-name">{w.every}</span>
        <NumberField size="sm" steppers="split" className="du-calendar-count" aria-label={w.interval} value={value.interval ?? 1} min={1} max={99} precision={0} disabled={disabled} onChange={(interval) => change({ interval: interval ?? 1 })} />
        <Segments size="sm" label={w.intervalUnit} value={value.every} options={UNITS(w)} disabled={disabled} onChange={switchUnit} />
      </div>
      {value.every === "week" && (
        <div className="du-calendar-rule-row">
          <span className="du-calendar-rule-name">{w.onWhich}</span>
          <div className="du-calendar-weekdays" role="group" aria-label={w.weekday}>
            {weekdayOrder(settings.weekStart).map((weekday) => {
              const on = weekdays.includes(weekday);
              return (
                <Chip key={weekday} selected={on} aria-label={weekdayName(w, weekday, "long")} disabled={disabled}
                  onClick={() => change({ weekdays: on ? weekdays.filter((item) => item !== weekday) : [...weekdays, weekday] })}>
                  {weekdayName(w, weekday, "narrow")}
                </Chip>
              );
            })}
          </div>
        </div>
      )}
      {value.every === "year" && (
        <div className="du-calendar-rule-row">
          <span className="du-calendar-rule-name">{w.monthField}</span>
          <div className="du-calendar-month-chips" role="group" aria-label={w.monthField}>
            {Array.from({ length: 12 }, (_, index) => index + 1).map((item) => {
              const chosen = value.months?.length ? value.months : [month];
              const on = chosen.includes(item);
              return (
                <Chip key={item} selected={on} disabled={disabled || (on && chosen.length === 1)}
                  onClick={() => change({ months: on ? chosen.filter((other) => other !== item) : [...chosen, item].sort((a, b) => a - b) })}>{w.monthShort(item)}</Chip>
              );
            })}
          </div>
        </div>
      )}
      {(value.every === "month" || value.every === "year") && (
        <div className="du-calendar-rule-row" data-top="">
          <span className="du-calendar-rule-name">{w.onWhich}</span>
          <div className="du-calendar-rule-stack">
            <Segments size="sm" label={w.howDays} value={byWeekday ? "nth" : "day"} disabled={disabled}
              options={[{ value: "day", label: w.byDate }, { value: "nth", label: w.byWeekday }]}
              onChange={(kind) => change(kind === "nth" ? { nth: nthOf(start), monthDays: undefined } : { nth: undefined, monthDays: [day] })} />
            {value.nth ? (
              <span className="du-calendar-rule-inline">
                <NativeSelect size="sm" aria-label={w.whichOne} disabled={disabled} value={value.nth.position}
                  onChange={(next) => change({ nth: { ...value.nth!, position: Number(next) as NthPosition } })}>
                  {POSITIONS.map((position) => <option key={position} value={position}>{nthName(w, position)}</option>)}
                </NativeSelect>
                <NativeSelect size="sm" aria-label={w.weekday} disabled={disabled} value={value.nth.weekday}
                  onChange={(next) => change({ nth: { ...value.nth!, weekday: next === "workday" ? "workday" : Number(next) as Weekday } })}>
                  {weekdayOrder(1).map((weekday) => <option key={weekday} value={weekday}>{weekdayName(w, weekday)}</option>)}
                  <option value="workday">{w.workday}</option>
                </NativeSelect>
              </span>
            ) : (
              <div className="du-calendar-monthdays" role="group" aria-label={w.whichDate}>
                {[...Array.from({ length: 31 }, (_, index) => index + 1), -1].map((item) => {
                  const on = monthDays.includes(item);
                  return (
                    <Chip key={item} selected={on} disabled={disabled || (on && monthDays.length === 1)} data-wide={item === -1 ? "" : undefined}
                      onClick={() => change({ monthDays: on ? monthDays.filter((other) => other !== item) : [...monthDays, item] })}>
                      {item === -1 ? w.lastDay : item}
                    </Chip>
                  );
                })}
              </div>
            )}
          </div>
        </div>
      )}
      <div className="du-calendar-rule-row">
        <span className="du-calendar-rule-name" id={`${id}-end`}>{w.end}</span>
        <Segments size="sm" label={w.whenEnds} value={endKind} disabled={disabled}
          options={[{ value: "never", label: w.noEnd }, { value: "until", label: w.untilDay }, { value: "count", label: w.afterTimes }]}
          onChange={(kind) => change({
            end: kind === "never" ? undefined : kind === "count" ? { kind, count: 10 } : { kind, date: addMonths(start, value.every === "year" ? 60 : 3) },
          })} />
        {value.end?.kind === "count" && (
          <span className="du-calendar-rule-inline">
            <NumberField size="sm" steppers="split" className="du-calendar-count" aria-label={w.timesCount} value={value.end.count} min={1} max={999} precision={0} disabled={disabled} onChange={(count) => change({ end: { kind: "count", count: count ?? 1 } })} />{w.times}
          </span>
        )}
        {value.end?.kind === "until" && (
          <DateField label={w.endDate} hideLabel size="sm" required value={value.end.date} min={start} disabled={disabled}
            onChange={(date) => { if (date) change({ end: { kind: "until", date } }); }} />
        )}
      </div>
      {!!value.except?.length && (
        <div className="du-calendar-rule-row" data-top="">
          <span className="du-calendar-rule-name">{w.cancelled}</span>
          <span className="du-calendar-chips">
            {[...value.except].sort().map((date) => (
              <Chip key={date} size="xs" disabled={disabled} aria-label={w.restore(formatDate(w, date))} title={w.restoreThis}
                onClick={() => change({ except: value.except!.filter((item) => item !== date) })}>
                {formatDate(w, date, "medium")}<Icon name="undo" size="xs" />
              </Chip>
            ))}
          </span>
        </div>
      )}
      <div className="du-calendar-rule-result" data-bad={problem ? "" : undefined} aria-live="polite">
        <strong>{problem ?? describeRecurrence(w, value, start)}</strong>
        {!problem && note && <span>{note}</span>}
        {!problem && preview > 0 && (
          <span className="du-calendar-rule-dates">
            {next.slice(0, preview).map((date) => (
              <span key={date}>{relativeDay(w, date, today) ?? formatDate(w, date, date.slice(0, 4) === today.slice(0, 4) ? "medium" : "long")}</span>
            ))}
            {next.length > preview && <span aria-hidden="true">…</span>}
          </span>
        )}
      </div>
    </div>
  );
}

/* ---------- 选择框 ---------- */

export type RecurrenceFieldProps = {
  value?: Recurrence | null;
  defaultValue?: Recurrence | null;
  onChange?: (rule: Recurrence | null) => void;
  start: DateText;
  label?: string;
  hideLabel?: boolean;
  disabled?: boolean;
  preview?: number;
} & RootProps;

export function RecurrenceField(props: RecurrenceFieldProps) {
  const w = useCalendarWords();
  const { start, label = w.repeat, hideLabel, disabled, preview } = props;
  const id = useId();
  const [value, setValue] = useControlled<Recurrence | null>(props.value, props.defaultValue ?? null, props.onChange);
  const presets = commonRecurrences(w, start);
  const match = presets.find((preset) => sameRecurrence(preset.rule, value));
  const [custom, setCustom] = useState(false);
  const editing = !!value && (custom || !match);
  return (
    <div style={props.style} ref={props.ref} className={cx("du-calendar-field", props.className)}>
      <label htmlFor={id} className={hideLabel ? "du-foundation-hidden" : "du-calendar-label"}>{label}</label>
      <NativeSelect size="sm" id={id} block disabled={disabled} value={editing ? "custom" : match?.key ?? "none"}
        onChange={(key) => {
          setCustom(key === "custom");
          if (key === "custom") { if (!value) setValue({ every: "week", weekdays: [weekdayOf(start)] }); }
          else setValue(presets.find((preset) => preset.key === key)?.rule ?? null);
        }}>
        {presets.map((preset) => <option key={preset.key} value={preset.key}>{preset.label}</option>)}
        <option value="custom">{editing && value ? w.customIs(describeRecurrence(w, value, start)) : w.custom}</option>
      </NativeSelect>
      {editing && value && <RecurrenceEditor value={value} onChange={setValue} start={start} preview={preview} disabled={disabled} />}
    </div>
  );
}
