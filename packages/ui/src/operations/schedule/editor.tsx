// 新建和修改一件定时工作。写的时候就看得见接下来几次在哪一刻，保存前把说不通的地方指出来。
import { useMergedRef } from "../../foundation/hooks.ts";
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useId, useMemo, useRef, useState, type FormEvent, type ReactNode } from "react";
import { isEveryDay, isWorkdays, workdays, type RuleCheck, type ScheduleRule } from "../core/schedule.ts";
import { moment, momentText } from "../core/time.ts";
import { addDays, joinDateTime, todayIn, type Weekday } from "../core/dates.ts";
import { useClock, useOperationsSettings, useWords } from "../settings.tsx";
import type { Handled, Participant, PlaceData } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Problem } from "../parts/bits.tsx";
import { Button, Chips, DateTimeField, Field, IconButton, NumberField, Segmented, Select, TextArea, TextField, TimeField, TimeRangeField, ZonePicker } from "../parts/shared.ts";
import type { Missed, Overlap } from "./schedule.tsx";
import "../base.css";
import "./schedule.css";

export interface ScheduleDraft {
  title: string;
  prompt: string;
  rule: ScheduleRule;
  zone: string;
  who?: string;
  place?: string;
  overlap: Overlap;
  missed: Missed;
}

export interface RuleFieldProps extends RootProps {
  value: ScheduleRule;
  onChange: (rule: ScheduleRule) => void;
  zone: string;
  /** 可以等的事。不给就没有“等一件事”。 */
  events?: readonly { id: string; label: string }[];
  disabled?: boolean;
}

type Kind = Exclude<ScheduleRule["kind"], "manual">;

