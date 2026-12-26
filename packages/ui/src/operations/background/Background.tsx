// 同时在后台进行的事：派出去的帮手、一直开着的程序、跑一阵就结束的命令、盯着的变化。
import type { RootProps } from "../../foundation/utils.ts";
import { useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { isLive } from "../core/lifecycle.ts";
import { useWords } from "../Settings.tsx";
import type { BackgroundHandlers, BackgroundItem } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Elapsed, Problem, When, Who } from "../parts/Bits.tsx";
import { Button, Collapse, CopyButton, cx, Icon, IconButton, Popover, type IconName, Badge, Empty } from "../parts/shared.ts";
import { PhaseMark } from "../run/Phase.tsx";
import "../base.css";
import "./background.css";
import "../run/run.css";

const kindIcon: Record<BackgroundItem["kind"], IconName> = { agent: "agent", program: "terminal", command: "code", watch: "eye" };

export interface OutputTailProps extends RootProps {
  lines: readonly string[];
  /** 前面还有多少行没给。 */
  omitted?: number;
  label?: string;
  /** 停在最多几行高。 */
  rows?: number;
  onAll?: () => void;
}

/** 输出的末尾。停在底部时跟着新行走；往上翻了就不打扰，回到底部才继续跟。 */
export function OutputTail({ lines, omitted = 0, label, rows = 8, onAll, className, style, ref }: OutputTailProps) {
  const words = useWords(), box = useRef<HTMLPreElement>(null), [follow, setFollow] = useState(true);
  useLayoutEffect(() => { if (follow && box.current) box.current.scrollTop = box.current.scrollHeight; }, [lines, follow]);
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-tail", className)}>
      {(omitted > 0 || onAll) && <div className="du-operations-tail-head"><span>{omitted > 0 && words.background.omitted(omitted)}</span>{onAll && <Button size="xs" variant="ghost" onClick={onAll}>{words.background.all}</Button>}</div>}
      <pre ref={box} tabIndex={0} role="log" aria-live="off" aria-label={label ?? words.background.output} style={{ maxHeight: `calc(${rows} * 1.65em + 18px)` }}
        onScroll={(event) => { const node = event.currentTarget; setFollow(node.scrollHeight - node.scrollTop - node.clientHeight < 6); }}>
        {lines.length ? lines.join("\n") : <span>{words.background.silent}</span>}
      </pre>
      {!follow && <Button size="xs" icon="arrowDown" className="du-operations-tail-latest" onClick={() => setFollow(true)}>{words.background.latest}</Button>}
    </div>
  );
}

export interface BackgroundRowProps extends BackgroundHandlers, RootProps<HTMLLIElement> {
  item: BackgroundItem;
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** 用自己的部件画输出，例如带颜色的终端。 */
  renderOutput?: (item: BackgroundItem) => ReactNode;
}

export function BackgroundRow({ item, open = false, onOpenChange, renderOutput, onOpen, onStop, onRestart, onDismiss, onAddress, onOutput, className, style, ref }: BackgroundRowProps) {
  const words = useWords(), w = words.background, act = useAct(), live = isLive(item.phase), { progress } = item;
  const detail = !!(item.tail || item.command || renderOutput || item.load || item.who);
  const said = item.error ?? item.now ?? (item.exitCode !== undefined && !live ? w.exit(item.exitCode) : item.command) ?? words.phases[item.phase];
  return (
    <li style={style} ref={ref} className={cx("du-operations-job", className)} data-phase={item.phase} data-open={open || undefined}>
      <div className="du-operations-job-line">
        <button type="button" className="du-operations-job-open" {...(detail ? { "aria-expanded": open } : {})} onClick={() => (detail ? onOpenChange?.(!open) : onOpen?.(item.id))}>
          <PhaseMark phase={item.phase} label />
          <span className="du-operations-job-words">
            <span>{item.title}{item.unread && <i className="du-operations-dot" role="img" aria-label={words.unread} />}</span>
            <small data-bad={!!item.error || undefined}><Icon name={kindIcon[item.kind]} size="xs" label={w.kinds[item.kind]} /><span>{said}</span></small>
          </span>
          <span className="du-operations-job-side">
            {progress && live && <span className="du-operations-job-meter"><MeterTrack share={progress.done / Math.max(1, progress.total)} label={words.progress} text={words.of(progress.done, progress.total)} tone="accent" /></span>}
            {!!item.restarts && <Badge tone="warning">{w.restarts(item.restarts)}</Badge>}
            {live ? <Elapsed from={item.startedAt} live /> : <When at={item.endedAt} />}
          </span>
        </button>
        <div className="du-operations-job-acts">
          {live && onStop && <IconButton size="sm" icon="stop" label={w.stop(item.title)} busy={act.busy === "stop" || item.phase === "stopping"} disabled={act.busy === "restart"} onClick={() => act.run("stop", () => onStop(item.id))} />}
          {onRestart && item.kind !== "agent" && item.phase !== "stopping" && <IconButton size="sm" icon="refresh" label={w.restart(item.title)} busy={act.busy === "restart"} disabled={act.busy === "stop"} onClick={() => act.run("restart", () => onRestart(item.id))} />}
          {!live && onDismiss && <IconButton size="sm" icon="close" label={w.dismiss(item.title)} onClick={() => act.run("dismiss", () => onDismiss(item.id))} />}
        </div>
      </div>
      {item.address && live && (
        <div className="du-operations-job-address">
          <Icon name="globe" size="sm" />
          {onAddress ? <button type="button" onClick={() => onAddress(item.id, item.address!)}>{item.address}</button> : <span className="du-operations-mono">{item.address}</span>}
          <CopyButton size="xs" value={item.address} label={w.copyAddress} />
        </div>
      )}
      {detail && (
        <Collapse open={open} lazy>
          <div className="du-operations-job-detail">
            {(item.who || item.load) && <div className="du-operations-line du-operations-quiet">{item.who && <Who who={item.who} maker />}{item.load?.cpu !== undefined && <span>{w.cpu(item.load.cpu)}</span>}{item.load?.memory && <span>{w.memory(item.load.memory)}</span>}</div>}
            {item.command && <code className="du-operations-job-command">{item.command}<CopyButton size="xs" value={item.command} label={w.copyCommand} /></code>}
            {renderOutput ? renderOutput(item) : item.tail && <OutputTail lines={item.tail} omitted={item.omitted} label={w.outputOf(item.title)} {...(onOutput ? { onAll: () => onOutput(item.id) } : {})} />}
            {onOpen && <div><Button size="sm" end="arrowRight" onClick={() => onOpen(item.id)}>{item.kind === "agent" ? w.openTalk : w.openItem}</Button></div>}
          </div>
        </Collapse>
      )}
      {act.error && <Problem onClose={act.clear}>{act.error}</Problem>}
    </li>
  );
}

