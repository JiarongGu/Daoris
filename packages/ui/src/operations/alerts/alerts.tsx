// 该让人知道的事。要人决定的排最前，同一处的合在一起，看过的安静下来。
import { useMemo, useState, type ReactNode } from "react";
import { moment } from "../core/time.ts";
import { useClock, useWords } from "../settings.tsx";
import type { AlertData, Handled, Tone } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Problem, When } from "../parts/bits.tsx";
import { Button, Icon, IconButton, Menu, Popover, Segmented, type IconName, Empty } from "../parts/shared.ts";
import "../base.css";
import "./alerts.css";

const kindIcon: Record<AlertData["kind"], IconName> = { "needs-you": "chat", failed: "alert", done: "success", limit: "bolt", handoff: "share", schedule: "clock", note: "info" };
const kindTone: Record<AlertData["kind"], Tone> = { "needs-you": "warning", failed: "danger", done: "success", limit: "warning", handoff: "info", schedule: "neutral", note: "neutral" };

export interface AlertHandlers {
  /** 去看这件事。按下去也算看过。 */
  onOpen?: (alert: string) => void;
  onAct?: (alert: string, act: string) => Handled;
  onRead?: (alerts: string[], read: boolean) => Handled;
  /** minutes 分钟之后再提醒。 */
  onSnooze?: (alert: string, minutes: number) => Handled;
  onRemove?: (alerts: string[]) => Handled;
  /** 这个来源以后都不提醒。 */
  onMute?: (source: string) => Handled;
}

export function AlertRow({ alert, onOpen, onAct, onRead, onSnooze, onRemove, onMute }: { alert: AlertData } & AlertHandlers) {
  const words = useWords(), w = words.alerts, act = useAct();
  const { source } = alert;
  const more = [
    ...(onSnooze ? [{ id: "snooze", label: w.snooze, icon: <Icon name="clock" />, entries: ([15, 60, 180, 1440] as const).map((minutes) => ({ id: String(minutes), label: w.after(minutes), onSelect: () => act.run("snooze", () => onSnooze(alert.id, minutes)) })) }] : []),
    ...(onRead ? [{ id: "read", label: alert.read ? w.markUnread : w.markRead, icon: <Icon name={alert.read ? "circleDot" : "check"} />, onSelect: () => act.run("read", () => onRead([alert.id], !alert.read)) }] : []),
    ...(onMute && source ? [{ id: "mute", label: w.mute(source.name), icon: <Icon name="bellOff" />, onSelect: () => act.run("mute", () => onMute(source.id)) }] : []),
    { type: "separator" as const },
    ...(onRemove ? [{ id: "remove", label: w.remove, icon: <Icon name="close" />, onSelect: () => act.run("remove", () => onRemove([alert.id])) }] : []),
  ];
  const body = (
    <>
      <span className="du-operations-alert-mark" data-tone={kindTone[alert.kind]}><Icon name={kindIcon[alert.kind]} size="md" label={w.kinds[alert.kind]} /></span>
      <span className="du-operations-alert-words">
        <span>{alert.title}</span>
        {alert.text && <span>{alert.text}</span>}
        <small>{[alert.from?.name, source?.name].filter(Boolean).join(" · ")}{(alert.from || source) && " · "}<When at={alert.at} /></small>
      </span>
      {!alert.read && <i className="du-operations-dot" role="img" aria-label={words.unread} />}
    </>
  );
  return (
    <li className="du-operations-alert" data-read={alert.read || undefined}>
      <div className="du-operations-alert-line">
        {onOpen ? <button type="button" className="du-operations-alert-open" onClick={() => { onOpen(alert.id); if (!alert.read) void onRead?.([alert.id], true); }}>{body}</button> : <div className="du-operations-alert-open">{body}</div>}
        {more.length > 1 && <Menu label={words.moreFor(alert.title)} align="end" entries={more} trigger={<IconButton size="xs" icon="more" label={words.more} busy={!!act.busy && !alert.acts?.some((one) => one.id === act.busy)} />} />}
      </div>
      {!!alert.acts?.length && onAct && (
        <div className="du-operations-acts du-operations-alert-acts">
          {alert.acts.map((one) => <Button key={one.id} size="sm" variant={one.primary ? "solid" : "outline"} tone={one.danger ? "danger" : undefined} busy={act.busy === one.id} disabled={!!act.busy && act.busy !== one.id} onClick={() => act.run(one.id, () => onAct(alert.id, one.id))}>{one.label}</Button>)}
        </div>
      )}
      <Problem onClose={act.clear}>{act.problem}</Problem>
    </li>
  );
}