/** 什么时候跑。换一种方式再换回来，刚才填的还在。 */
export function RuleField({ value, onChange, zone, events, disabled, className, style, ref }: RuleFieldProps) {
  const words = useWords(), w = words.schedule, now = useClock(), kept = useRef<Partial<Record<Kind, ScheduleRule>>>({});
  const fresh = (kind: Kind): ScheduleRule => {
    switch (kind) {
      case "daily": return { kind, times: ["09:00"], weekdays: workdays };
      case "interval": return { kind, minutes: 60, from: "09:00", until: "18:00", weekdays: workdays };
      case "monthly": return { kind, days: [1], times: ["09:00"] };
      case "once": return { kind, at: joinDateTime(addDays(todayIn(zone, now), 1), "09:00") };
      case "event": return { kind, event: events?.[0]?.id ?? "", label: events?.[0]?.label ?? "" };
    }
  };
  const swap = (kind: Kind) => {
    if (value.kind !== "manual") kept.current[value.kind] = value;
    onChange(kept.current[kind] ?? fresh(kind));
  };
  const kinds = (["daily", "interval", "monthly", "once", "event"] as const).filter((kind) => kind !== "event" || events?.length);
  const days = value.kind === "daily" || value.kind === "interval" ? value.weekdays ?? [1, 2, 3, 4, 5, 6, 0] as readonly Weekday[] : [];
  const setDays = (next: readonly Weekday[]) => {
    if (value.kind !== "daily" && value.kind !== "interval") return;
    const { weekdays: _, ...rest } = value;
    onChange(next.length === 7 ? rest : { ...rest, weekdays: next });
  };
  // 没写完时时段是空的：记成空字，规则就会被认成没填对；整天不必写出来。
  const setSpan = (span: { start: string; end: string } | null) => {
    if (value.kind !== "interval") return;
    const { from: _from, until: _until, ...rest } = value;
    onChange(!span ? { ...rest, from: "", until: "" } : span.start === "00:00" && span.end === "24:00" ? rest : { ...rest, from: span.start, until: span.end });
  };
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-rule", className)}>
      <Segmented<Kind> block aria-label={w.when} value={value.kind === "manual" ? "daily" : value.kind} disabled={disabled} onChange={swap} options={kinds.map((kind) => ({ value: kind, label: w.kinds[kind] }))} />
      {value.kind === "interval" && (
        <div className="du-operations-rule-line">
          <span>{w.every}</span><NumberField aria-label={w.minutes} value={value.minutes} min={5} max={1440} step={5} disabled={disabled} onChange={(minutes: number | null) => onChange({ ...value, minutes: minutes ?? 0 })} /><span>{w.minutesUnit}</span>
          <TimeRangeField hideLabel label={w.span} disabled={disabled} showLength={false} value={value.from === "" ? null : { start: value.from ?? "00:00", end: value.until ?? "24:00" }} onChange={setSpan} />
        </div>
      )}
      {value.kind === "monthly" && (
        <Chips aria-label={w.monthDays} className="du-operations-days" value={value.days.map(String)} disabled={disabled} onChange={(next: string[]) => onChange({ ...value, days: next.map(Number) })}
          options={[...Array.from({ length: 31 }, (_, at) => ({ value: String(at + 1), label: String(at + 1) })), { value: "-1", label: w.lastDay }]} />
      )}
      {(value.kind === "daily" || value.kind === "monthly") && (
        <div className="du-operations-rule-line">
          {value.times.map((time, at) => (
            <span key={at} className="du-operations-rule-time">
              <TimeField hideLabel label={w.timeAt(at + 1)} value={time || null} disabled={disabled} onChange={(next) => onChange({ ...value, times: value.times.map((one, own) => (own === at ? next ?? "" : one)) })} />
              {value.times.length > 1 && <IconButton size="sm" icon="close" label={w.removeTime(time)} disabled={disabled} onClick={() => onChange({ ...value, times: value.times.filter((_, own) => own !== at) })} />}
            </span>
          ))}
          {value.times.length < 12 && <Button size="sm" variant="ghost" icon="plus" disabled={disabled} onClick={() => {
            // 接着最后一个往后三小时，过了零点就从头找一个没用过的整点。
            const last = Number(value.times[value.times.length - 1]?.slice(0, 2)) || 6, used = new Set(value.times);
            const hour = [last + 3, ...Array.from({ length: 24 }, (_, one) => (9 + one) % 24)].map((one) => `${String(one).padStart(2, "0")}:00`).find((one) => one < "24" && !used.has(one));
            if (hour) onChange({ ...value, times: [...value.times, hour] });
          }}>{w.addTime}</Button>}
        </div>
      )}
      {(value.kind === "daily" || value.kind === "interval") && (
        <div className="du-operations-rule-line">
          <Chips aria-label={w.weekdays} value={days.map(String)} disabled={disabled} onChange={(next: string[]) => setDays(next.map((one) => Number(one) as Weekday))} options={([1, 2, 3, 4, 5, 6, 0] as const).map((day) => ({ value: String(day), label: words.weekday(day) }))} />
          {!isWorkdays(days) && <Button size="xs" variant="ghost" disabled={disabled} onClick={() => setDays(workdays)}>{w.onlyWorkdays}</Button>}
          {!isEveryDay(days) && <Button size="xs" variant="ghost" disabled={disabled} onClick={() => setDays([1, 2, 3, 4, 5, 6, 0])}>{w.everyDay}</Button>}
        </div>
      )}
      {value.kind === "once" && <DateTimeField hideLabel label={w.moment} zone={zone} value={value.at || null} disabled={disabled} onChange={(at) => onChange({ kind: "once", at: at ?? "" })} />}
      {value.kind === "event" && events && <Select aria-label={w.event} value={value.event || null} disabled={disabled} onSelect={(one) => onChange({ kind: "event", event: one.value, label: one.label })} options={events.map((one) => ({ value: one.id, label: one.label }))} />}
    </div>
  );
}

export interface ScheduleEditorProps extends RootProps<HTMLFormElement> {
  /** 修改时给原来的；新建时可以只给一部分。 */
  value?: Partial<ScheduleDraft>;
  agents?: readonly Participant[];
  places?: readonly PlaceData[];
  events?: readonly { id: string; label: string }[];
  /** 排在最前面的时区。不给就用常用的几个，本机的和原来的总在里面；其余的可以搜。 */
  zones?: readonly string[];
  /** 这条规则接下来在哪几刻跑、说不说得通。写的时候就会问。 */
  check?: (rule: ScheduleRule, zone: string) => RuleCheck;
  onSave: (draft: ScheduleDraft) => Handled;
  onCancel?: () => void;
  /** 内容有没有改过。关掉窗口前要不要问，由外面决定。 */
  onDirtyChange?: (dirty: boolean) => void;
  /** 保存按钮左边。 */
  footer?: ReactNode;
}

const usual = ["Asia/Shanghai", "Asia/Tokyo", "Asia/Singapore", "Australia/Sydney", "Europe/London", "Europe/Berlin", "America/New_York", "America/Los_Angeles", "UTC"];

