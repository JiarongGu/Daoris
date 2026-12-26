/* 日程的详情和编辑。Scheduler 自带它们，也可以单独放进自己的页面。 */
import { useCalendarWords, type CalendarWords } from "./words.ts";
import { Input, NativeSelect, Area } from "../foundation/input.tsx";
import { Checkbox } from "../forms/choice/Choice.tsx";
import { useId, useMemo, useState, type KeyboardEvent, type ReactNode } from "react";
import { Icon, type IconName } from "../foundation/icon.tsx";
import { Button, IconButton, TextButton } from "../foundation/button.tsx";
import { reasonOf, type RootProps, cx } from "../foundation/utils.ts";
import { addDays, addMinutes, dateOf, diffDays, joinDateTime, timeOf, wallMinutes, type Clock } from "./core/dates.ts";
import { conflictsWith, eventTitle, expandEvents, type CalendarEvent, type EventHue, type EventStatus, type Occurrence } from "./core/events.ts";
import { describeRecurrence, recurrenceProblem } from "./core/recurrence.ts";
import { convertWall, zoneCity } from "./core/zones.ts";
import { DateField, DateTimeField } from "./DateField.tsx";
import { isComposing } from "./parts/hooks.ts";
import { useCalendarSettings } from "./parts/settings.tsx";
import { RecurrenceField } from "./Recurrence.tsx";
import { dayAt, spanText, type Resource } from "./scheduler/shared.tsx";
import "./styles/base.css";
import "./styles/schedule.css";

const HUES = (w: CalendarWords): { hue: EventHue; name: string }[] => ([
  { hue: 1, name: w.clay }, { hue: 2, name: w.amber }, { hue: 3, name: w.olive }, { hue: 4, name: w.pine },
  { hue: 5, name: w.lake }, { hue: 6, name: w.indigo }, { hue: 7, name: w.wisteria }, { hue: 8, name: w.rose },
]);
const REMINDERS = (w: CalendarWords) => ([{ value: "", label: w.noReminder }, { value: "0", label: w.atStart }, { value: "5", label: w.before5 }, { value: "15", label: w.before15 }, { value: "60", label: w.beforeHour }, { value: "1440", label: w.beforeDay }]);
const STATUSES = (w: CalendarWords): { value: EventStatus; label: string }[] => ([{ value: "confirmed", label: w.confirmed }, { value: "tentative", label: w.tentative }, { value: "done", label: w.done }, { value: "cancelled", label: w.cancelled }]);

export type EventEditorProps = {
  value: CalendarEvent;
  /** 返回 Promise 时，等它完成；失败就把原因写在表单里，内容不丢 */
  onSave: (event: CalendarEvent) => void | Promise<void>;
  onCancel: () => void;
  onRemove?: () => void;
  /** 已有的日程，用来提醒冲突 */
  events?: readonly CalendarEvent[];
  resources?: readonly Resource[];
  /** 改动时随时告诉外面，用来在画面上预览 */
  onDraft?: (event: CalendarEvent) => void;
  clock?: Clock;
  /** 周期日程里正在改单独的一次，不能改规则 */
  lockRepeat?: boolean;
} & RootProps<HTMLFormElement>;

