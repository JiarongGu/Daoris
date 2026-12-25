/* 日程的详情和编辑。Scheduler 自带它们，也可以单独放进自己的页面。 */
import { useId, useMemo, useState, type KeyboardEvent, type ReactNode } from "react";
import { Icon, type IconName } from "../foundation/icon.tsx";
import { Button, IconButton, TextButton } from "../foundation/button.tsx";
import { reasonOf } from "../foundation/utils.ts";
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

const HUES: { hue: EventHue; name: string }[] = [
  { hue: 1, name: "陶土" }, { hue: 2, name: "琥珀" }, { hue: 3, name: "橄榄" }, { hue: 4, name: "松绿" },
  { hue: 5, name: "湖蓝" }, { hue: 6, name: "靛青" }, { hue: 7, name: "紫藤" }, { hue: 8, name: "玫红" },
];
const REMINDERS = [{ value: "", label: "不提醒" }, { value: "0", label: "开始时" }, { value: "5", label: "提前 5 分钟" }, { value: "15", label: "提前 15 分钟" }, { value: "60", label: "提前 1 小时" }, { value: "1440", label: "提前 1 天" }];
const STATUSES: { value: EventStatus; label: string }[] = [{ value: "confirmed", label: "已确定" }, { value: "tentative", label: "暂定" }, { value: "done", label: "已完成" }, { value: "cancelled", label: "已取消" }];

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
};

