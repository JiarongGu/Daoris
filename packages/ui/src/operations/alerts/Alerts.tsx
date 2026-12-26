// 该让人知道的事。要人决定的排最前，同一处的合在一起，看过的安静下来。
import { cx, isComposing } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { isTyping, stride } from "../../foundation/focus.ts";
import { useMergedRef } from "../../foundation/hooks.ts";
import { VisuallyHidden } from "../../foundation/Text.tsx";
import { PickMark } from "../../foundation/Check.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { dayKey, dayTitle } from "../../foundation/format.ts";
import { SkeletonRows } from "../../foundation/Loading.tsx";
import { findRanges } from "../../foundation/search.ts";
import { Highlight } from "../../foundation/Text.tsx";
import { UndoNotice } from "../../foundation/Toast.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { moment } from "../core/time.ts";
import { useClock, useOperationsSettings, useWords } from "../Settings.tsx";
import type { AlertData, Handled, Tone } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Problem, When } from "../parts/Bits.tsx";
import { Button, Icon, IconButton, Menu, Popover, Segmented, type IconName, Empty } from "../parts/shared.ts";
import "../base.css";
import "./alerts.css";

const kindIcon: Record<AlertData["kind"], IconName> = { "needs-you": "chat", failed: "alert", done: "success", limit: "bolt", handoff: "share", schedule: "clock", note: "info" };
const kindTone: Record<AlertData["kind"], Tone> = { "needs-you": "warning", failed: "danger", done: "success", limit: "warning", handoff: "info", schedule: "neutral", note: "neutral" };

export interface AlertHandlers {
  /** 去看这件事。按下去也算看过。 */
  onOpen?: (alert: string) => void;
  onAction?: (alert: string, act: string) => Handled;
  onRead?: (alerts: string[], read: boolean) => Handled;
  /** minutes 分钟之后再提醒。 */
  onSnooze?: (alert: string, minutes: number) => Handled;
  onRemove?: (alerts: string[]) => Handled;
  /** 这个来源以后都不提醒。 */
  onMute?: (source: string) => Handled;
}

export interface AlertRowProps extends AlertHandlers, RootProps<HTMLLIElement> {
  alert: AlertData;
  /** 查找的字，命中的标出来。 */
  query?: string;
  /** 给了就能挑，用来一次处理几条。 */
  onSelect?: (range: boolean) => void;
  selected?: boolean;
  /** 正停在这一行上。给了，这一行就能停焦点，在各行之间走由外面管，行里只有它的几样能用 Tab 走到。 */
  current?: boolean;
}

/** 去看一条，也就算看过了。 */
const visit = ({ id, read }: AlertData, { onOpen, onRead }: AlertHandlers) => { onOpen?.(id); if (!read) void onRead?.([id], true); };

