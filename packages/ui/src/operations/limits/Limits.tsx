// 额度用了多少、哪一刻重置、用完了怎么办；还有这台电脑忙不忙、最多同时跑几件。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import { formatShare } from "../../foundation/format.ts";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { accountLevel, freeAt, isOver, isRead, levelOf, tightest, type AccountData, type LimitLevel, type LimitWindow } from "../core/limits.ts";
import { MINUTE, moment, momentText } from "../core/time.ts";
import { useClock, useOperationsSettings, useWords, type OperationsSettings } from "../Settings.tsx";
import type { Handled, Moment, Tone } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Card, CountdownText, Problem, When } from "../parts/Bits.tsx";
import { Button, Icon, IconButton, NumberField, Switch, type IconName, Badge, Empty } from "../parts/shared.ts";
import "../base.css";
import "./limits.css";

const levelTone: Record<LimitLevel, Tone> = { clear: "accent", close: "warning", spent: "danger", unknown: "neutral" };

/** 一个窗口此刻该怎么说。条和一行字都从这里取，两处不会说得不一样。 */
function describe(window: LimitWindow, now: number, { words: { limits: w }, zone, locale }: OperationsSettings) {
  const level = levelOf(window, now), over = isOver(window, now), reset = moment(window.resetsAt);
  return {
    level, over, reset,
    value: window.value ?? (isRead(window) ? w.used(formatShare(window.used, locale)) : w.unread),
    state: over ? undefined : window.state ?? (level === "spent" ? w.spent : level === "close" ? w.close : undefined),
    stale: over && reset !== undefined ? w.stale(momentText(reset, now, zone, locale)) : undefined,
  };
}

/** 一行说完的额度，用在正说着别的事的地方，例如上下文浮窗的附注。已经重置过的不再写旧数。 */
export interface LimitLine { id: string; label: string; value?: string; note?: string; tone?: "warning" | "danger" }

/** 把几个窗口各说成一行。跟着钟走，过了重置时刻会自己改口。 */
export function useLimitLines(windows: readonly LimitWindow[]): LimitLine[] {
  const settings = useOperationsSettings(), { words } = settings, now = useClock();
  return windows.map((window) => {
    const { level, over, reset, value, state, stale } = describe(window, now, settings);
    return {
      id: window.id, label: [window.label, window.scope].filter(Boolean).join(" · "), value: over ? undefined : [value, state].filter(Boolean).join(" · "),
      note: stale ?? (reset === undefined ? undefined : words.limits.resets(words.span(Math.ceil((reset - now) / MINUTE) * MINUTE))),
      tone: level === "spent" ? "danger" : level === "close" ? "warning" : undefined,
    };
  });
}

export interface LimitMeterProps extends RootProps {
  window: LimitWindow;
}

/** 一个额度窗口。竖线是时间走到的位置：填充超过它，就是用得比时间快。过了重置时刻，最后的读数留着，只是不再当作现在的。 */
export function LimitMeter({ window, className, style, ref }: LimitMeterProps) {
  const settings = useOperationsSettings(), { words, zone, locale } = settings, w = words.limits, now = useClock();
  const { level, over, reset, value, state, stale } = describe(window, now, settings), pace = over ? undefined : window.elapsed;
  const passed = pace !== undefined && w.elapsed(formatShare(pace, locale)), out = over || level === "spent" ? undefined : moment(window.runsOutAt);
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-limit", className)} data-level={level}>
      <div className="du-operations-limit-line">
        <span>{window.label}{window.scope && <small>{window.scope}</small>}{state && <small className="du-operations-limit-state">{state}</small>}</span>
        <strong data-quiet={over || !isRead(window) || undefined}>{value}</strong>
      </div>
      <MeterTrack size="lg" label={[window.label, window.scope].filter(Boolean).join(" ")} text={[value, state, stale].filter(Boolean).join(" · ")} tone={levelTone[level]} share={window.used} past={over} mark={passed ? { at: pace!, label: passed } : undefined} />
      <div className="du-operations-limit-line du-operations-quiet">
        <small>
          {stale ?? (reset !== undefined ? <span title={momentText(reset, now, zone, locale)}><CountdownText to={reset} prefix={w.resets} /></span> : (isRead(window) || window.level) && w.noReset)}
          {[passed, window.figure].map((part) => part && <span key={part}>{part}</span>)}
          {out !== undefined && <span className="du-operations-limit-fast">{w.runsOut(momentText(out, now, zone, locale))}</span>}
        </small>
        {window.readAt !== undefined && <small>{w.checked} <When at={window.readAt} /></small>}
      </div>
    </div>
  );
}