export function EventEditor(props: EventEditorProps) {
  const { value, onSave, onCancel, onRemove, events = [], resources, onDraft, lockRepeat } = props;
  const settings = useCalendarSettings();
  const clock = props.clock ?? settings.clock;
  const id = useId();
  const [draft, setDraft] = useState(value);
  const [people, setPeople] = useState((value.people ?? []).join("、"));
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
  const orderProblem = !broken.end && (draft.allDay ? draft.end < draft.start : draft.end <= draft.start) ? "结束要晚于开始" : null;
  const problem = broken.start || broken.end ? "时间还没写好" : orderProblem ?? recurrenceProblem(draft.repeat ?? null, startDay);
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
    try { await result; } catch (error) { setFailure(reasonOf(error, "没有存下来，请再试一次")); } finally { setSaving(false); }
  };
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key === "Enter" && (event.ctrlKey || event.metaKey) && !isComposing(event)) { event.preventDefault(); void save(); }
  };

  return (
    <form className="du-calendar-editor" onKeyDown={onKeyDown} aria-busy={saving || undefined} noValidate onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); void save(); }}>
      <input data-autofocus="" className="du-calendar-editor-title" aria-label="标题" placeholder="写个标题" value={draft.title} autoComplete="off" maxLength={200} onChange={(event) => change({ title: event.target.value })}
        onKeyDown={(event) => { if (event.key === "Enter" && isComposing(event)) event.preventDefault(); }} />
      <div className="du-calendar-editor-when">
        {draft.allDay ? (
          <>
            <DateField label="开始" size="sm" required value={draft.start} onChange={setStart} />
            <DateField label="结束" size="sm" required value={draft.end} onChange={setEnd} error={orderProblem ?? undefined} />
          </>
        ) : (
          <>
            <DateTimeField label="开始" size="sm" required value={draft.start} zone={draft.zone} clock={clock} onChange={setStart}
              onZoneChange={draft.zone ? (next) => change({ zone: next }) : undefined} />
            <DateTimeField label="结束" size="sm" required value={draft.end} clock={clock} onChange={setEnd} error={orderProblem ?? undefined} />
          </>
        )}
        <div className="du-calendar-editor-checks">
          <label className="du-calendar-check"><input type="checkbox" checked={!!draft.allDay} onChange={(event) => setAllDay(event.target.checked)} />全天</label>
          {!draft.allDay && (
            <label className="du-calendar-check" title="不固定时区的日程，走到哪里都按当地的钟点">
              <input type="checkbox" checked={!!draft.zone} onChange={(event) => change({ zone: event.target.checked ? settings.timeZone : undefined })} />固定时区
            </label>
          )}
          <label className="du-calendar-check"><input type="checkbox" checked={!!draft.free} onChange={(event) => change({ free: event.target.checked || undefined })} />不占用时间</label>
        </div>
        {conflicts.length > 0 && (
          <p className="du-calendar-editor-conflict"><Icon name="warning" size="sm" />
            与{conflicts.slice(0, 2).map((item) => `“${eventTitle(item.event)}”`).join("、")}{conflicts.length > 2 ? `等 ${conflicts.length} 项` : ""}时间重叠
          </p>
        )}
      </div>
      {lockRepeat ? null : <RecurrenceField start={startDay} value={draft.repeat ?? null} onChange={(repeat) => change({ repeat: repeat ?? undefined })} preview={3} />}
      <div className="du-calendar-editor-line">
        <label htmlFor={`${id}-place`} className="du-calendar-label">地点</label>
        <input id={`${id}-place`} className="du-calendar-text" value={draft.place ?? ""} placeholder="会议室或链接" autoComplete="off" onChange={(event) => change({ place: event.target.value || undefined })} />
      </div>
      {!!resources?.length && (
        <div className="du-calendar-editor-line">
          <label htmlFor={`${id}-resource`} className="du-calendar-label">安排给</label>
          <select id={`${id}-resource`} className="du-calendar-select" data-wide="" value={draft.resource ?? ""} onChange={(event) => change({ resource: event.target.value || undefined })}>
            <option value="">未指定</option>
            {resources.map((resource) => <option key={resource.id} value={resource.id}>{resource.name}</option>)}
          </select>
        </div>
      )}
      <div role="radiogroup" aria-label="颜色" className="du-calendar-hues" onKeyDown={(event) => {
        const step = event.key === "ArrowRight" || event.key === "ArrowDown" ? 1 : event.key === "ArrowLeft" || event.key === "ArrowUp" ? -1 : 0;
        if (!step) return;
        event.preventDefault();
        const next = (((draft.hue ?? 1) - 1 + step + 8) % 8) + 1;
        change({ hue: next as EventHue });
        event.currentTarget.querySelectorAll<HTMLElement>("button")[next - 1]?.focus();
      }}>
        {HUES.map(({ hue, name }) => (
          <button key={hue} type="button" role="radio" aria-checked={(draft.hue ?? 1) === hue} tabIndex={(draft.hue ?? 1) === hue ? 0 : -1} aria-label={name} title={name} data-hue={hue} onClick={() => change({ hue })}>
            {(draft.hue ?? 1) === hue && <Icon name="check" size="xs" />}
          </button>
        ))}
      </div>
      {more ? (
        <>
          <div className="du-calendar-editor-line">
            <label htmlFor={`${id}-people`} className="du-calendar-label">参与的人</label>
            <input id={`${id}-people`} className="du-calendar-text" value={people} placeholder="用顿号分开" autoComplete="off" onChange={(event) => { setPeople(event.target.value); onDraft?.(draft); }} />
          </div>
          <div className="du-calendar-editor-pair">
            <div className="du-calendar-editor-line">
              <label htmlFor={`${id}-status`} className="du-calendar-label">状态</label>
              <select id={`${id}-status`} className="du-calendar-select" data-wide="" value={draft.status ?? "confirmed"} onChange={(event) => change({ status: event.target.value as EventStatus })}>
                {STATUSES.map((status) => <option key={status.value} value={status.value}>{status.label}</option>)}
              </select>
            </div>
            <div className="du-calendar-editor-line">
              <label htmlFor={`${id}-remind`} className="du-calendar-label">提醒</label>
              <select id={`${id}-remind`} className="du-calendar-select" data-wide="" value={draft.reminders?.[0] ?? ""} onChange={(event) => change({ reminders: event.target.value === "" ? undefined : [Number(event.target.value)] })}>
                {REMINDERS.map((item) => <option key={item.value} value={item.value}>{item.label}</option>)}
              </select>
            </div>
          </div>
          <div className="du-calendar-editor-line">
            <label htmlFor={`${id}-note`} className="du-calendar-label">备注</label>
            <textarea id={`${id}-note`} className="du-calendar-text" rows={3} value={draft.note ?? ""} onChange={(event) => change({ note: event.target.value || undefined })} />
          </div>
        </>
      ) : <TextButton onClick={() => setMore(true)}>参与的人、状态、提醒、备注</TextButton>}
      {failure && <p className="du-calendar-editor-failure" role="alert">{failure}</p>}
      <div className="du-calendar-editor-foot">
        {onRemove && <Button size="sm" tone="danger" disabled={saving} onClick={onRemove}>删除</Button>}
        <span className="du-calendar-editor-problem">{!orderProblem && problem}</span>
        <Button size="sm" disabled={saving} onClick={onCancel}>取消</Button>
        <Button type="submit" size="sm" variant="solid" busy={saving} busyLabel="正在保存" disabledReason={problem ?? undefined} hint="Ctrl+回车">保存</Button>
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
};