export function AlertRow({ alert, query, selected, current, onSelect, onOpen, onAction, onRead, onSnooze, onRemove, onMute, className, style, ref }: AlertRowProps) {
  const words = useWords(), w = words.alerts, act = useAct(), stop = current === undefined ? undefined : current ? 0 : -1;
  const { source } = alert;
  const more = [
    ...(onSnooze ? [{ id: "snooze", label: w.snooze, icon: <Icon name="clock" />, entries: ([15, 60, 180, 1440] as const).map((minutes) => ({ id: String(minutes), label: w.after(minutes), onSelect: () => act.run("snooze", () => onSnooze(alert.id, minutes)) })) }] : []),
    ...(onRead ? [{ id: "read", label: alert.read ? w.markUnread : w.markRead, icon: <Icon name={alert.read ? "circleDot" : "check"} />, onSelect: () => act.run("read", () => onRead([alert.id], !alert.read)) }] : []),
    ...(onMute && source ? [{ id: "mute", label: w.mute(source.name), icon: <Icon name="bellOff" />, onSelect: () => act.run("mute", () => onMute(source.id)) }] : []),
    { type: "separator" as const },
    ...(onRemove ? [{ id: "remove", label: w.remove, icon: <Icon name="close" />, onSelect: () => act.run("remove", () => onRemove([alert.id])) }] : []),
  ];
  const mark = <span className="du-operations-alert-mark" data-tone={kindTone[alert.kind]}><Icon name={kindIcon[alert.kind]} size="md" label={w.kinds[alert.kind]} /></span>;
  const body = (
    <>
      {!onSelect && mark}
      <span className="du-operations-alert-words">
        <span><Highlight query={query}>{alert.title}</Highlight></span>
        {alert.text && <span><Highlight query={query}>{alert.text}</Highlight></span>}
        <small>{[alert.from?.name, source?.name].filter(Boolean).join(" · ")}{(alert.from || source) && " · "}<When at={alert.at} /></small>
      </span>
      {!alert.read && <i className="du-operations-dot" role="img" aria-label={words.unread} />}
    </>
  );
  return (
    <li style={style} ref={ref} className={cx("du-operations-alert", className)} data-pick-row={onSelect ? "" : undefined} data-selected={selected || undefined} data-read={alert.read || undefined}
      {...(current === undefined ? {} : { tabIndex: stop, "data-alert": alert.id, "aria-label": [!alert.read && words.unread, w.kinds[alert.kind], alert.title].filter(Boolean).join(" · ") })}>
      <div className="du-operations-alert-line">
        {onSelect && <PickMark tabIndex={stop} aria-label={w.pick(alert.title)} checked={!!selected} onChange={(_, { shift }) => onSelect(shift)}>{mark}</PickMark>}
        {onOpen ? <button type="button" className="du-operations-alert-open" tabIndex={current === undefined ? undefined : -1} onClick={() => visit(alert, { onOpen, onRead })}>{body}</button> : <div className="du-operations-alert-open">{body}</div>}
        {more.length > 1 && <Menu label={words.moreFor(alert.title)} align="end" entries={more} trigger={<IconButton tabIndex={stop} size="xs" icon="more" label={words.more} busy={!!act.busy && !alert.actions?.some((one) => one.id === act.busy)} />} />}
      </div>
      {!!alert.actions?.length && onAction && (
        <div className="du-operations-acts du-operations-alert-acts">
          {alert.actions.map((one) => <Button key={one.id} size="sm" variant={one.primary ? "solid" : "outline"} tone={one.danger ? "danger" : undefined} busy={act.busy === one.id} disabled={!!act.busy && act.busy !== one.id} onClick={() => act.run(one.id, () => onAction(alert.id, one.id))}>{one.label}</Button>)}
        </div>
      )}
      <Problem onClose={act.clear}>{act.error}</Problem>
    </li>
  );
}

export type AlertView = "all" | "needs-you" | "unread";

export interface AlertCenterProps extends AlertHandlers, RootProps {
  alerts: readonly AlertData[];
  view?: AlertView;
  /** 勿扰中：到这一刻为止；true 是一直。 */
  quiet?: number | boolean;
  onQuiet?: (quiet: boolean) => Handled;
  /** 能查找，也能挑几条一起处理。地方小的不用开。 */
  full?: boolean;
  /** 给了它，移走之后可以撤销。 */
  onRestore?: (alerts: string[]) => Handled;
  loading?: boolean;
  error?: string;
  onRetry?: () => Handled;
  /** 还有更早的没取来。 */
  onLoadMore?: () => Handled;
  /** 右上角，例如去设置。 */
  actions?: ReactNode;
}

