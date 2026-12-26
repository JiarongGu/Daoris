/*
  可以直接操作的日程：日、三日、工作周、周、月、列表、全年。
  数据由使用者保管。每次操作给出一条变更，返回 Promise 时先照改过的样子画出来，失败了退回并说明。
*/
import { useCalendarWords, type CalendarWords } from "./words.ts";
import { Chip } from "../foundation/chip.tsx";
import { CheckInput } from "../foundation/check.tsx";
import { useCallback, useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton, TextButton } from "../foundation/button.tsx";
import { useModal } from "../foundation/modal.ts";
import { reasonOf, type RootProps, cx } from "../foundation/utils.ts";
import {
  addDays, addMonths, DAY_MINUTES, dateOf, dayNumber, eachDate, firstOfMonth, formatDate, formatMonth, formatRange, isoWeek, lastOfMonth, monthOf, monthWeeks,
  startOfWeek, wallMinutes, weekdayName, weekdayOf, type Clock, type DateRange, type DateText, type Weekday,
} from "./core/dates.ts";
import {
  applyScheduleChange, eventTitle, expandEvents, moveOccurrence, newEventId, occurrenceEvent, type CalendarEvent, type ChangeScope, type Occurrence, type ScheduleChange,
} from "./core/events.ts";
import type { WeekHours } from "./core/hours.ts";
import type { DayMark } from "./core/lunar.ts";
import { sameRecurrence } from "./core/recurrence.ts";
import { toWall } from "./core/zones.ts";
import { Calendar } from "./Calendar.tsx";
import { EventDetails, EventEditor } from "./EventEditor.tsx";
import { isComposing, useControlled, useLatest } from "./parts/hooks.ts";
import { Popover } from "./parts/Popover.tsx";
import { useCalendarSettings, useNow } from "./parts/settings.tsx";
import { Agenda, YearGrid } from "./scheduler/lists.tsx";
import { MonthGrid } from "./scheduler/MonthGrid.tsx";
import { ScheduleContext, spanText, type Draft, type Resource, type ScheduleContextValue } from "./scheduler/shared.tsx";
import { TimeGrid, type GridColumn } from "./scheduler/TimeGrid.tsx";
import "./styles/base.css";
import { Segments } from "../foundation/segments.tsx";
import "./styles/schedule.css";

export type ScheduleView = "day" | "days" | "workweek" | "week" | "month" | "agenda" | "year";

const VIEWS = (w: CalendarWords): Record<ScheduleView, { label: string; key: string }> => ({
  day: { label: w.day, key: "d" }, days: { label: w.threeDays, key: "x" }, workweek: { label: w.workWeek, key: "o" }, week: { label: w.week, key: "w" },
  month: { label: w.month, key: "m" }, agenda: { label: w.agenda, key: "a" }, year: { label: w.year, key: "y" },
});

export type SchedulerProps = {
  events: readonly CalendarEvent[];
  /** 每次操作给一条变更。用 applyScheduleChange 应用它，或者发给服务，成功后再更新 events */
  onChange?: (change: ScheduleChange) => void | Promise<unknown>;
  view?: ScheduleView;
  defaultView?: ScheduleView;
  onViewChange?: (view: ScheduleView) => void;
  /** 工具栏里列出哪些视图 */
  views?: readonly ScheduleView[];
  date?: DateText;
  defaultDate?: DateText;
  onDateChange?: (date: DateText) => void;
  /** 画面覆盖的日期变了，适合在这时取数据 */
  onRangeChange?: (range: DateRange) => void;
  timeZone?: string;
  /** 时间格左侧再列出几个时区 */
  extraZones?: readonly string[];
  /** 日视图里并排的人或会议室 */
  resources?: readonly Resource[];
  /** 工作时间，以外的地方压暗 */
  hours?: WeekHours;
  /** 拖动对齐到多少分钟，默认 15 */
  step?: number;
  startHour?: number;
  weekStart?: Weekday;
  weekNumbers?: boolean;
  clock?: Clock;
  lunar?: boolean;
  marks?: readonly DayMark[];
  readOnly?: boolean;
  loading?: boolean;
  error?: ReactNode;
  onRetry?: () => void;
  onUndo?: () => void;
  onRedo?: () => void;
  canUndo?: boolean;
  canRedo?: boolean;
  /** 点开日程时先问这里。返回 true 表示自己处理，不弹出自带的详情 */
  onOpen?: (occurrence: Occurrence) => boolean | void;
  /** 日程块里画什么。返回 null 用自带的 */
  renderEvent?: (occurrence: Occurrence) => ReactNode;
  /** 详情里按钮上面再放些什么 */
  renderDetails?: (occurrence: Occurrence) => ReactNode;
  /** 工具栏右边 */
  actions?: ReactNode;
  label?: string;
  className?: string;
};