export function ScheduleEditor({ value, agents = [], places = [], events, zones, check, onSave, onCancel, onDirtyChange, footer, className, style, ref }: ScheduleEditorProps) {
  const { words, zone: here, locale } = useOperationsSettings(), w = words.schedule, act = useAct(), now = useClock(), form = useRef<HTMLFormElement>(null), id = useId();
  const outer = useMergedRef(form, ref);
  const [draft, setDraft] = useState<ScheduleDraft>(() => ({
    title: "", prompt: "", rule: { kind: "daily", times: ["09:00"], weekdays: workdays }, zone: here, who: agents[0]?.id, place: places.find((one) => !one.blocked)?.id, overlap: "skip", missed: "run-once", ...value,
  }));
  const [tried, setTried] = useState(false), [dirty, setDirty] = useState(false);
  const set = (change: Partial<ScheduleDraft>) => {
    setDraft((was) => ({ ...was, ...change }));
    if (!dirty) { setDirty(true); onDirtyChange?.(true); }
  };
  const { rule, zone } = draft, { next = [], error: wrong, warning } = useMemo(() => check?.(rule, zone) ?? {}, [check, rule, zone]);
  const all = [...new Set([...(zones ?? usual), here, zone])];
  const send = (event: FormEvent) => {
    event.preventDefault();
    event.stopPropagation();
    setTried(true);
    if (!draft.title.trim() || !draft.prompt.trim() || wrong) {
      // 等错误写进页面，再把焦点送到第一处。
      requestAnimationFrame(() => form.current?.querySelector<HTMLElement>("[aria-invalid='true'], [data-wrong] :is(input, button)")?.focus());
      return;
    }
    act.run("save", () => onSave({ ...draft, title: draft.title.trim(), prompt: draft.prompt.trim() }), () => { setDirty(false); onDirtyChange?.(false); });
  };
  return (
    <form style={style} ref={outer} className={cx("du-operations du-operations-editor", className)} onSubmit={send} noValidate aria-busy={!!act.busy || undefined}>
      <Field label={w.name} required error={tried && !draft.title.trim() ? w.needName : undefined}><TextField value={draft.title} onChange={(title: string) => set({ title })} placeholder={w.nameHint} /></Field>
      <Field label={w.prompt} required error={tried && !draft.prompt.trim() ? w.needPrompt : undefined} help={w.promptDetail}><TextArea value={draft.prompt} onChange={(prompt: string) => set({ prompt })} minRows={3} maxRows={12} placeholder={w.promptHint} /></Field>
      <div data-wrong={wrong ? "" : undefined}>
        <Field label={w.when} group error={wrong && (tried || dirty) ? wrong : undefined} warning={warning}><RuleField value={rule} zone={zone} onChange={(next) => set({ rule: next })} {...(events ? { events } : {})} /></Field>
      </div>
      {rule.kind !== "event" && rule.kind !== "manual" && (
        <div className="du-operations-next">
          <ZonePicker label={w.zone} value={zone} favorites={all} onChange={(next) => set({ zone: next })} />
          {next.length > 0 && <div><h4 id={`${id}-next`}>{w.nextFew}</h4><ol aria-labelledby={`${id}-next`}>{next.map((one) => { const at = moment(one)!; return <li key={at}>{momentText(at, now, zone, locale)}{zone !== here && <small>{w.here(momentText(at, now, here, locale))}</small>}</li>; })}</ol></div>}
        </div>
      )}
      <div className="du-operations-pair">
        {agents.length > 0 && <Field label={w.who}><Select value={draft.who ?? null} onSelect={(one) => set({ who: one.value })} options={agents.map((one) => ({ value: one.id, label: one.name, ...(one.model ? { description: one.model } : {}) }))} /></Field>}
        {places.length > 0 && <Field label={w.where}><Select value={draft.place ?? null} onSelect={(one) => set({ place: one.value })} options={places.map((one) => ({ value: one.id, label: one.name, ...(one.blocked ? { disabled: one.blocked } : {}) }))} /></Field>}
        <Field label={w.overlap}><Select<Overlap> value={draft.overlap} onSelect={(one) => set({ overlap: one.value })} options={(["skip", "queue", "replace"] as const).map((one) => ({ value: one, label: w.overlaps[one] }))} /></Field>
        <Field label={w.missed}><Select<Missed> value={draft.missed} onSelect={(one) => set({ missed: one.value })} options={(["run-once", "skip"] as const).map((one) => ({ value: one, label: w.misses[one] }))} /></Field>
      </div>
      <Problem>{act.error}</Problem>
      <footer className="du-operations-editor-foot"><div>{footer}</div>{onCancel && <Button disabled={!!act.busy} onClick={onCancel}>{words.cancel}</Button>}<Button type="submit" variant="solid" busy={!!act.busy}>{words.save}</Button></footer>
    </form>
  );
}