export interface BackgroundListProps extends BackgroundHandlers, RootProps {
  items: readonly BackgroundItem[];
  /** 展开的几项。默认展开出错的和等人的。 */
  open?: readonly string[];
  onOpenChange?: (opened: string[]) => void;
  onStopAll?: () => unknown;
  onClear?: () => unknown;
  renderOutput?: (item: BackgroundItem) => ReactNode;
}

export function BackgroundList({ items, open, onOpenChange, onStopAll, onClear, renderOutput, className, style, ref, ...on }: BackgroundListProps) {
  const words = useWords(), w = words.background, act = useAct();
  const [flipped, setFlipped] = useState<Record<string, boolean>>({});
  const isOpen = (item: BackgroundItem) => open?.includes(item.id) ?? flipped[item.id] ?? (item.phase === "failed" || item.phase === "needs-you");
  const change = (item: BackgroundItem, next: boolean) => {
    setFlipped((was) => ({ ...was, [item.id]: next }));
    onOpenChange?.(items.filter((one) => (one.id === item.id ? next : isOpen(one))).map((one) => one.id));
  };
  const live = items.filter((item) => isLive(item.phase) || item.phase === "queued" || item.phase === "needs-you"), over = items.filter((item) => !live.includes(item));
  const part = (title: string, own: BackgroundItem[], act2: ReactNode) => own.length > 0 && (
    <section aria-label={title}>
      <header className="du-operations-jobs-head"><h4>{title}<span>{own.length}</span></h4>{act2}</header>
      <ul>{own.map((item) => <BackgroundRow key={item.id} item={item} open={isOpen(item)} onOpenChange={(next) => change(item, next)} {...(renderOutput ? { renderOutput } : {})} {...on} />)}</ul>
    </section>
  );
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-jobs", className)}>
      {!items.length && <Empty art={<Icon name="layers" size="xl" />} title={w.none} description={w.noneDetail} />}
      {part(w.live, live, onStopAll && live.length > 1 && <Button size="xs" variant="ghost" busy={act.busy === "all"} onClick={() => act.run("all", onStopAll)}>{w.stopAll}</Button>)}
      {part(w.over, over, onClear && <Button size="xs" variant="ghost" busy={act.busy === "clear"} onClick={() => act.run("clear", onClear)}>{w.clear}</Button>)}
      <Problem onClose={act.clear}>{act.error}</Problem>
    </div>
  );
}

/** 收成一枚小按钮：几件在跑、有没有要人看的。按下去是完整的列表。 */
export function BackgroundTray(props: BackgroundListProps) {
  const words = useWords(), w = words.background, { items } = props;
  const live = items.filter((item) => isLive(item.phase)).length, asks = items.filter((item) => item.phase === "needs-you" || item.phase === "failed").length;
  return (
    <Popover label={w.title} align="end" flush trigger={
      <Button size="sm" variant="ghost" tone={asks ? "danger" : "neutral"} className={cx("du-operations-tray", live > 0 && "is-live")} icon={asks ? "alert" : "layers"}>{asks ? w.asks(asks) : live ? w.count(live) : w.title}</Button>}>
      <div className="du-operations-tray-panel"><BackgroundList {...props} /></div>
    </Popover>
  );
}