type Panel =
  | { kind: "details"; occurrence: Occurrence }
  | { kind: "edit"; occurrence: Occurrence | null; event: CalendarEvent };

export function Scheduler(props: SchedulerProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const {
    events, onChange, views = ["day", "week", "month", "agenda"], onRangeChange, extraZones, resources, hours, step = 15, startHour, weekNumbers, readOnly = false,
    loading, error, onRetry, onUndo, onRedo, canUndo = false, canRedo = false, onOpen, renderEvent, renderDetails, actions, label = w.schedule, className = "",
  } = props;
  const zone = props.timeZone ?? settings.timeZone;
  const clock = props.clock ?? settings.clock;
  const weekStart = props.weekStart ?? settings.weekStart;
  const lunar = props.lunar ?? settings.lunar;
  const markList = props.marks ?? settings.marks;
  const now = useNow();
  const wallNow = toWall(now, zone);
  const today = dateOf(wallNow);
  const [view, setView] = useControlled<ScheduleView>(props.view, props.defaultView ?? views[0] ?? "week", props.onViewChange);
  const [date, setDate] = useControlled<DateText>(props.date, props.defaultDate ?? today, props.onDateChange);

  const root = useRef<HTMLDivElement>(null);
  const title = useRef<HTMLButtonElement>(null);
  const [panel, setPanel] = useState<Panel | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [ask, setAsk] = useState<ScheduleChange | null>(null);
  const [jump, setJump] = useState(false);
  const [agendaDays, setAgendaDays] = useState(30);
  const [waiting, setWaiting] = useState<readonly ScheduleChange[]>([]);
  const [failure, setFailure] = useState<{ change: ScheduleChange; reason: string } | null>(null);
  const [spoken, setSpoken] = useState("");
  const refocus = useRef<string | null>(null);
  // 表单改过还没保存时，点到外面先问一句，不直接丢掉。
  const dirty = useRef(false);
  const [leaving, setLeaving] = useState(false);

  /* ---------- 画面覆盖哪几天 ---------- */

  const range = useMemo<DateRange>(() => {
    if (view === "day") return { start: date, end: date };
    if (view === "days") return { start: date, end: addDays(date, 2) };
    if (view === "workweek") { const monday = startOfWeek(date, 1); return { start: monday, end: addDays(monday, 4) }; }
    if (view === "week") { const start = startOfWeek(date, weekStart); return { start, end: addDays(start, 6) }; }
    if (view === "month") { const weeks = monthWeeks(monthOf(date), weekStart, false); return { start: weeks[0][0], end: weeks[weeks.length - 1][6] }; }
    if (view === "year") return { start: `${date.slice(0, 4)}-01-01`, end: `${date.slice(0, 4)}-12-31` };
    return { start: date, end: addDays(date, agendaDays - 1) };
  }, [view, date, weekStart, agendaDays]);
  const latestRange = useLatest(onRangeChange);
  useEffect(() => { latestRange.current?.({ start: range.start, end: range.end }); }, [latestRange, range.start, range.end]);

  const move = (count: number) => {
    if (view === "month") setDate(addMonths(date, count));
    else if (view === "year") setDate(addMonths(date, count * 12));
    else setDate(addDays(date, count * { day: 1, days: 3, workweek: 7, week: 7, agenda: 7 }[view]));
  };
  const heading = view === "day" ? `${formatDate(w, date)} ${weekdayName(w, weekdayOf(date))}` : view === "month" ? formatMonth(w, monthOf(date)) : view === "year" ? w.yearOf(Number(date.slice(0, 4))) : formatRange(w, range);

  /* ---------- 还没存好的变更先画出来 ---------- */

  const shown = useMemo(() => {
    let list: readonly CalendarEvent[] = events;
    for (const change of waiting) if (change.kind !== "create" || !list.some((event) => event.id === change.event.id)) list = applyScheduleChange(list, change);
    // 问“改哪些”的时候，先让这一次停在新位置上。
    if (ask?.kind === "update") list = applyScheduleChange(list, { ...ask, scope: "one" });
    return list;
  }, [events, waiting, ask]);
  const occurrences = useMemo(() => expandEvents(shown, { from: range.start, to: range.end, zone }), [shown, range, zone]);
  // 单独改一次会拆出一项新的，编号的写法和 applyScheduleChange 一致。
  const pending = useMemo(() => new Set(waiting.map((change) => (change.kind === "create" ? change.event.id
    : change.at && change.scope !== "all" ? `${change.before.id}@${change.at}${change.scope === "following" ? "+" : ""}` : change.before.id))), [waiting]);
  const marks = useMemo(() => new Map(markList.map((mark) => [mark.date, mark])), [markList]);

  const commit = (change: ScheduleChange): void | Promise<void> => {
    setFailure(null);
    const result = onChange?.(change);
    if (!(result instanceof Promise)) return;
    setWaiting((list) => [...list, change]);
    const finish = () => setWaiting((list) => list.filter((item) => item !== change));
    return result.then(finish, (reason: unknown) => {
      finish();
      setFailure({ change, reason: reasonOf(reason, w.noConnection) });
    });
  };
  /** 周期日程先问清改哪些，其余直接提交。 */
  const request = (change: ScheduleChange) => {
    if (change.kind !== "create" && change.at && change.before.repeat) setAsk(change);
    else void commit(change);
  };

  const close = () => { dirty.current = false; setLeaving(false); setPanel(null); setDraft(null); };
  const dismiss = () => { if (dirty.current) setLeaving(true); else close(); };
  const blankEvent = (target: Draft): CalendarEvent => {
    const base = { event: { id: newEventId(), title: "", start: "", end: "", resource: target.resource } as CalendarEvent, at: null, key: "", allDay: target.allDay, from: target.from, to: target.to };
    return moveOccurrence(base, target.from, target.to, target.allDay, zone);
  };

  const context: ScheduleContextValue = {
    zone, clock, today, nowAt: wallMinutes(wallNow), step, readOnly: readOnly || !onChange, lunar, marks, hours,
    active: panel?.occurrence?.key ?? null, pending, draft, renderEvent,
    onOpen: (occurrence) => {
      // 正在写的还没保存，先处理完那边。
      if (dirty.current) { setLeaving(true); return; }
      if (onOpen?.(occurrence)) return;
      setDraft(null);
      setPanel({ kind: "details", occurrence });
    },
    onCreate: (target) => {
      if (dirty.current) { setLeaving(true); return; }
      setDraft(target);
      setPanel({ kind: "edit", occurrence: null, event: blankEvent(target) });
    },
    onMove: (occurrence, target) => {
      const event = moveOccurrence(occurrence, target.from, target.to, target.allDay, zone);
      refocus.current = occurrence.key;
      // 开着的详情说的是旧时间，挪走之后就收起来。
      if (!dirty.current) close();
      request({ kind: "update", scope: "all", at: occurrence.at, before: occurrence.event, event: { ...event, resource: target.resource } });
      setSpoken(w.movedTo(eventTitle(w, event), spanText(w, target, clock)));
    },
    onCopy: (occurrence, target) => {
      const event = moveOccurrence(occurrence, target.from, target.to, target.allDay, zone);
      void commit({ kind: "create", event: { ...event, id: newEventId(), repeat: undefined, series: undefined, resource: target.resource } });
    },
    onRemove: (occurrence) => { close(); request({ kind: "remove", scope: "all", at: occurrence.at, before: occurrence.event }); },
    onDay: (next) => { setDate(next); setView("day"); },
    say: setSpoken,
  };

  // 键盘移动之后，日程换了位置，焦点跟过去。
  useEffect(() => {
    if (!refocus.current || ask) return;
    const key = refocus.current;
    refocus.current = null;
    if (document.activeElement === document.body) root.current?.querySelector<HTMLElement>(`[data-occurrence="${CSS.escape(key)}"]`)?.focus({ preventScroll: true });
  }, [occurrences, ask]);

  const anchor = useCallback(() => {
    const key = panel?.occurrence?.key;
    return root.current?.querySelector(key ? `[data-occurrence="${CSS.escape(key)}"]` : "[data-draft]");
  }, [panel]);

  const saveEdit = (event: CalendarEvent): void | Promise<void> => {
    const occurrence = panel?.occurrence;
    if (occurrence) {
      const same = JSON.stringify(event) === JSON.stringify(occurrenceEvent(occurrence));
      close();
      if (!same) request({ kind: "update", scope: "all", at: occurrence.at, before: occurrence.event, event });
      return;
    }
    close();
    void commit({ kind: "create", event });
  };
  const reviseDraft = (event: CalendarEvent) => {
    dirty.current = true;
    setLeaving(false);
    // 正在新建的，画面上那块跟着表单变。
    if (panel?.occurrence) return;
    const [preview] = expandEvents([{ ...event, repeat: undefined }], { from: addDays(dateOf(event.start), -2), to: addDays(dateOf(event.end), 2), zone });
    if (preview) setDraft({ from: preview.from, to: preview.to, allDay: preview.allDay, resource: event.resource, hue: event.hue, title: event.title });
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const target = event.target as HTMLElement;
    if (isComposing(event) || event.defaultPrevented || target.closest("input, textarea, select, [popover], dialog, [role=spinbutton]")) return;
    const key = event.key.toLowerCase();
    if (event.ctrlKey || event.metaKey) {
      if (key === "z" && !event.shiftKey && onUndo) { event.preventDefault(); if (canUndo) onUndo(); }
      if ((key === "y" || (key === "z" && event.shiftKey)) && onRedo) { event.preventDefault(); if (canRedo) onRedo(); }
      return;
    }
    if (event.altKey) return;
    const next = views.find((item) => VIEWS(w)[item].key === key);
    if (next) { event.preventDefault(); setView(next); }
    else if (key === "t") { event.preventDefault(); setDate(today); }
    else if (key === "j" || key === "k") { event.preventDefault(); move(key === "j" ? 1 : -1); }
    else if (key === "n" && !context.readOnly) {
      event.preventDefault();
      const day = date >= range.start && date <= range.end ? date : range.start;
      const from = day === today ? Math.min(DAY_MINUTES - 60, Math.ceil((wallMinutes(wallNow) % DAY_MINUTES) / 30) * 30) : 540;
      context.onCreate({ from: dayNumber(day) * DAY_MINUTES + from, to: dayNumber(day) * DAY_MINUTES + from + 60, allDay: false });
    }
  };

  const columns = useMemo<GridColumn[]>(() => (view === "day" && resources?.length
    ? resources.map((resource) => ({ key: `${date}-${resource.id}`, date, resource }))
    : view === "month" || view === "agenda" || view === "year" ? [] : eachDate(range).map((day) => ({ key: day, date: day }))),
  [view, resources, date, range]);
  const unassigned = view === "day" && resources?.length ? occurrences.filter((item) => !resources.some((resource) => resource.id === item.event.resource)) : [];
  const panelOccurrence = panel?.occurrence && (occurrences.find((item) => item.key === panel.occurrence!.key) ?? panel.occurrence);

  return (
    <ScheduleContext value={context}>
      <div ref={root} className={`du-calendar-schedule ${className}`} data-schedule="" data-view={view} role="region" aria-label={label} aria-busy={loading || undefined} onKeyDown={onKeyDown}>
        <header className="du-calendar-toolbar">
          <Button size="sm" hint={w.keyT} disabled={date === today} onClick={() => setDate(today)}>{w.today}</Button>
          <span className="du-calendar-toolbar-move">
            <IconButton size="sm" icon="chevronLeft" label={w.earlier} shortcut="K" onClick={() => move(-1)} />
            <IconButton size="sm" icon="chevronRight" label={w.later} shortcut="J" onClick={() => move(1)} />
          </span>
          <button ref={title} type="button" className="du-calendar-toolbar-title" aria-haspopup="dialog" aria-expanded={jump} onClick={() => setJump(!jump)}>
            <strong aria-live="polite">{heading}</strong>
            {(view === "week" || view === "workweek") && <span>{w.weekOf(isoWeek(date).week)}</span>}<Icon name="chevronDown" size="sm" />
          </button>
          <Popover open={jump} anchor={title} onClose={() => setJump(false)} label={w.goToDay}>
            <Calendar value={date} autoFocus label={w.goToDay} weekStart={weekStart} onChange={(next) => { if (next) setDate(next); setJump(false); }} />
          </Popover>
          {loading && <span className="du-calendar-toolbar-loading" role="status">{w.updating}</span>}
          <span className="du-calendar-toolbar-end">
            {(onUndo || onRedo) && (
              <span className="du-calendar-toolbar-move">
                <IconButton size="sm" icon="undo" label={w.undo} shortcut="Mod+Z" disabled={!canUndo} onClick={onUndo} />
                <IconButton size="sm" icon="redo" label={w.redo} shortcut="Mod+Y" disabled={!canRedo} onClick={onRedo} />
              </span>
            )}
            {views.length > 1 && <Segments label={w.view} value={view} onChange={setView} size="md" options={views.map((item) => ({ value: item, label: VIEWS(w)[item].label, hint: w.keyIs(VIEWS(w)[item].key.toUpperCase()) }))} />}
            {actions}
          </span>
        </header>
        {failure && (
          <div className="du-calendar-banner" role="alert"><Icon name="warning" size="md" />
            <span>{w.eventNotSaved(eventTitle(w, failure.change.kind === "remove" ? failure.change.before : failure.change.event))}{failure.reason}</span>
            <TextButton onClick={() => void commit(failure.change)}>{w.tryAgain}</TextButton>
            <TextButton onClick={() => setFailure(null)}>{w.dropChange}</TextButton>
          </div>
        )}
        {unassigned.length > 0 && (
          <div className="du-calendar-banner" data-tone="quiet"><span>{w.notAssigned(unassigned.length)}</span>
            {unassigned.slice(0, 3).map((item) => <Chip key={item.key} size="xs" data-occurrence={item.key} onClick={() => context.onOpen(item)}>{eventTitle(w, item.event)}</Chip>)}
          </div>
        )}
        {error ? (
          <div className="du-calendar-state du-calendar-schedule-body" role="alert"><Icon name="warning" size="lg" /><span>{error}</span>{onRetry && <Button size="sm" onClick={onRetry}>{w.tryAgain}</Button>}</div>
        ) : (
          <div className="du-calendar-schedule-body" data-loading={loading ? "" : undefined}>
            {columns.length > 0 && <TimeGrid columns={columns} occurrences={occurrences} extraZones={extraZones} startHour={startHour} />}
            {view === "month" && <MonthGrid month={monthOf(date)} occurrences={occurrences} weekStart={weekStart} weekNumbers={weekNumbers}
              onMonthChange={(month) => setDate(date.slice(8) > lastOfMonth(month).slice(8) ? lastOfMonth(month) : `${firstOfMonth(month).slice(0, 8)}${date.slice(8)}`)} />}
            {view === "agenda" && <Agenda range={range} occurrences={occurrences} onLoadMore={() => setAgendaDays(agendaDays + 30)} />}
            {view === "year" && <YearGrid year={Number(date.slice(0, 4))} occurrences={occurrences} weekStart={weekStart} />}
          </div>
        )}
        <Popover key={panel ? `${panel.kind}-${panel.kind === "details" ? panel.occurrence.key : panel.occurrence?.key ?? panel.event.id}` : "none"} open={!!panel} anchor={anchor} onClose={dismiss} placement="right-start"
          label={panel?.kind === "edit" ? (panel.occurrence ? w.editEvent : w.newEvent) : w.eventDetails} className="du-calendar-panel-pop">
          {panel?.kind === "details" && panelOccurrence && (
            <EventDetails occurrence={panelOccurrence} zone={zone} clock={clock} resources={resources} readOnly={context.readOnly} onClose={close}
              onEdit={() => setPanel({ kind: "edit", occurrence: panelOccurrence, event: occurrenceEvent(panelOccurrence) })}
              onDuplicate={() => { close(); void commit({ kind: "create", event: { ...occurrenceEvent(panelOccurrence), id: newEventId(), repeat: undefined, series: undefined, title: w.copyOf(panelOccurrence.event.title) } }); }}
              onRemove={() => context.onRemove(panelOccurrence)}>
              {renderDetails?.(panelOccurrence)}
            </EventDetails>
          )}
          {panel?.kind === "edit" && leaving && (
            <div className="du-calendar-banner" role="alert"><span>{w.unsaved}</span>
              <TextButton onClick={() => setLeaving(false)}>{w.keepEditing}</TextButton>
              <TextButton tone="danger" onClick={close}>{w.discard}</TextButton>
            </div>
          )}
          {panel?.kind === "edit" && (
            <EventEditor value={panel.event} events={events} resources={resources} clock={clock} onSave={saveEdit} onCancel={close} onDraft={reviseDraft}
              onRemove={panel.occurrence ? () => context.onRemove(panel.occurrence!) : undefined} />
          )}
        </Popover>
        {ask && <ScopeDialog change={ask} onCancel={() => setAsk(null)} onSelect={(scope) => { setAsk(null); void commit({ ...ask, scope } as ScheduleChange); }} />}
        <span className="du-foundation-hidden" role="status">{spoken}</span>
      </div>
    </ScheduleContext>
  );
}

