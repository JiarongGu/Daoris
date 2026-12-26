// 定时工作：按时自己开始的事，接下来哪些会跑，以前跑得怎么样。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useCalendarWords } from "../../calendar/words.ts";
import { useMemo, type ReactNode } from "react";
import type { ScheduleRule } from "../core/schedule.ts";
import { DAY, HOUR, moment, momentText, spanParts } from "../core/time.ts";
import { todayIn, zoneCity } from "../core/dates.ts";
import { useClock, useOperationsSettings, useWords } from "../Settings.tsx";
import type { Handled, Moment, Participant, PlaceData, ScheduleOutcome, Tone } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { CountdownText, Problem } from "../parts/Bits.tsx";
import { Button, Hint, Icon, IconButton, Menu, ParticipantMark, Switch, type IconName, type MenuEntry, Badge, Empty } from "../parts/shared.ts";
import "../base.css";
import "./schedule.css";

/** 上次还没跑完，下一次又到点了。 */
export type Overlap = "skip" | "queue" | "replace";
/** 到点时电脑关着或睡着。 */
export type Missed = "run-once" | "skip";

export interface ScheduleData {
  id: string;
  title: string;
  /** 到点时交代给它的话。 */
  prompt?: string;
  rule: ScheduleRule;
  /** IANA 时区，例如 Asia/Shanghai。 */
  zone: string;
  on: boolean;
  /** 接下来的每一次，从早到晚。由宿主算；没有下一次就不写。 */
  next?: readonly Moment[];
  who?: Participant;
  place?: PlaceData;
  overlap?: Overlap;
  missed?: Missed;
  /** 最近的在最后。 */
  outcomes?: readonly ScheduleOutcome[];
  running?: boolean;
  /** 现在跑不了的原因，例如账号已退出、没有选日子。 */
  error?: string;
}

export interface ScheduleHandlers {
  onOpen?: (id: string) => void;
  onToggle?: (id: string, on: boolean) => Handled;
  onRunNow?: (id: string) => Handled;
  onEdit?: (id: string) => void;
  onCopy?: (id: string) => Handled;
  onDelete?: (id: string) => Handled;
  /** 看某一次的结果。 */
  onOutcome?: (outcome: ScheduleOutcome) => void;
}

/** 把规则说成一句话：“工作日 09:00”。时区和本机不同时带上城市。 */
export function useRuleText(): (rule: ScheduleRule, zone?: string) => string {
  const w = useCalendarWords();
  const { words, zone: here } = useOperationsSettings();
  return (rule, zone) => {
    const said = words.schedule.rule(rule);
    return zone && zone !== here && rule.kind !== "event" && rule.kind !== "manual" ? words.schedule.inZone(said, zoneCity(w, zone)) : said;
  };
}

const outcomeIcon: Record<ScheduleOutcome["state"], IconName> = { done: "check", failed: "close", skipped: "minus", missed: "clock", stopped: "stop", running: "play" };
const outcomeTone: Record<ScheduleOutcome["state"], Tone> = { done: "success", failed: "danger", skipped: "neutral", missed: "warning", stopped: "neutral", running: "accent" };

/** 最近几次，一格一次。每格都能按下去看那一次。 */
export function OutcomeStrip({ outcomes, most = 10, onOpen, className, style, ref }: { outcomes: readonly ScheduleOutcome[]; most?: number; onOpen?: (outcome: ScheduleOutcome) => void } & RootProps<HTMLOListElement>) {
  const { words, zone, locale } = useOperationsSettings(), now = useClock();
  return (
    <ol style={style} ref={ref} className={cx("du-operations du-operations-outcomes", className)} aria-label={words.schedule.recent}>
      {outcomes.slice(-most).map((one) => {
        const at = momentText(new Date(one.at).getTime(), now, zone, locale);
        const said = [at, words.schedule.outcomes[one.state], one.took !== undefined && words.span(spanParts(one.took)), one.text].filter(Boolean).join(" · ");
        const props = { "data-tone": outcomeTone[one.state], "data-state": one.state, "aria-label": said };
        return <li key={one.id}><Hint content={said}>{onOpen ? <button type="button" {...props} onClick={() => onOpen(one)}><Icon name={outcomeIcon[one.state]} size="xs" /></button> : <span role="img" {...props}><Icon name={outcomeIcon[one.state]} size="xs" /></span>}</Hint></li>;
      })}
    </ol>
  );
}

