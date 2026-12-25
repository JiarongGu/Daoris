/* 重复规则：常用的一点就有，其余的展开来改，下面随时列出接下来是哪几天。 */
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
};

const UNITS = [{ value: "day", label: "天" }, { value: "week", label: "周" }, { value: "month", label: "月" }, { value: "year", label: "年" }] as const;
const POSITIONS: NthPosition[] = [1, 2, 3, 4, -1];

export function RecurrenceEditor({ value, onChange, start, preview = 5, disabled }: RecurrenceEditorProps) {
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
  const problem = recurrenceProblem(value, start);
  const note = recurrenceNote(value);
  const weekdays = value.weekdays ?? [weekdayOf(start)];
  const monthDays = value.monthDays?.length ? value.monthDays : [day];
  const endKind = value.end?.kind ?? "never";
  const byWeekday = !!value.nth;

  return (
    <div className="du-calendar-rule" role="group" aria-label="重复规则">
      <div className="du-calendar-rule-row">
        <span className="du-calendar-rule-name">每隔</span>
        <NumberField size="sm" steppers="split" className="du-calendar-count" aria-label="间隔" value={value.interval ?? 1} min={1} max={99} precision={0} disabled={disabled} onChange={(interval) => change({ interval: interval ?? 1 })} />
        <Segments size="sm" label="周期单位" value={value.every} options={UNITS} disabled={disabled} onChange={switchUnit} />
      </div>
      {value.every === "week" && (
        <div className="du-calendar-rule-row">
          <span className="du-calendar-rule-name">在</span>
          <div className="du-calendar-weekdays" role="group" aria-label="星期几">
            {weekdayOrder(settings.weekStart).map((weekday) => {
              const on = weekdays.includes(weekday);
              return (
                <Chip key={weekday} selected={on} aria-label={weekdayName(weekday, "long")} disabled={disabled}
                  onClick={() => change({ weekdays: on ? weekdays.filter((item) => item !== weekday) : [...weekdays, weekday] })}>
                  {weekdayName(weekday, "narrow")}
                </Chip>
              );
            })}
          </div>
        </div>
      )}
      {value.every === "year" && (
        <div className="du-calendar-rule-row">
          <span className="du-calendar-rule-name">月份</span>
          <div className="du-calendar-month-chips" role="group" aria-label="月份">
            {Array.from({ length: 12 }, (_, index) => index + 1).map((item) => {
              const chosen = value.months?.length ? value.months : [month];
              const on = chosen.includes(item);
              return (
                <Chip key={item} selected={on} disabled={disabled || (on && chosen.length === 1)}
                  onClick={() => change({ months: on ? chosen.filter((other) => other !== item) : [...chosen, item].sort((a, b) => a - b) })}>{item}月</Chip>
              );
            })}
          </div>
        </div>
      )}
      {(value.every === "month" || value.every === "year") && (
        <div className="du-calendar-rule-row" data-top="">
          <span className="du-calendar-rule-name">在</span>
          <div className="du-calendar-rule-stack">
            <Segments size="sm" label="日期的定法" value={byWeekday ? "nth" : "day"} disabled={disabled}
              options={[{ value: "day", label: "按几号" }, { value: "nth", label: "按第几个星期几" }]}
              onChange={(kind) => change(kind === "nth" ? { nth: nthOf(start), monthDays: undefined } : { nth: undefined, monthDays: [day] })} />
            {value.nth ? (
              <span className="du-calendar-rule-inline">
                <NativeSelect size="sm" aria-label="第几个" disabled={disabled} value={value.nth.position}
                  onChange={(next) => change({ nth: { ...value.nth!, position: Number(next) as NthPosition } })}>
                  {POSITIONS.map((position) => <option key={position} value={position}>{nthName(position)}</option>)}
                </NativeSelect>
                <NativeSelect size="sm" aria-label="星期几" disabled={disabled} value={value.nth.weekday}
                  onChange={(next) => change({ nth: { ...value.nth!, weekday: next === "workday" ? "workday" : Number(next) as Weekday } })}>
                  {weekdayOrder(1).map((weekday) => <option key={weekday} value={weekday}>{weekdayName(weekday)}</option>)}
                  <option value="workday">工作日</option>
                </NativeSelect>
              </span>
            ) : (
              <div className="du-calendar-monthdays" role="group" aria-label="几号">
                {[...Array.from({ length: 31 }, (_, index) => index + 1), -1].map((item) => {
                  const on = monthDays.includes(item);
                  return (
                    <Chip key={item} selected={on} disabled={disabled || (on && monthDays.length === 1)} data-wide={item === -1 ? "" : undefined}
                      onClick={() => change({ monthDays: on ? monthDays.filter((other) => other !== item) : [...monthDays, item] })}>
                      {item === -1 ? "最后一天" : item}
                    </Chip>
                  );
                })}
              </div>
            )}
          </div>
        </div>
      )}
      <div className="du-calendar-rule-row">
        <span className="du-calendar-rule-name" id={`${id}-end`}>结束</span>
        <Segments size="sm" label="什么时候结束" value={endKind} disabled={disabled}
          options={[{ value: "never", label: "一直重复" }, { value: "until", label: "到某天" }, { value: "count", label: "满几次" }]}
          onChange={(kind) => change({
            end: kind === "never" ? undefined : kind === "count" ? { kind, count: 10 } : { kind, date: addMonths(start, value.every === "year" ? 60 : 3) },
          })} />
        {value.end?.kind === "count" && (
          <span className="du-calendar-rule-inline">
            <NumberField size="sm" steppers="split" className="du-calendar-count" aria-label="次数" value={value.end.count} min={1} max={999} precision={0} disabled={disabled} onChange={(count) => change({ end: { kind: "count", count: count ?? 1 } })} />次
          </span>
        )}
        {value.end?.kind === "until" && (
          <DateField label="结束日期" hideLabel size="sm" required value={value.end.date} min={start} disabled={disabled}
            onChange={(date) => { if (date) change({ end: { kind: "until", date } }); }} />
        )}
      </div>
      {!!value.except?.length && (
        <div className="du-calendar-rule-row" data-top="">
          <span className="du-calendar-rule-name">已取消</span>
          <span className="du-calendar-chips">
            {[...value.except].sort().map((date) => (
              <Chip key={date} size="xs" disabled={disabled} aria-label={`恢复${formatDate(date)}`} title="恢复这一次"
                onClick={() => change({ except: value.except!.filter((item) => item !== date) })}>
                {formatDate(date, "medium")}<Icon name="undo" size="xs" />
              </Chip>
            ))}
          </span>
        </div>
      )}
      <div className="du-calendar-rule-result" data-bad={problem ? "" : undefined} aria-live="polite">
        <strong>{problem ?? describeRecurrence(value, start)}</strong>
        {!problem && note && <span>{note}</span>}
        {!problem && preview > 0 && (
          <span className="du-calendar-rule-dates">
            {next.slice(0, preview).map((date) => (
              <span key={date}>{relativeDay(date, today) ?? formatDate(date, date.slice(0, 4) === today.slice(0, 4) ? "medium" : "long")}</span>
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
};

export function RecurrenceField(props: RecurrenceFieldProps) {
  const { start, label = "重复", hideLabel, disabled, preview } = props;
  const id = useId();
  const [value, setValue] = useControlled<Recurrence | null>(props.value, props.defaultValue ?? null, props.onChange);
  const presets = commonRecurrences(start);
  const match = presets.find((preset) => sameRecurrence(preset.rule, value));
  const [custom, setCustom] = useState(false);
  const editing = !!value && (custom || !match);
  return (
    <div className="du-calendar-field">
      <label htmlFor={id} className={hideLabel ? "du-foundation-hidden" : "du-calendar-label"}>{label}</label>
      <NativeSelect size="sm" id={id} block disabled={disabled} value={editing ? "custom" : match?.key ?? "none"}
        onChange={(key) => {
          setCustom(key === "custom");
          if (key === "custom") { if (!value) setValue({ every: "week", weekdays: [weekdayOf(start)] }); }
          else setValue(presets.find((preset) => preset.key === key)?.rule ?? null);
        }}>
        {presets.map((preset) => <option key={preset.key} value={preset.key}>{preset.label}</option>)}
        <option value="custom">{editing && value ? `自定义：${describeRecurrence(value, start)}` : "自定义…"}</option>
      </NativeSelect>
      {editing && value && <RecurrenceEditor value={value} onChange={setValue} start={start} preview={preview} disabled={disabled} />}
    </div>
  );
}