export function EventDetails({ occurrence, zone, clock = 24, resources, readOnly, onEdit, onDuplicate, onRemove, onClose, children }: EventDetailsProps) {
  const { event } = occurrence;
  const fixed = readOnly || event.locked;
  const away = !occurrence.allDay && event.zone && event.zone !== zone ? event.zone : null;
  const shift = away ? wallMinutes(convertWall(`${dayAt(occurrence.from)}T12:00`, zone, away)) - wallMinutes(`${dayAt(occurrence.from)}T12:00`) : 0;
  const lines: [IconName, ReactNode][] = [];
  if (event.repeat) lines.push(["repeat", describeRecurrence(event.repeat, dateOf(event.start))]);
  if (event.place) lines.push(["mapPin", event.place]);
  const resource = resources?.find((item) => item.id === event.resource);
  if (resource) lines.push(["calendar", resource.name]);
  if (event.people?.length) lines.push(["people", event.people.join("、")]);
  if (event.reminders?.length) lines.push(["bell", event.reminders.map((minutes) => REMINDERS.find((item) => item.value === String(minutes))?.label ?? `提前 ${minutes} 分钟`).join("、")]);
  if (event.link) lines.push(["link", /^https?:\/\//i.test(event.link) ? <a href={event.link} target="_blank" rel="noreferrer">{event.link}</a> : event.link]);
  if (event.note) lines.push(["lines", <span className="du-calendar-details-note">{event.note}</span>]);
  return (
    <article className="du-calendar-details" data-hue={event.hue}>
      <header>
        <i aria-hidden="true" />
        <div><h3 data-status={event.status}>{eventTitle(event)}</h3>
          <p>{spanText(occurrence, clock)}</p>
          {away && <p className="du-calendar-details-away">{zoneCity(away)}：{spanText({ from: occurrence.from + shift, to: occurrence.to + shift, allDay: false }, clock)}</p>}
        </div>
        {onClose && <IconButton size="sm" icon="close" label="关闭" onClick={onClose} />}
      </header>
      {(event.status && event.status !== "confirmed" || event.free || event.locked) && (
        <p className="du-calendar-details-tags">
          {event.status && event.status !== "confirmed" && <span data-status={event.status}>{STATUSES.find((status) => status.value === event.status)?.label}</span>}
          {event.free && <span>不占用时间</span>}
          {event.locked && <span><Icon name="lock" size="xs" />不能修改</span>}
        </p>
      )}
      {lines.length > 0 && <ul>{lines.map(([icon, content]) => <li key={icon}><Icon name={icon} size="md" /><span>{content}</span></li>)}</ul>}
      {children}
      {!fixed && (onEdit || onDuplicate || onRemove) && (
        <footer>
          {onEdit && <Button size="sm" icon="edit" data-autofocus="" onClick={onEdit}>修改</Button>}
          {onDuplicate && <Button size="sm" icon="copy" onClick={onDuplicate}>复制一份</Button>}
          {onRemove && <Button size="sm" tone="danger" icon="trash" onClick={onRemove}>删除</Button>}
        </footer>
      )}
    </article>
  );
}