export function ScheduleRow({ schedule, onOpen, onToggle, onRunNow, onEdit, onCopy, onDelete, onOutcome, className, style, ref }: { schedule: ScheduleData } & ScheduleHandlers & RootProps<HTMLLIElement>) {
  const words = useWords(), w = words.schedule, act = useAct(), text = useRuleText();
  const { id, rule, zone, on, error } = schedule, next = on ? schedule.next?.[0] : undefined;
  const entries: (MenuEntry | false)[] = [
    !!onRunNow && { id: "now", label: w.runNow, description: w.runNowDetail, icon: <Icon name="play" />, disabled: schedule.running, onSelect: () => act.run("now", () => onRunNow(id)) },
    !!onEdit && { id: "edit", label: w.edit, icon: <Icon name="edit" />, onSelect: () => onEdit(id) },
    !!onCopy && { id: "copy", label: w.copy, icon: <Icon name="copy" />, onSelect: () => act.run("copy", () => onCopy(id)) },
    { type: "separator" },
    !!onDelete && { id: "delete", label: w.delete, icon: <Icon name="trash" />, danger: true, onSelect: () => act.run("delete", () => onDelete(id)) },
  ];
  const listed = entries.filter((entry): entry is MenuEntry => !!entry);
  return (
    <li style={style} ref={ref} className={cx("du-operations-schedule", className)} data-off={!on || undefined}>
      <Switch aria-label={w.switch(schedule.title)} checked={on} disabled={!onToggle} onChange={(value: boolean) => {
        const answer = onToggle?.(id, value);
        // 开关自己拨回去，这里负责说为什么。
        if (answer instanceof Promise) act.run("toggle", () => answer);
        return answer instanceof Promise ? answer : undefined;
      }} />
      <button type="button" className="du-operations-schedule-open" onClick={() => (onOpen ?? onEdit)?.(id)}>
        <span className="du-operations-schedule-title">{schedule.title}{schedule.running && <Badge tone="accent">{w.running}</Badge>}</span>
        <span className="du-operations-schedule-when">
          <span>{text(rule, zone)}</span>
          {error ? <span data-bad="">{error}</span> : !on ? <span>{w.off}</span> : next !== undefined ? <span><CountdownText to={next} prefix={w.nextIn} /></span> : rule.kind === "once" ? <span>{w.past}</span> : null}
        </span>
      </button>
      {!!schedule.outcomes?.length && <OutcomeStrip outcomes={schedule.outcomes} most={8} {...(onOutcome ? { onOpen: onOutcome } : {})} />}
      <span className="du-operations-schedule-end">
        {schedule.who && <ParticipantMark who={schedule.who} size="xs" label />}
        {listed.some((entry) => entry.type !== "separator") && <Menu label={words.moreFor(schedule.title)} align="end" entries={listed} trigger={<IconButton size="sm" icon="more" label={words.more} busy={!!act.busy && act.busy !== "toggle"} />} />}
      </span>
      {act.error && <div className="du-operations-schedule-problem"><Problem onClose={act.clear}>{act.error}</Problem></div>}
    </li>
  );
}

export interface ScheduleListProps extends ScheduleHandlers {
  schedules: readonly ScheduleData[];
  onCreate?: () => void;
  empty?: ReactNode;
}