/* ---------- 周期日程改哪些 ---------- */

export type ScopeDialogProps = { change: ScheduleChange; onSelect: (scope: ChangeScope) => void; onCancel: () => void } & Pick<RootProps, "className" | "style">;

export function ScopeDialog({ change, onSelect, onCancel, className, style }: ScopeDialogProps) {
  const w = useCalendarWords();
  const id = useId();
  const [scope, setScope] = useState<ChangeScope>("one");
  const modal = useModal({ onLeave: onCancel, outside: true });
  if (change.kind === "create") return null;
  const removing = change.kind === "remove";
  // 规则本身改了，只改一次说不通。
  const ruleChanged = change.kind === "update" && !sameRecurrence(change.event.repeat, change.before.repeat);
  const options: { value: ChangeScope; label: string; description: string }[] = [
    { value: "one", label: w.onlyThis, description: change.at ? formatDate(w, change.at, "full") : "" },
    { value: "following", label: w.thisAndLater, description: w.earlierStay },
    { value: "all", label: w.all, description: removing ? w.deleteSeries : w.changeSeries },
  ];
  const usable = ruleChanged ? options.slice(1) : options;
  const chosen = usable.some((option) => option.value === scope) ? scope : usable[0].value;
  return (
    <dialog style={style} {...modal} className={cx("du-calendar-scope", className)} aria-labelledby={id}>
      <form onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); onSelect(chosen); }}>
        <h3 id={id}>{removing ? w.delete : w.edit}{w.repeating(eventTitle(w, change.before))}</h3>
        <div role="radiogroup" aria-labelledby={id}>
          {usable.map((option, index) => (
            <label key={option.value}>
              <CheckInput type="radio" name={id} value={option.value} checked={chosen === option.value} data-autofocus={index === 0 ? "" : undefined} onChange={() => setScope(option.value)} />
              <span><strong>{option.label}</strong><span>{option.description}</span></span>
            </label>
          ))}
        </div>
        <footer>
          <Button size="sm" onClick={onCancel}>{w.cancel}</Button>
          <Button size="sm" variant="solid" tone={removing ? "danger" : undefined} type="submit">{removing ? w.delete : w.edit}</Button>
        </footer>
      </form>
    </dialog>
  );
}