export function EventEditor(props: EventEditorProps) {
  const w = useCalendarWords();
  const { value, onSave, onCancel, onRemove, events = [], resources, onDraft, lockRepeat } = props;
  const settings = useCalendarSettings();
  const clock = props.clock ?? settings.clock;
  const id = useId();
  const [draft, setDraft] = useState(value);
  const [people, setPeople] = useState(w.list(value.people ?? []));
  const [more, setMore] = useState(!!(value.note || value.people?.length || value.status || value.link || value.reminders?.length));
  const [saving, setSaving] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  // 时间写到一半时 draft 里保留上一个好的值，但不让保存。
  const [broken, setBroken] = useState({ start: false, end: false });
  const zone = draft.zone ?? settings.timeZone;

  const change = (part: Partial<CalendarEvent>) => {
    const next = { ...draft, ...part };
    setDraft(next);
    onDraft?.(next);
  };
  const setAllDay = (allDay: boolean) => {
    if (allDay) {
      const start = dateOf(draft.start);
      const end = timeOf(draft.end) === "00:00" && dateOf(draft.end) > start ? addDays(dateOf(draft.end), -1) : dateOf(draft.end);
      change({ allDay, start, end });
    } else change({ allDay, start: joinDateTime(draft.start, "09:00"), end: joinDateTime(draft.end, "10:00") });
    setBroken({ start: false, end: false });
  };
  /** 挪开始时结束跟着挪，时长不变。 */
  const setStart = (start: string | null) => {
    setBroken({ ...broken, start: !start });
    if (!start) return;
    if (draft.allDay) change({ start, end: addDays(start, Math.max(0, diffDays(draft.start, draft.end))) });
    else change({ start, end: addMinutes(start, Math.max(5, wallMinutes(draft.end) - wallMinutes(draft.start))) });
  };
  const setEnd = (end: string | null) => { setBroken({ ...broken, end: !end }); if (end) change({ end }); };

  const startDay = dateOf(draft.start);
  const orderProblem = !broken.end && (draft.allDay ? draft.end < draft.start : draft.end <= draft.start) ? w.endLater : null;
  const problem = broken.start || broken.end ? w.timeUnfinished : orderProblem ?? recurrenceProblem(w, draft.repeat ?? null, startDay);
  const conflicts = useMemo(() => {
    if (draft.allDay || draft.free || orderProblem || !events.length) return [];
    const shown = expandEvents(events, { from: addDays(startDay, -1), to: addDays(dateOf(draft.end), 1), zone });
    return conflictsWith(shown, wallMinutes(draft.start), wallMinutes(draft.end), value.id, resources?.length ? draft.resource : undefined)
      .filter((item) => item.event.id !== value.series);
  }, [draft, events, zone, startDay, orderProblem, resources, value.id, value.series]);

  const save = async () => {
    if (problem || saving) return;
    const names = people.split(/[、,，;；\n]/).map((name) => name.trim()).filter(Boolean);
    const next: CalendarEvent = { ...draft, title: draft.title.trim(), people: names.length ? names : undefined };
    setFailure(null);
    const result = onSave(next);
    if (!(result instanceof Promise)) return;
    setSaving(true);
    try { await result; } catch (error) { setFailure(reasonOf(error, w.notSaved)); } finally { setSaving(false); }
  };
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key === "Enter" && (event.ctrlKey || event.metaKey) && !isComposing(event)) { event.preventDefault(); void save(); }
  };

  return (
    <form style={props.style} ref={props.ref} className={cx("du-calendar-editor", props.className)} onKeyDown={onKeyDown} aria-busy={saving || undefined} noValidate onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); void save(); }}>
      <input data-autofocus="" className="du-calendar-editor-title" aria-label={w.title} placeholder={w.writeTitle} value={draft.title} autoComplete="off" maxLength={200} onChange={(event) => change({ title: event.target.value })}
        onKeyDown={(event) => { if (event.key === "Enter" && isComposing(event)) event.preventDefault(); }} />
      <div className="du-calendar-editor-when">
        {draft.allDay ? (
          <>
            <DateField label={w.start} size="sm" required value={draft.start} onChange={setStart} />
            <DateField label={w.end} size="sm" required value={draft.end} onChange={setEnd} error={orderProblem ?? undefined} />
          </>
        ) : (
          <>
            <DateTimeField label={w.start} size="sm" required value={draft.start} zone={draft.zone} clock={clock} onChange={setStart}
              onZoneChange={draft.zone ? (next) => change({ zone: next }) : undefined} />
            <DateTimeField label={w.end} size="sm" required value={draft.end} clock={clock} onChange={setEnd} error={orderProblem ?? undefined} />
          </>
        )}
        <div className="du-calendar-editor-checks">
          <Checkbox size="sm" checked={!!draft.allDay} onChange={setAllDay} label={w.allDay} />
          {!draft.allDay && (
            <Checkbox size="sm" checked={!!draft.zone} onChange={(on) => change({ zone: on ? settings.timeZone : undefined })} label={w.fixedZone} />
          )}
          <Checkbox size="sm" checked={!!draft.free} onChange={(on) => change({ free: on || undefined })} label={w.keepsFree} />
        </div>
        {conflicts.length > 0 && (
          <p className="du-calendar-editor-conflict"><Icon name="warning" size="sm" />
            {w.overlapsWith}{w.list(conflicts.slice(0, 2).map((item) => `“${eventTitle(w, item.event)}”`))}{conflicts.length > 2 ? w.overlapMore(conflicts.length) : ""}{w.overlapEnd}
          </p>
        )}
      </div>
      {lockRepeat ? null : <RecurrenceField start={startDay} value={draft.repeat ?? null} onChange={(repeat) => change({ repeat: repeat ?? undefined })} preview={3} />}
      <div className="du-calendar-editor-line">
        <label htmlFor={`${id}-place`} className="du-calendar-label">{w.place}</label>
        <Input size="sm" id={`${id}-place`} value={draft.place ?? ""} placeholder={w.placeHint} autoComplete="off" onChange={(next) => change({ place: next || undefined })} />
      </div>
      {!!resources?.length && (
        <div className="du-calendar-editor-line">
          <label htmlFor={`${id}-resource`} className="du-calendar-label">{w.givenTo}</label>
          <NativeSelect size="sm" id={`${id}-resource`} block value={draft.resource ?? ""} onChange={(next) => change({ resource: next || undefined })}>
            <option value="">{w.notGiven}</option>
            {resources.map((resource) => <option key={resource.id} value={resource.id}>{resource.name}</option>)}
          </NativeSelect>
        </div>
      )}
      <div role="radiogroup" aria-label={w.colour} className="du-calendar-hues" onKeyDown={(event) => {
        const step = event.key === "ArrowRight" || event.key === "ArrowDown" ? 1 : event.key === "ArrowLeft" || event.key === "ArrowUp" ? -1 : 0;
        if (!step) return;
        event.preventDefault();
        const next = (((draft.hue ?? 1) - 1 + step + 8) % 8) + 1;
        change({ hue: next as EventHue });
        event.currentTarget.querySelectorAll<HTMLElement>("button")[next - 1]?.focus();
      }}>
        {HUES(w).map(({ hue, name }) => (
          <button key={hue} type="button" role="radio" aria-checked={(draft.hue ?? 1) === hue} tabIndex={(draft.hue ?? 1) === hue ? 0 : -1} aria-label={name} title={name} data-hue={hue} onClick={() => change({ hue })}>
            {(draft.hue ?? 1) === hue && <Icon name="check" size="xs" />}
          </button>
        ))}
      </div>
      {more ? (
        <>
          <div className="du-calendar-editor-line">
            <label htmlFor={`${id}-people`} className="du-calendar-label">{w.people}</label>
            <Input size="sm" id={`${id}-people`} value={people} placeholder={w.splitByComma} autoComplete="off" onChange={(next) => { setPeople(next); onDraft?.(draft); }} />
          </div>
          <div className="du-calendar-editor-pair">
            <div className="du-calendar-editor-line">
              <label htmlFor={`${id}-status`} className="du-calendar-label">{w.status}</label>
              <NativeSelect size="sm" id={`${id}-status`} block value={draft.status ?? "confirmed"} onChange={(next) => change({ status: next as EventStatus })}>
                {STATUSES(w).map((status) => <option key={status.value} value={status.value}>{status.label}</option>)}
              </NativeSelect>
            </div>
            <div className="du-calendar-editor-line">
              <label htmlFor={`${id}-remind`} className="du-calendar-label">{w.reminder}</label>
              <NativeSelect size="sm" id={`${id}-remind`} block value={draft.reminders?.[0] ?? ""} onChange={(next) => change({ reminders: next === "" ? undefined : [Number(next)] })}>
                {REMINDERS(w).map((item) => <option key={item.value} value={item.value}>{item.label}</option>)}
              </NativeSelect>
            </div>
          </div>
          <div className="du-calendar-editor-line">
            <label htmlFor={`${id}-note`} className="du-calendar-label">{w.note}</label>
            <Area size="sm" id={`${id}-note`} minRows={3} value={draft.note ?? ""} onChange={(next) => change({ note: next || undefined })} />
          </div>
        </>
      ) : <TextButton onClick={() => setMore(true)}>{w.moreFields}</TextButton>}
      {failure && <p className="du-calendar-editor-failure" role="alert">{failure}</p>}
      <div className="du-calendar-editor-foot">
        {onRemove && <Button size="sm" tone="danger" disabled={saving} onClick={onRemove}>{w.delete}</Button>}
        <span className="du-calendar-editor-problem">{!orderProblem && problem}</span>
        <Button size="sm" disabled={saving} onClick={onCancel}>{w.cancel}</Button>
        <Button type="submit" size="sm" variant="solid" busy={saving} busyLabel={w.saving} disabledReason={problem ?? undefined} hint={w.saveKey}>{w.save}</Button>
      </div>
    </form>
  );
}