export interface AccountHandlers {
  onRefresh?: (account: string) => Handled;
  onSignIn?: (account: string) => Handled;
  onExtra?: (account: string, on: boolean) => Handled;
  /** 看是哪些运行在用它。 */
  onUsing?: (account: string) => void;
}

export function AccountCard({ account, onRefresh, onSignIn, onExtra, onUsing, className, style, ref }: { account: AccountData } & AccountHandlers & RootProps<HTMLElement>) {
  const words = useWords(), w = words.limits, act = useAct(), now = useClock(), level = accountLevel(account, now), free = freeAt(account, now);
  const out = account.state === "signed-out";
  return (
    <section style={style} ref={ref} className={cx("du-operations du-operations-account", className)} data-level={level} aria-label={account.maker}>
      <header>
        <span><strong>{account.maker}</strong>{account.plan && <small>{account.plan}</small>}</span>
        {level === "spent" && <Badge tone="danger">{free !== undefined ? <CountdownText to={free} prefix={w.freeIn} /> : w.spent}</Badge>}
        {level === "close" && <Badge tone="warning">{w.close}</Badge>}
        {!!account.using && (onUsing ? <Button size="xs" variant="ghost" onClick={() => onUsing(account.id)}>{w.using(account.using)}</Button> : <small>{w.using(account.using)}</small>)}
        {onRefresh && !out && <IconButton size="xs" icon="refresh" label={w.refresh} busy={act.busy === "refresh"} onClick={() => act.run("refresh", () => onRefresh(account.id))} />}
      </header>
      {out ? <div className="du-operations-line"><span className="du-operations-quiet">{w.signedOut}</span>{onSignIn && <Button size="sm" busy={act.busy === "in"} onClick={() => act.run("in", () => onSignIn(account.id))}>{w.signIn}</Button>}</div>
        : account.state === "unknown" || !account.windows.length ? <p className="du-operations-quiet">{w.cannotRead}</p>
        : account.windows.map((window) => <LimitMeter key={window.id} window={window} />)}
      {account.extra && !out && (
        <div className="du-operations-extra">
          {onExtra ? <Switch size="sm" side label={w.extra} description={account.extra.figure ?? w.extraDetail} checked={account.extra.on} onChange={(on: boolean) => {
            const answer = onExtra(account.id, on);
            if (!(answer instanceof Promise)) return undefined;
            act.run("extra", () => answer);
            return answer;
          }} /> : <span className="du-operations-quiet">{account.extra.on ? w.extraOn : w.extraOff}{account.extra.figure && ` · ${account.extra.figure}`}</span>}
          {account.extra.on && account.extra.used !== undefined && <MeterTrack label={w.extra} share={account.extra.used} text={account.extra.figure} tone={account.extra.level && account.extra.level !== "clear" ? levelTone[account.extra.level] : "neutral"} />}
        </div>
      )}
      {account.checkedAt !== undefined && !out && <small className="du-operations-quiet">{w.checked} <When at={account.checkedAt} /></small>}
      <Problem onClose={act.clear}>{act.error}</Problem>
    </section>
  );
}

export interface LimitBoardProps extends AccountHandlers, RootProps<HTMLElement> {
  /** 照给的次序排。 */
  accounts: readonly AccountData[];
  actions?: ReactNode;
}

export function LimitBoard({ accounts, actions, className, style, ref, ...on }: LimitBoardProps) {
  const words = useWords(), w = words.limits, now = useClock();
  const free = accounts.filter((one) => ["clear", "close"].includes(accountLevel(one, now))).length;
  return (
    <Card className={className} style={style} ref={ref} title={w.title} icon="bolt" description={accounts.length ? w.free(free, accounts.length) : undefined} actions={actions}>
      {!accounts.length ? <Empty art={<Icon name="bolt" size="xl" />} title={w.none} description={w.noneDetail} /> : <div className="du-operations-accounts">{accounts.map((one) => <AccountCard key={one.id} account={one} {...on} />)}</div>}
    </Card>
  );
}

export interface LimitChoice {
  id: string;
  title: string;
  description?: string;
  icon?: IconName;
  recommended?: boolean;
  disabled?: string;
}

export interface LimitNoticeProps extends RootProps<HTMLElement> {
  account: AccountData;
  /** 正被它拦住的是什么。 */
  subject?: string;
  /** 可以怎么办：等重置、换人、换小一点的型号、用额外付费。由宿主给，这里不猜。 */
  choices: readonly LimitChoice[];
  onSelect: (choice: string) => Handled;
  onClose?: () => void;
}