export type AlertView = "all" | "needs-you" | "unread";

export interface AlertCenterProps extends AlertHandlers {
  alerts: readonly AlertData[];
  view?: AlertView;
  /** 勿扰中：到这一刻为止；true 是一直。 */
  quiet?: number | boolean;
  onQuiet?: (quiet: boolean) => Handled;
  /** 右上角，例如去设置。 */
  aside?: ReactNode;
}

export function AlertCenter({ alerts, view, quiet, onQuiet, aside, ...on }: AlertCenterProps) {
  const words = useWords(), w = words.alerts, act = useAct(), now = useClock(), [own, setOwn] = useState<AlertView>(view ?? "all");
  // 推迟的先不出现，到点自己回来。
  const due = useMemo(() => alerts.filter((one) => !(one.snoozedUntil !== undefined && moment(one.snoozedUntil)! > now)), [alerts, now]);
  const later = alerts.length - due.length, unread = due.filter((one) => !one.read), asks = due.filter((one) => one.kind === "needs-you" && !one.read);
  const shown = (own === "unread" ? unread : own === "needs-you" ? due.filter((one) => one.kind === "needs-you") : due).toSorted((a, b) => moment(b.at)! - moment(a.at)!);
  const first = own === "all" ? shown.filter((one) => asks.includes(one)) : [], rest = shown.filter((one) => !first.includes(one));
  const list = (title: string | undefined, items: AlertData[]) => items.length > 0 && <section aria-label={title}>{title && <h4>{title}</h4>}<ul>{items.map((one) => <AlertRow key={one.id} alert={one} {...on} />)}</ul></section>;
  return (
    <div className="du-operations du-operations-alerts">
      <header>
        <Segmented<AlertView> size="sm" aria-label={w.title} value={own} onValueChange={setOwn} options={[{ value: "all", label: w.all }, { value: "needs-you", label: asks.length ? `${w.asks} ${asks.length}` : w.asks }, { value: "unread", label: unread.length ? `${w.unread} ${unread.length}` : w.unread }]} />
        <span />
        {onQuiet && <IconButton size="sm" icon={quiet ? "bellOff" : "bell"} label={quiet ? w.quietOff : w.quietOn} pressed={!!quiet} busy={act.busy === "quiet"} onClick={() => act.run("quiet", () => onQuiet(!quiet))} />}
        {on.onRead && unread.length > 0 && <IconButton size="sm" icon="checkAll" label={w.readAll} busy={act.busy === "all"} onClick={() => act.run("all", () => on.onRead!(unread.map((one) => one.id), true))} />}
        {aside}
      </header>
      {quiet && <p className="du-operations-alerts-quiet"><Icon name="bellOff" size="sm" />{w.quieted}</p>}
      {!shown.length ? <Empty art={<Icon name="bell" size="xl" />} title={own === "all" ? w.none : own === "unread" ? w.noneUnread : w.noneAsks} description={own === "all" ? w.noneDetail : undefined} /> : <>{list(first.length ? w.first : undefined, first)}{list(first.length ? w.rest : undefined, rest)}</>}
      {later > 0 && <p className="du-operations-quiet du-operations-alerts-later">{w.later(later)}</p>}
      <Problem onClose={act.clear}>{act.problem}</Problem>
    </div>
  );
}

/** 铃铛。数字只数要人决定的，其余没看的用一个点。 */
export function AlertBell(props: AlertCenterProps) {
  const words = useWords(), w = words.alerts, now = useClock();
  const live = props.alerts.filter((one) => !one.read && !(one.snoozedUntil !== undefined && moment(one.snoozedUntil)! > now)), asks = live.filter((one) => one.kind === "needs-you").length;
  return (
    <Popover label={w.title} align="end" flush trigger={<IconButton icon={props.quiet ? "bellOff" : "bell"} label={w.title} badge={asks || live.length > 0} />}>
      <div className="du-operations-alerts-panel"><AlertCenter {...props} /></div>
    </Popover>
  );
}