/* ---------- 详情 ---------- */

export type EventDetailsProps = {
  occurrence: Occurrence;
  /** 看的人所在的时区 */
  zone: string;
  clock?: Clock;
  resources?: readonly Resource[];
  readOnly?: boolean;
  onEdit?: () => void;
  onDuplicate?: () => void;
  onRemove?: () => void;
  onClose?: () => void;
  /** 放在按钮上面的内容 */
  children?: ReactNode;
} & RootProps<HTMLElement>;

export function EventDetails({ occurrence, zone, clock = 24, resources, readOnly, onEdit, onDuplicate, onRemove, onClose, children, className, style, ref }: EventDetailsProps) {
  const w = useCalendarWords();
  const { event } = occurrence;
  const fixed = readOnly || event.locked;
  const away = !occurrence.allDay && event.zone && event.zone !== zone ? event.zone : null;
  const shift = away ? wallMinutes(convertWall(`${dayAt(occurrence.from)}T12:00`, zone, away)) - wallMinutes(`${dayAt(occurrence.from)}T12:00`) : 0;
  const lines: [IconName, ReactNode][] = [];
  if (event.repeat) lines.push(["repeat", describeRecurrence(w, event.repeat, dateOf(event.start))]);
  if (event.place) lines.push(["mapPin", event.place]);
  const resource = resources?.find((item) => item.id === event.resource);
  if (resource) lines.push(["calendar", resource.name]);
  if (event.people?.length) lines.push(["people", w.list(event.people)]);
  if (event.reminders?.length) lines.push(["bell", w.list(event.reminders.map((minutes) => REMINDERS(w).find((item) => item.value === String(minutes))?.label ?? w.minutesBefore(minutes)))]);
  if (event.link) lines.push(["link", /^https?:\/\//i.test(event.link) ? <a href={event.link} target="_blank" rel="noreferrer">{event.link}</a> : event.link]);
  if (event.note) lines.push(["lines", <span className="du-calendar-details-note">{event.note}</span>]);
  return (
    <article style={style} ref={ref} className={cx("du-calendar-details", className)} data-hue={event.hue}>
      <header>
        <i aria-hidden="true" />
        <div><h3 data-status={event.status}>{eventTitle(w, event)}</h3>
          <p>{spanText(w, occurrence, clock)}</p>
          {away && <p className="du-calendar-details-away">{zoneCity(w, away)}：{spanText(w, { from: occurrence.from + shift, to: occurrence.to + shift, allDay: false }, clock)}</p>}
        </div>
        {onClose && <IconButton size="sm" icon="close" label={w.close} onClick={onClose} />}
      </header>
      {(event.status && event.status !== "confirmed" || event.free || event.locked) && (
        <p className="du-calendar-details-tags">
          {event.status && event.status !== "confirmed" && <span data-status={event.status}>{STATUSES(w).find((status) => status.value === event.status)?.label}</span>}
          {event.free && <span>{w.keepsFree}</span>}
          {event.locked && <span><Icon name="lock" size="xs" />{w.cannotEdit}</span>}
        </p>
      )}
      {lines.length > 0 && <ul>{lines.map(([icon, content]) => <li key={icon}><Icon name={icon} size="md" /><span>{content}</span></li>)}</ul>}
      {children}
      {!fixed && (onEdit || onDuplicate || onRemove) && (
        <footer>
          {onEdit && <Button size="sm" icon="edit" data-autofocus="" onClick={onEdit}>{w.edit}</Button>}
          {onDuplicate && <Button size="sm" icon="copy" onClick={onDuplicate}>{w.duplicate}</Button>}
          {onRemove && <Button size="sm" tone="danger" icon="trash" onClick={onRemove}>{w.delete}</Button>}
        </footer>
      )}
    </article>
  );
}