/* ---------- 自己保管日程时用的状态 ---------- */

type History = { past: readonly CalendarEvent[][]; present: CalendarEvent[]; future: readonly CalendarEvent[][] };

/** 在内存里管理日程，带撤销和重做。把 props 直接展开给 Scheduler。 */
export function useSchedule(initial: readonly CalendarEvent[] | (() => readonly CalendarEvent[]), limit = 50) {
  const [state, setState] = useState<History>(() => ({ past: [], present: [...(typeof initial === "function" ? initial() : initial)], future: [] }));
  const apply = useCallback((change: ScheduleChange) => setState(({ past, present }) => ({
    past: [...past, present].slice(-limit), present: applyScheduleChange(present, change), future: [],
  })), [limit]);
  const undo = useCallback(() => setState((old) => (old.past.length
    ? { past: old.past.slice(0, -1), present: old.past[old.past.length - 1], future: [old.present, ...old.future] } : old)), []);
  const redo = useCallback(() => setState((old) => (old.future.length
    ? { past: [...old.past, old.present], present: old.future[0], future: old.future.slice(1) } : old)), []);
  const reset = useCallback((events: readonly CalendarEvent[]) => setState({ past: [], present: [...events], future: [] }), []);
  return {
    events: state.present, apply, undo, redo, reset,
    props: { events: state.present, onChange: apply, onUndo: undo, onRedo: redo, canUndo: state.past.length > 0, canRedo: state.future.length > 0 },
  };
}