export function ScheduleList({ schedules, onCreate, empty, ...on }: ScheduleListProps) {
  const words = useWords(), w = words.schedule;
  if (!schedules.length) return <>{empty ?? <Empty className="du-operations" art={<Icon name="clock" size="xl" />} title={w.none} description={w.noneDetail} actions={onCreate && <Button variant="solid" icon="plus" onClick={onCreate}>{w.create}</Button>} />}</>;
  // 开着的在前，其余保持原来的次序。
  const order = [...schedules].sort((a, b) => Number(b.on) - Number(a.on));
  return (
    <div className="du-operations">
      {onCreate && <header className="du-operations-schedules-head"><h3>{w.title}</h3><Button size="sm" icon="plus" onClick={onCreate}>{w.create}</Button></header>}
      <ul className="du-operations-schedules" aria-label={w.title}>{order.map((schedule) => <ScheduleRow key={schedule.id} schedule={schedule} {...on} />)}</ul>
    </div>
  );
}

export interface UpcomingRunsProps extends RootProps {
  schedules: readonly ScheduleData[];
  /** 往后看多少小时。 */
  hours?: number;
  /** 最多列出几次。时间轴上始终画全。 */
  most?: number;
  onOpen?: (schedule: string) => void;
}

/** 接下来一段时间会自己开始的事。上面是时间轴，看得出挤在一起的时候；下面是逐条的时刻。 */
export function UpcomingRuns({ schedules, hours = 24, most = 6, onOpen, className, style, ref }: UpcomingRunsProps) {
  const { words, zone, locale } = useOperationsSettings(), w = words.schedule, now = useClock();
  const minute = Math.floor(now / 60_000) * 60_000, end = minute + hours * HOUR;
  const runs = useMemo(() => schedules.filter((one) => one.on)
    .flatMap((one) => (one.next ?? []).map((at) => ({ at: moment(at)!, schedule: one })).filter(({ at }) => at > minute && at < end))
    .sort((a, b) => a.at - b.at), [schedules, minute, end]);
  const step = hours <= 12 ? 2 : hours <= 24 ? 4 : hours <= 72 ? 12 : 24;
  const ticks = useMemo(() => {
    const found: number[] = [];
    for (let at = Math.ceil(minute / HOUR) * HOUR; at < end; at += HOUR) {
      const hour = Number(new Intl.DateTimeFormat("en-GB", { timeZone: zone, hour: "2-digit", hourCycle: "h23" }).format(at));
      if (hour % step === 0) found.push(at);
    }
    return found;
  }, [minute, end, step, zone]);
  const place = (at: number) => `${((at - minute) / (end - minute)) * 100}%`;
  const listed = runs.slice(0, most), today = todayIn(zone, now);
  let day = "";
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-upcoming", className)}>
      <div className="du-operations-axis" aria-hidden="true">
        {ticks.map((at) => <span key={at} style={{ insetInlineStart: place(at) }}>{hours > 48 ? new Intl.DateTimeFormat(locale, { timeZone: zone, weekday: "short" }).format(at) : momentText(at, at, zone, locale).slice(-5)}</span>)}
        {runs.map((run, at) => <i key={`${run.schedule.id}-${run.at}-${at}`} style={{ insetInlineStart: place(run.at) }} />)}
      </div>
      {!listed.length ? <p className="du-operations-quiet">{w.quiet(words.span(spanParts(hours * HOUR)))}</p> : (
        <ol aria-label={w.upcoming}>
          {listed.map((run) => {
            const own = todayIn(zone, run.at), first = own !== day;
            day = own;
            const said = momentText(run.at, now, zone, locale), time = said.slice(-5);
            const body = <><time dateTime={new Date(run.at).toISOString()}>{time}</time><span>{run.schedule.title}</span>{run.at - now < DAY && <small><CountdownText to={run.at} prefix={w.in} /></small>}</>;
            return (
              <li key={`${run.schedule.id}-${run.at}`}>
                {first && own !== today && <h4>{said.slice(0, -5).trim()}</h4>}
                {onOpen ? <button type="button" onClick={() => onOpen(run.schedule.id)}>{body}</button> : <div>{body}</div>}
              </li>
            );
          })}
        </ol>
      )}
      {runs.length > most && <p className="du-operations-quiet">{w.andMore(runs.length - most)}</p>}
    </div>
  );
}