/** 快用完或已经用完时出现。把什么时候恢复和能怎么办放在一起。 */
export function LimitNotice({ account, subject, choices, onSelect, onClose, className, style, ref }: LimitNoticeProps) {
  const { words, zone, locale } = useOperationsSettings(), w = words.limits, act = useAct(), now = useClock();
  const level = accountLevel(account, now), free = freeAt(account, now), window = tightest(account, now);
  if (level !== "spent" && level !== "close") return null;
  const spent = level === "spent";
  return (
    <section style={style} ref={ref} className={cx("du-operations du-operations-limited", className)} data-tone={spent ? "danger" : "warning"} role={spent ? "alert" : "status"}>
      <header>
        <Icon name="bolt" size="md" />
        <div>
          <strong>{spent ? w.outTitle(account.maker) : w.closeTitle(account.maker, window?.value ?? formatShare(window?.used, locale, { empty: w.unread }), window?.label ?? "")}</strong>
          <p>{subject && (spent ? w.stopped(subject) : w.mayStop(subject))}{free !== undefined && <>{w.back(momentText(free, now, zone, locale))}</>}</p>
        </div>
        {onClose && <IconButton size="sm" icon="close" label={words.close} onClick={onClose} />}
      </header>
      <ul>
        {choices.map((choice) => (
          <li key={choice.id}>
            {choice.icon && <Icon name={choice.icon} size="md" />}
            <span><span>{choice.title}{choice.recommended && <Badge tone="accent">{words.recommended}</Badge>}</span>{(choice.disabled ?? choice.description) && <small>{choice.disabled ?? choice.description}</small>}</span>
            <Button size="sm" variant={choice.recommended ? "solid" : "outline"} aria-label={w.choose(choice.title)} busy={act.busy === choice.id} disabled={!!act.busy && act.busy !== choice.id} disabledReason={choice.disabled} onClick={() => act.run(choice.id, () => onSelect(choice.id))}>{w.thisWay}</Button>
          </li>
        ))}
      </ul>
      <Problem onClose={act.clear}>{act.error}</Problem>
    </section>
  );
}

export interface ResourceData {
  id: string;
  label: string;
  /** 0 到 1。读不到就不写。 */
  used?: number;
  /** 紧不紧，由宿主说。 */
  level?: Exclude<LimitLevel, "unknown">;
  figure?: string;
  icon?: IconName;
}

export interface ResourcePanelProps extends RootProps<HTMLElement> {
  /** 处理器、内存、磁盘，或者别的机器上的同样几项。 */
  resources?: readonly ResourceData[];
  /** 同时能跑几件。 */
  slots?: { used: number; total: number; waiting?: number; max?: number };
  onSlots?: (total: number) => Handled;
  title?: string;
  readAt?: Moment;
}

/** 机器和名额。名额用格子画，一眼看得出还能再开几件。 */
export function ResourcePanel({ resources = [], slots, onSlots, title, readAt, className, style, ref }: ResourcePanelProps) {
  const { words, locale } = useOperationsSettings(), w = words.limits, act = useAct();
  return (
    <Card className={className} style={style} ref={ref} title={title ?? w.machine} icon="cpu" actions={readAt !== undefined && <small className="du-operations-quiet"><When at={readAt} /></small>}>
      <div className="du-operations-stack">
        {slots && (
          <div className="du-operations-slots">
            <div className="du-operations-limit-line"><span>{w.slots}</span>
              {onSlots ? <span className="du-operations-slots-set"><NumberField size="sm" steppers="split" aria-label={w.slotsMost} value={slots.total} min={1} max={slots.max ?? 16} onCommit={(next: number | null) => { if (next && next !== slots.total) act.run("slots", () => onSlots(next)); }} /></span> : <strong>{words.of(slots.used, slots.total)}</strong>}
            </div>
            <div className="du-operations-slots-row" role="img" aria-label={w.slotsAre(slots.used, slots.total)}>{Array.from({ length: Math.min(32, Math.max(slots.total, slots.used)) }, (_, at) => <i key={at} data-on={at < slots.used || undefined} data-over={at >= slots.total || undefined} />)}</div>
            {(!!slots.waiting || slots.used > slots.total) && <small className="du-operations-quiet">{slots.used > slots.total ? w.slotsOver : w.slotsWaiting(slots.waiting!)}</small>}
          </div>
        )}
        {resources.map((one) => {
          const said = one.figure ?? formatShare(one.used, locale, { empty: w.unread });
          return <div key={one.id} className="du-operations-limit"><div className="du-operations-limit-line"><span>{one.icon && <Icon name={one.icon} size="sm" />}{one.label}</span><small className="du-operations-quiet">{said}</small></div><MeterTrack label={one.label} share={one.used} text={said} tone={one.level && one.level !== "clear" ? levelTone[one.level] : "info"} /></div>;
        })}
        <Problem onClose={act.clear}>{act.error}</Problem>
      </div>
    </Card>
  );
}
