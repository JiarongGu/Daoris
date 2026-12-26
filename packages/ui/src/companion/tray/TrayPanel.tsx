import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, type ReactNode } from "react";
import { Button, Counter, cx, Empty, InlineMessage, ProgressBar, renderIcon, Shortcut, StateMark, Timestamp, useActing, useRoving, type IconSource } from "../base.ts";
import { groupTray, trayStatus } from "../core/tray.ts";
import type { CompanionStatus, Handled, TrayItem } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import { TrayIcon } from "./TrayIcon.tsx";
import "./tray.css";

export interface TrayCommand {
  id: string;
  label: string;
  icon?: IconSource;
  shortcut?: string;
  danger?: boolean;
  disabled?: boolean;
}

/** 宿主已经注册好的快捷键。这里只显示，不监听，也不改。 */
export interface TrayShortcut {
  id: string;
  label: string;
  keys: string;
  state?: "ready" | "taken" | "off";
}

export interface TrayPanelProps extends RootProps<HTMLElement> {
  items: readonly TrayItem[];
  /** 不写就由 items、paused、offline 推出来。 */
  status?: CompanionStatus;
  /** 全部暂停着。给了 onPausedChange 才有开关。 */
  paused?: boolean;
  offline?: boolean;
  onPausedChange?: (paused: boolean) => Handled;
  onOpen: (item: TrayItem) => void;
  onAction?: (item: TrayItem, act: string) => Handled;
  shortcuts?: readonly TrayShortcut[];
  /** 最下面的几条命令：新会话、设置、退出。 */
  commands?: readonly TrayCommand[];
  onCommand?: (id: string) => void;
  /** 最近做完的最多列几条，默认 3。 */
  past?: number;
  /** 列表上面的内容，例如取材按钮、额度。 */
  children?: ReactNode;
}

/** 点托盘图标弹出来的一小块：先列等人的，再列在做的，然后是最近做完的。 */
export function TrayPanel({ items, status, paused, offline, onPausedChange, onOpen, onAction, shortcuts, commands, onCommand, past = 3, children, className, style, ref }: TrayPanelProps) {
  const words = useCompanionWords();
  const groups = useMemo(() => groupTray(items), [items]);
  const acting = useActing(words.failed);
  const move = useRoving({ selector: "[data-tray-row]", orientation: "vertical", loop: false });
  const state = status ?? trayStatus(items, { paused, offline });
  const running = groups.going.filter((item) => item.state === "running").length;
  const summary = words.tray.summary(groups.waiting.length, running);
  const rows = [["waiting", groups.waiting], ["going", groups.going], ["past", groups.past.slice(0, past)]] as const;
  const first = groups.waiting[0] ?? groups.going[0] ?? groups.past[0];
  return (
    <section style={style} ref={ref} aria-label={words.tray.panel} className={cx("du-companion-tray", className)}>
      <header className="du-companion-tray-head" data-status={state}>
        <TrayIcon status={state} size={22} decorative />
        <div className="du-companion-tray-say" role="status">
          <b>{words.status[state]}</b>{summary && <span>{summary}</span>}
        </div>
        {onPausedChange && !offline && (
          <Button size="sm" variant="soft" icon={paused ? "play" : "pause"} busy={acting.busy === "pause"} onClick={() => { void acting.run("pause", () => onPausedChange(!paused)); }}>
            {paused ? words.tray.resume : words.tray.pause}
          </Button>
        )}
      </header>
      {acting.error && <InlineMessage tone="danger" className="du-companion-tray-problem">{acting.error}</InlineMessage>}
      {children && <div className="du-companion-tray-extra">{children}</div>}
      <div className="du-companion-tray-list" onKeyDown={move}>
        {!first && <Empty layout="line" title={words.tray.none} description={words.tray.noneDetail} />}
        {rows.map(([name, list]) => list.length > 0 && (
          <div key={name} role="group" aria-label={words.tray[name]}>
            <h3 aria-hidden="true">{words.tray[name]}{name === "waiting" && <Counter value={list.length} tone="warning" />}</h3>
            {list.map((item) => (
              <TrayRow key={item.id} item={item} tabbable={item === first} onOpen={onOpen} busy={acting.busy} onAction={onAction && ((act) => { void acting.run(`${item.id}:${act}`, () => onAction(item, act)); })} />
            ))}
          </div>
        ))}
      </div>
      {!!shortcuts?.length && (
        <dl className="du-companion-tray-keys" aria-label={words.tray.shortcuts}>
          {shortcuts.map(({ id, label, keys, state: ready = "ready" }) => (
            <div key={id} data-state={ready}>
              <dt>{label}</dt>
              <dd>{ready !== "ready" && <span>{ready === "taken" ? words.tray.shortcutTaken : words.tray.shortcutOff}</span>}<Shortcut keys={keys} /></dd>
            </div>
          ))}
        </dl>
      )}
      {!!commands?.length && (
        <footer className="du-companion-tray-foot">
          {commands.map((command) => (
            <button key={command.id} type="button" disabled={command.disabled} data-danger={command.danger || undefined} onClick={() => onCommand?.(command.id)}>
              {renderIcon(command.icon, "md")}<span>{command.label}</span>{command.shortcut && <Shortcut keys={command.shortcut} plain />}
            </button>
          ))}
        </footer>
      )}
    </section>
  );
}

function TrayRow({ item, tabbable, busy, onOpen, onAction }: { item: TrayItem; tabbable: boolean; busy: string | undefined; onOpen: (item: TrayItem) => void; onAction: ((act: string) => void) | undefined }) {
  const words = useCompanionWords();
  const { title, state = "done", description, project, at, progress, actions, unread = 0 } = item;
  return (
    <div className="du-companion-tray-row" data-state={state}>
      <button type="button" data-tray-row="" tabIndex={tabbable ? 0 : -1} className="du-companion-tray-main" onClick={() => onOpen(item)}
        // 走到哪一行，哪一行就是这一列唯一的 Tab 位。
        onFocus={(event) => {
          event.currentTarget.closest(".du-companion-tray-list")?.querySelectorAll<HTMLElement>("[data-tray-row]").forEach((row) => { row.tabIndex = row === event.currentTarget ? 0 : -1; });
        }}>
        <StateMark state={state} iconOnly size="md" />
        <span className="du-companion-tray-words">
          <span className="du-companion-tray-title">{title}</span>
          {(description || project) && <span className="du-companion-tray-detail">{description ?? project}</span>}
        </span>
        {unread > 0 && <Counter value={unread} tone="accent" label={words.link.unread(unread)} />}
        {at !== undefined && <Timestamp at={at} hint={false} className="du-companion-tray-time" />}
      </button>
      {progress !== undefined && state === "running" && <ProgressBar value={progress * 100} label={title} size="sm" className="du-companion-tray-progress" />}
      {!!actions?.length && onAction && (
        <div className="du-companion-tray-acts">
          {actions.map((act) => (
            <Button key={act.id} size="xs" variant={act.primary ? "solid" : "outline"} tone={act.danger ? "danger" : undefined} busy={busy === `${item.id}:${act.id}`} onClick={() => onAction(act.id)}>{act.label}</Button>
          ))}
        </div>
      )}
    </div>
  );
}