/** 收着所有通知。没看的等你决定的排最前，其余按天分段。 */
export function AlertCenter({ alerts, view, quiet, onQuiet, full, onRestore, loading, error, onRetry, onLoadMore, actions, className, style, ref, ...on }: AlertCenterProps) {
  const words = useWords(), w = words.alerts, { locale } = useOperationsSettings(), act = useAct(), now = useClock(), [own, setOwn] = useState<AlertView>(view ?? "all"), [query, setQuery] = useState("");
  const [picked, setPicked] = useState<readonly string[]>([]), [gone, setGone] = useState<readonly string[]>([]), last = useRef<string>(undefined);
  const root = useRef<HTMLDivElement>(null), merged = useMergedRef(root, ref), [at, setAt] = useState<string>(), place = useRef(0), inside = useRef(false);
  // 推迟的先不出现，到点自己回来。
  const due = useMemo(() => alerts.filter((one) => !(one.snoozedUntil !== undefined && moment(one.snoozedUntil)! > now)), [alerts, now]);
  const later = alerts.length - due.length, unread = due.filter((one) => !one.read), asks = due.filter((one) => one.kind === "needs-you" && !one.read);
  const found = (one: AlertData) => !query.trim() || [one.title, one.text, one.from?.name, one.source?.name].some((text) => text && findRanges(text, query).length > 0);
  const shown = (own === "unread" ? unread : own === "needs-you" ? due.filter((one) => one.kind === "needs-you") : due).filter(found).toSorted((a, b) => moment(b.at)! - moment(a.at)!);
  const first = own === "all" && !query ? shown.filter((one) => asks.includes(one)) : [], days = new Map<string, AlertData[]>();
  for (const one of shown) if (!first.includes(one)) { const key = dayKey(moment(one.at)!), day = days.get(key); if (day) day.push(one); else days.set(key, [one]); }
  const order = [...first, ...[...days.values()].flat()].map((one) => one.id), chosen = picked.filter((id) => order.includes(id)), many = full && !!(on.onRead || on.onRemove);
  const pick = (id: string, range: boolean) => {
    const from = range && last.current ? order.indexOf(last.current) : -1, to = order.indexOf(id);
    if (from >= 0) setPicked([...new Set([...picked, ...order.slice(Math.min(from, to), Math.max(from, to) + 1)])]);
    else setPicked(picked.includes(id) ? picked.filter((one) => one !== id) : [...picked, id]);
    last.current = id;
  };
  const remove = on.onRemove && ((ids: string[]) => act.run("remove", async () => { await on.onRemove!(ids); setPicked([]); if (onRestore) setGone(ids); }));
  // 停着的那一行走了，补上来的那一行接着。
  const here = at !== undefined && order.includes(at) ? at : order[Math.min(place.current, order.length - 1)];
  const rowOf = (id: string | undefined) => id === undefined ? null : root.current?.querySelector<HTMLElement>(`[data-alert="${CSS.escape(id)}"]`);
  useLayoutEffect(() => {
    if (inside.current && document.activeElement === document.body) rowOf(here)?.focus({ preventScroll: true });
    place.current = Math.max(0, order.indexOf(here ?? ""));
  });
  const press = (event: KeyboardEvent<HTMLElement>) => {
    const target = event.target as HTMLElement, row = target.closest<HTMLElement>("[data-alert]"), one = shown.find(({ id }) => id === row?.dataset.alert);
    if (!one || event.defaultPrevented || isComposing(event) || isTyping(target) || event.ctrlKey || event.metaKey || event.altKey) return;
    // 停在行里的按钮上时，回车和空格是按那个按钮。
    const key = event.key.length === 1 ? event.key.toLowerCase() : event.key, own = target === row, to = chosen.length ? chosen : [one.id];
    const next = stride(key === "j" ? "ArrowDown" : key === "k" ? "ArrowUp" : key, order.indexOf(one.id), order.length, { loop: false });
    if (next !== null) rowOf(order[next])?.focus();
    else if (key === "Enter" && own && on.onOpen) visit(one, on);
    else if ((key === " " && own || key === "x") && many) pick(one.id, event.shiftKey);
    else if ((key === "e" || key === "Delete") && remove) remove(to);
    else if (key === "u" && on.onRead) act.run("read", () => on.onRead!(to, !one.read));
    else if (key === "Escape" && chosen.length) setPicked([]);
    else return;
    event.preventDefault();
    event.stopPropagation();
  };
  const list = (title: string, items: readonly AlertData[]) => items.length > 0 && (
    <section key={title} aria-label={title}><h4>{title}</h4>
      <ul>{items.map((one) => <AlertRow key={one.id} alert={one} query={query} current={one.id === here} {...on} {...(remove ? { onRemove: remove } : {})} {...(many ? { selected: chosen.includes(one.id), onSelect: (range: boolean) => pick(one.id, range) } : {})} />)}</ul></section>
  );
  return (
    <div style={style} ref={merged} className={cx("du-operations du-operations-alerts", className)} data-picking={chosen.length > 0 || undefined} onKeyDown={press}
      onFocus={(event) => { const row = event.target.closest<HTMLElement>("[data-alert]"); inside.current = !!row; if (row) setAt(row.dataset.alert); }}
      onBlur={(event) => { inside.current = event.currentTarget.contains(event.relatedTarget); }}>
      <header>
        {chosen.length > 0 ? <>
          <span role="status">{w.picked(chosen.length)}</span><span />
          {on.onRead && <Button size="sm" variant="ghost" icon="check" onClick={() => act.run("pick", async () => { await on.onRead!(chosen, true); setPicked([]); })}>{w.markRead}</Button>}
          {remove && <Button size="sm" variant="ghost" icon="close" onClick={() => remove(chosen)}>{w.remove}</Button>}
          <Button size="sm" variant="ghost" onClick={() => setPicked([])}>{w.unpick}</Button>
        </> : <>
          <Segmented<AlertView> size="sm" aria-label={w.title} value={own} onChange={setOwn} options={[{ value: "all", label: w.all }, { value: "needs-you", label: asks.length ? `${w.asks} ${asks.length}` : w.asks }, { value: "unread", label: unread.length ? `${w.unread} ${unread.length}` : w.unread }]} />
          <span />
          {full && <SearchField size="sm" label={w.search} value={query} onChange={setQuery} />}
          {onQuiet && <IconButton size="sm" icon={quiet ? "bellOff" : "bell"} label={quiet ? w.quietOff : w.quietOn} pressed={!!quiet} busy={act.busy === "quiet"} onClick={() => act.run("quiet", () => onQuiet(!quiet))} />}
          {on.onRead && unread.length > 0 && <IconButton size="sm" icon="checkAll" label={w.readAll} busy={act.busy === "all"} onClick={() => act.run("all", () => on.onRead!(unread.map((one) => one.id), true))} />}
          {actions}
        </>}
      </header>
      {quiet && <p className="du-operations-alerts-quiet"><Icon name="bellOff" size="sm" />{w.quieted}</p>}
      {error ? <Callout size="sm" tone="danger" live title={w.failed} onRetry={onRetry}>{error}</Callout>
        : loading && !alerts.length ? <SkeletonRows rows={5} />
          : !shown.length ? <Empty icon="bell" title={query ? w.noneFound : own === "all" ? w.none : own === "unread" ? w.noneUnread : w.noneAsks} description={own === "all" && !query ? w.noneDetail : undefined} />
            : <><VisuallyHidden>{w.keys}</VisuallyHidden>{list(w.first, first)}{[...days.values()].map((items) => list(dayTitle(moment(items[0]!.at)!, now, locale), items))}</>}
      {onLoadMore && !error && <Button size="sm" variant="ghost" block action={onLoadMore}>{w.more}</Button>}
      {later > 0 && <p className="du-operations-quiet du-operations-alerts-later">{w.later(later)}</p>}
      <Problem onClose={act.clear}>{act.error}</Problem>
      {gone.length > 0 && onRestore && <UndoNotice key={gone.join()} onClose={() => setGone([])} onUndo={() => { setGone([]); act.run("restore", () => onRestore([...gone])); }}>{w.removed(gone.length)}</UndoNotice>}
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
