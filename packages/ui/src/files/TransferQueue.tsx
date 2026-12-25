import type { MenuEntry } from "../navigation/overlay/Menu.tsx";
import { useEffect, useId, useLayoutEffect, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { VisuallyHidden } from "../foundation/text.tsx";
import { Empty } from "../foundation/empty.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import "./base.css";
import "./transfer.css";
import { ProgressBar, ProgressRing } from "../foundation/loading.tsx";
import type { Tone } from "../foundation/utils.ts";
import { formatBytes, formatFullTime, formatRemaining, formatSpeed, inferKind } from "./format.ts";
import { FileGlyph, FileName } from "./glyph.tsx";
import { cx, useAnnouncer, useControlled } from "./hooks.ts";
import { after, moveIds } from "./reorder.ts";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { Segments } from "../foundation/segments.tsx";
import type { FileKind, FileReorderEvent, FileTime } from "./types.ts";

export type TransferState = "queued" | "running" | "paused" | "checking" | "conflict" | "failed" | "done" | "canceled";
export type TransferDirection = "upload" | "download" | "copy" | "move";

export interface Transfer {
  id: string;
  name: string;
  kind?: FileKind;
  direction: TransferDirection;
  state: TransferState;
  /** 总字节数。还不知道就不写。 */
  size?: number;
  done?: number;
  /** 每秒字节数。 */
  speed?: number;
  /** 最近一段的速度，用来画那条小曲线。 */
  speeds?: readonly number[];
  /** 从哪到哪，只用来显示。 */
  from?: string;
  to?: string;
  /** 一整个文件夹时，里面第几个、一共几个。 */
  item?: number;
  items?: number;
  /** 失败或停下的原因，写成人能照着做的话。 */
  reason?: string;
  /** 能不能重试，默认能。 */
  retryable?: boolean;
  finishedAt?: FileTime;
}

export type TransferFilter = "all" | "active" | "done" | "trouble";

export interface TransferQueueProps {
  transfers: readonly Transfer[];
  onPause?: (ids: readonly string[]) => void;
  onResume?: (ids: readonly string[]) => void;
  onCancel?: (ids: readonly string[]) => void;
  onRetry?: (ids: readonly string[]) => void;
  /** 去处理重名。 */
  onResolve?: (id: string) => void;
  /** 在文件夹里找到它。 */
  onReveal?: (transfer: Transfer) => void;
  /** 从清单里拿掉已结束的，不动文件。 */
  onDismiss?: (ids: readonly string[]) => void;
  /** 调整还在排队的先后。order 只含排队中的。 */
  onReorder?: (event: FileReorderEvent) => void;

  collapsed?: boolean;
  defaultCollapsed?: boolean;
  onCollapsedChange?: (collapsed: boolean) => void;
  filter?: TransferFilter;
  onFilterChange?: (filter: TransferFilter) => void;
  /** 断网之类影响全部的事，写在最上面。 */
  notice?: ReactNode;
  onClose?: () => void;
  empty?: ReactNode;
  className?: string;
}

const moving = (transfer: Transfer) => transfer.state === "running" || transfer.state === "checking";
const waiting = (transfer: Transfer) => transfer.state === "queued" || transfer.state === "paused";
const troubled = (transfer: Transfer) => transfer.state === "failed" || transfer.state === "conflict";
const ended = (transfer: Transfer) => transfer.state === "done" || transfer.state === "canceled";
const percentOf = (part: number) => Math.floor(part * 100);
const verbs: Record<TransferDirection, string> = { upload: "上传", download: "下载", copy: "复制", move: "移动" };

export interface TransferTotals {
  running: number;
  waiting: number;
  troubled: number;
  done: number;
  /** 没结束的那些一共完成了几成。大小都不知道时为 undefined。 */
  progress: number | undefined;
  speed: number;
  /** 还要多少秒。 */
  remaining: number | undefined;
}

/** 合计。只算没取消的；全部完成后进度为 1。 */
export function totalTransfers(transfers: readonly Transfer[]): TransferTotals {
  const live = transfers.filter((transfer) => transfer.state !== "canceled");
  const open = live.filter((transfer) => transfer.state !== "done");
  const known = (open.length > 0 ? live : []).filter((transfer) => transfer.size !== undefined);
  const size = known.reduce((sum, transfer) => sum + (transfer.size ?? 0), 0);
  const done = known.reduce((sum, transfer) => sum + (transfer.state === "done" ? (transfer.size ?? 0) : Math.min(transfer.done ?? 0, transfer.size ?? 0)), 0);
  const speed = live.filter((transfer) => transfer.state === "running").reduce((sum, transfer) => sum + (transfer.speed ?? 0), 0);
  const left = open.filter((transfer) => transfer.state === "running" || transfer.state === "queued").reduce((sum, transfer) => sum + Math.max(0, (transfer.size ?? 0) - (transfer.done ?? 0)), 0);
  return {
    running: live.filter(moving).length,
    waiting: live.filter(waiting).length,
    troubled: live.filter(troubled).length,
    done: live.length - open.length,
    progress: live.length > 0 && open.length === 0 ? 1 : size > 0 ? done / size : undefined,
    speed,
    remaining: speed > 0 && left > 0 ? left / speed : undefined,
  };
}

/** 一句话说清现在的情况。最要紧的先说。 */
export function describeTransfers(totals: TransferTotals): string {
  if (totals.running > 0) return `正在传 ${totals.running} 项${totals.waiting > 0 ? `，还有 ${totals.waiting} 项在等` : ""}`;
  if (totals.troubled > 0) return `${totals.troubled} 项需要你看一下`;
  if (totals.waiting > 0) return `${totals.waiting} 项停着`;
  if (totals.done > 0) return `${totals.done} 项都传好了`;
  return "没有在传的文件";
}

/** 传输队列：进度、停、续、重试、插队。只显示应用给的状态，自己不推算完成。 */
export function TransferQueue(props: TransferQueueProps) {
  const { transfers, onPause, onResume, onCancel, onRetry, onDismiss, onReorder, notice, onClose, empty, className } = props;
  const [collapsed, setCollapsed] = useControlled(props.collapsed, props.defaultCollapsed ?? false, props.onCollapsedChange);
  const [filter, setFilter] = useControlled<TransferFilter>(props.filter, "all", props.onFilterChange);
  const [spoken, say] = useAnnouncer();
  const [dragging, setDragging] = useState<string | null>(null);
  const [slot, setSlot] = useState<string | null | undefined>(undefined);
  const rows = useRef<HTMLOListElement>(null);
  const body = useId();
  const totals = totalTransfers(transfers);

  /* 完成、失败、撞名时报一声；进度不报，太吵。 */
  const known = useRef<Map<string, TransferState> | null>(null);
  useEffect(() => {
    const before = known.current;
    known.current = new Map(transfers.map((transfer) => [transfer.id, transfer.state]));
    if (!before) return;
    const turned = transfers.filter((transfer) => before.has(transfer.id) && before.get(transfer.id) !== transfer.state);
    const failed = turned.filter(troubled);
    const done = turned.filter((transfer) => transfer.state === "done");
    if (failed.length > 0) say(failed.length === 1 ? `“${failed[0]?.name}”${failed[0]?.state === "conflict" ? "重名了，等你决定" : "没有传成"}` : `${failed.length} 项需要你看一下`);
    else if (done.length > 0) say(done.length === 1 ? `“${done[0]?.name}”传好了` : `${done.length} 项传好了`);
  }, [transfers, say]);

  const count = { all: transfers.length, active: transfers.filter((one) => moving(one) || waiting(one)).length, done: transfers.filter(ended).length, trouble: transfers.filter(troubled).length };
  const shown = transfers.filter((one) => (filter === "all" ? true : filter === "active" ? moving(one) || waiting(one) : filter === "done" ? ended(one) : troubled(one)));

  const pausable = transfers.filter((one) => one.state === "running" || one.state === "queued").map((one) => one.id);
  const resumable = transfers.filter((one) => one.state === "paused").map((one) => one.id);
  const failed = transfers.filter((one) => one.state === "failed" && one.retryable !== false).map((one) => one.id);
  const finished = transfers.filter(ended).map((one) => one.id);
  const unfinished = transfers.filter((one) => !ended(one)).map((one) => one.id);
  const queue = transfers.filter((one) => one.state === "queued").map((one) => one.id);

  const more: MenuEntry[] = [];
  if (onRetry && failed.length > 0) more.push({ id: "retry", label: `重试没传成的 ${failed.length} 项`, icon: <Icon name="refresh" />, onSelect: () => onRetry(failed) });
  if (onDismiss && finished.length > 0) more.push({ id: "clear", label: "清掉已结束的", icon: <Icon name="check" />, onSelect: () => onDismiss(finished) });
  if (onCancel && unfinished.length > 0) more.push({ type: "separator" }, { id: "cancel", label: `取消剩下的 ${unfinished.length} 项`, icon: <Icon name="close" />, danger: true, onSelect: () => onCancel(unfinished) });

  const reorder = (id: string, beforeId: string | null) => {
    const order = moveIds(queue, [id], beforeId);
    if (order.join("\n") === queue.join("\n")) return;
    onReorder?.({ ids: [id], beforeId, order });
    say(`排到了第 ${order.indexOf(id) + 1} 个`);
  };

  /* 上下键在各行之间走；Alt 加上下把排队的往前往后挪。 */
  const onKeyDown = (event: KeyboardEvent<HTMLOListElement>) => {
    if (event.key !== "ArrowDown" && event.key !== "ArrowUp") return;
    const row = (event.target as Element).closest<HTMLElement>("[data-transfer]");
    const id = row?.dataset.transfer;
    if (!row || id === undefined) return;
    event.preventDefault();
    const down = event.key === "ArrowDown";
    if (event.altKey) {
      const at = queue.indexOf(id);
      if (!onReorder || at === -1) return;
      if (down ? at < queue.length - 1 : at > 0) reorder(id, down ? (queue[at + 2] ?? null) : (queue[at - 1] ?? null));
      return;
    }
    const all = Array.from(rows.current?.querySelectorAll<HTMLElement>("[data-transfer]") ?? []);
    all[all.indexOf(row) + (down ? 1 : -1)]?.focus();
  };

  const tone: Tone = totals.troubled > 0 && totals.running === 0 ? "danger" : totals.progress === 1 ? "success" : "accent";
  return (
    <section aria-label="传输" className={cx("du-files-root du-files-queue", className)} data-collapsed={collapsed || undefined}>
      <header className="du-files-queue-head">
        <ProgressRing className="du-files-transfer-ring" label="总进度" value={percentOf(totals.progress ?? 0)} tone={tone} size={30} thickness={2.5}
          center={<Icon name={tone === "danger" ? "warning" : tone === "success" ? "check" : totals.running === 0 && totals.waiting > 0 ? "pause" : "arrowUp"} size="sm" />} />
        <button type="button" className="du-files-queue-title" aria-expanded={!collapsed} aria-controls={body} onClick={() => setCollapsed(!collapsed)}>
          <strong>{describeTransfers(totals)}</strong>
          <span className="du-files-num">
            {[totals.speed > 0 && formatSpeed(totals.speed), formatRemaining(totals.remaining), totals.running > 0 && totals.troubled > 0 && `${totals.troubled} 项有问题`].filter(Boolean).join(" · ") || (totals.progress !== undefined && totals.progress < 1 ? `完成 ${Math.floor(totals.progress * 100)}%` : "")}
          </span>
        </button>
        {onPause && pausable.length > 0 && <IconButton icon="pause" label="全部停下" size="xs" onClick={() => onPause(pausable)} />}
        {onResume && pausable.length === 0 && resumable.length > 0 && <IconButton icon="play" label="全部继续" size="xs" onClick={() => onResume(resumable)} />}
        {more.length > 0 && <MenuButton label="更多" entries={more} align="end" size="xs" />}
        <IconButton icon="chevronDown" label={collapsed ? "展开" : "收起"} size="xs" aria-expanded={!collapsed} aria-controls={body} className="du-files-queue-fold" onClick={() => setCollapsed(!collapsed)} />
        {onClose && <IconButton icon="close" label="关闭" size="xs" onClick={onClose} />}
      </header>
      {!collapsed && (
        <div id={body} className="du-files-queue-body">
          {notice && (
            <p className="du-files-queue-notice" role="status">
              <Icon name="info" />
              <span>{notice}</span>
            </p>
          )}
          {transfers.length > 0 && (count.done > 0 || count.trouble > 0) && (
            <Segments size="sm"
              label="看哪些"
              className="du-files-queue-filter"
              value={filter}
              onChange={setFilter}
              options={[
                { value: "all", label: "全部", count: count.all },
                { value: "active", label: "进行中", count: count.active },
                { value: "done", label: "已结束", count: count.done },
                { value: "trouble", label: "有问题", count: count.trouble },
              ]}
            />
          )}
          {shown.length === 0 ? (
            (transfers.length === 0 && empty) || (
              <Empty art={<Icon name="upload" size="xl" />} title={transfers.length === 0 ? "没有在传的文件" : filter === "trouble" ? "没有出问题的" : filter === "active" ? "没有进行中的" : "还没有结束的"} />
            )
          ) : (
            <ol
              ref={rows}
              className="du-files-queue-rows"
              onKeyDown={onKeyDown}
              onDragLeave={(event) => {
                if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setSlot(undefined);
              }}
            >
              {shown.map((transfer) => {
                const sortable = onReorder !== undefined && transfer.state === "queued" && queue.length > 1;
                return (
                  <TransferRow
                    key={transfer.id}
                    {...props}
                    transfer={transfer}
                    place={transfer.state === "queued" ? queue.indexOf(transfer.id) + 1 : 0}
                    sortable={sortable}
                    lifted={dragging === transfer.id}
                    slot={dragging === null || slot === undefined ? undefined : slot === transfer.id ? "before" : slot === null && queue.at(-1) === transfer.id ? "after" : undefined}
                    onFirst={sortable && queue[0] !== transfer.id ? () => reorder(transfer.id, queue[0] ?? null) : undefined}
                    drag={{
                      start: () => setDragging(transfer.id),
                      end: () => {
                        setDragging(null);
                        setSlot(undefined);
                      },
                      over: (low) => setSlot(low ? after(queue, transfer.id) : transfer.id),
                      drop: () => {
                        if (dragging !== null && slot !== undefined) reorder(dragging, slot);
                        setDragging(null);
                        setSlot(undefined);
                      },
                      active: dragging !== null,
                    }}
                  />
                );
              })}
            </ol>
          )}
        </div>
      )}
      <VisuallyHidden role="status">{spoken}</VisuallyHidden>
    </section>
  );
}

interface RowProps extends Pick<TransferQueueProps, "onPause" | "onResume" | "onCancel" | "onRetry" | "onResolve" | "onReveal" | "onDismiss"> {
  transfer: Transfer;
  place: number;
  sortable: boolean;
  lifted: boolean;
  slot?: "before" | "after";
  onFirst?: () => void;
  drag: { start: () => void; end: () => void; over: (low: boolean) => void; drop: () => void; active: boolean };
}

const tones: Record<TransferState, Tone> = { queued: "neutral", running: "accent", checking: "accent", paused: "neutral", conflict: "warning", failed: "danger", done: "success", canceled: "neutral" };

/* 拖动排队先后时用的类型，和文件拖动分开，免得掉进文件夹。 */
const QUEUE_DRAG_TYPE = "application/x-daoris-transfer";

function TransferRow({ transfer, place, sortable, lifted, slot, onFirst, drag, onPause, onResume, onCancel, onRetry, onResolve, onReveal, onDismiss }: RowProps) {
  const { id, name, state, size, done = 0, speed, reason, items, item } = transfer;
  const ids = [id];
  const part = size ? Math.min(1, done / size) : undefined;
  const left = state === "running" && size !== undefined && speed ? (size - done) / speed : undefined;
  const verb = verbs[transfer.direction];

  const status = ((): string => {
    if (state === "queued") return place === 1 ? "下一个就是它" : `排在第 ${place} 个`;
    if (state === "checking") return "正在核对内容";
    if (state === "paused") return reason ?? `停在 ${part === undefined ? formatBytes(done) : `${Math.floor(part * 100)}%`}`;
    if (state === "conflict") return reason ?? "目标位置已经有同名文件";
    if (state === "failed") return reason ?? `没有${verb}成`;
    if (state === "canceled") return "已取消";
    if (state === "done") return `${formatBytes(size)}${transfer.to ? `，在${transfer.to}` : ""}`;
    return [size === undefined ? formatBytes(done) : `${formatBytes(done)} / ${formatBytes(size)}`, speed !== undefined && speed > 0 && formatSpeed(speed), formatRemaining(left)].filter(Boolean).join(" · ");
  })();

  const bar = state === "running" || state === "checking" || state === "paused" || (state === "failed" && part !== undefined && part > 0);
  return (
    <li
      data-transfer={id}
      data-state={state}
      data-lifted={lifted || undefined}
      data-slot={slot}
      tabIndex={-1}
      className="du-files-transfer"
      draggable={sortable}
      onDragStart={(event) => {
        event.dataTransfer.effectAllowed = "move";
        event.dataTransfer.setData(QUEUE_DRAG_TYPE, id);
        setTimeout(drag.start, 0);
      }}
      onDragEnd={drag.end}
      onDragOver={(event) => {
        if (!sortable || !drag.active || !event.dataTransfer.types.includes(QUEUE_DRAG_TYPE)) return;
        event.preventDefault();
        const box = event.currentTarget.getBoundingClientRect();
        drag.over(event.clientY > box.top + box.height / 2);
      }}
      onDrop={(event) => {
        if (!drag.active) return;
        event.preventDefault();
        drag.drop();
      }}
    >
      <span className="du-files-transfer-mark">
        <FileGlyph kind={transfer.kind ?? inferKind(name)} size={22} />
        <span className="du-files-transfer-way" data-way={transfer.direction} title={verb}>
          <Icon name={state === "done" ? "check" : transfer.direction === "upload" ? "arrowUp" : transfer.direction === "download" ? "arrowDown" : "chevronRight"} size="xs" strokeWidth={2.75} />
        </span>
      </span>
      <div className="du-files-transfer-main">
        <div className="du-files-transfer-line">
          <FileName name={name} />
          {items !== undefined && items > 1 && (
            <span className="du-files-transfer-items">
              {state === "running" && item !== undefined ? `${item} / ${items}` : `${items} 个文件`}
            </span>
          )}
          {state === "running" && transfer.speeds && transfer.speeds.length > 2 && <Spark values={transfer.speeds} />}
        </div>
        {bar && <ProgressBar size="sm" value={state === "checking" || part === undefined ? undefined : percentOf(part)} tone={tones[state]} label={`${name} 的进度`} />}
        <p className="du-files-transfer-status du-files-num" data-tone={tones[state]} title={state === "done" && transfer.finishedAt !== undefined ? formatFullTime(transfer.finishedAt) : (transfer.from && transfer.to && `${transfer.from} → ${transfer.to}`) || undefined}>
          {status}
        </p>
      </div>
      <div className="du-files-transfer-acts">
        {state === "conflict" && onResolve && (
          <Button size="sm" onClick={() => onResolve(id)}>
            去处理
          </Button>
        )}
        {onFirst && <IconButton icon="arrowUp" label="排到最前" size="xs" onClick={onFirst} />}
        {(state === "running" || state === "queued") && onPause && <IconButton icon="pause" label={`停下“${name}”`} size="xs" onClick={() => onPause(ids)} />}
        {state === "paused" && onResume && <IconButton icon="play" label={`继续“${name}”`} size="xs" onClick={() => onResume(ids)} />}
        {(state === "failed" || state === "canceled") && transfer.retryable !== false && onRetry && <IconButton icon="refresh" label={`重试“${name}”`} size="xs" onClick={() => onRetry(ids)} />}
        {state === "done" && onReveal && <IconButton icon="folder" label={`在文件夹里找到“${name}”`} size="xs" onClick={() => onReveal(transfer)} />}
        {ended(transfer) || state === "failed" ? onDismiss && <IconButton icon="close" label="从清单里拿掉" size="xs" onClick={() => onDismiss(ids)} /> : onCancel && <IconButton icon="close" label={`取消“${name}”`} size="xs" onClick={() => onCancel(ids)} />}
      </div>
    </li>
  );
}

/** 最近的速度。只看起伏，不标数字。 */
function Spark({ values }: { values: readonly number[] }) {
  const top = Math.max(...values, 1);
  const step = 48 / (values.length - 1);
  const line = values.map((value, index) => `${(index * step).toFixed(1)},${(15 - (value / top) * 13).toFixed(1)}`).join(" ");
  return (
    <svg className="du-files-spark" viewBox="0 0 48 16" width="48" height="16" aria-hidden="true">
      <polygon points={`0,16 ${line} 48,16`} />
      <polyline points={line} />
    </svg>
  );
}

export interface TransferSummaryProps {
  transfers: readonly Transfer[];
  onClick?: () => void;
  expanded?: boolean;
  className?: string;
}

/** 放在标题栏或角落的一小块：一圈进度加一句话。没有传输时不画。 */
export function TransferSummary({ transfers, onClick, expanded, className }: TransferSummaryProps) {
  const totals = totalTransfers(transfers);
  const seen = useRef(false);
  const [fresh, setFresh] = useState(false);
  const finished = totals.progress === 1;
  /* 从没完成到完成的那一下，轻轻弹一次。 */
  useLayoutEffect(() => {
    if (finished && seen.current) setFresh(true);
    if (!finished) setFresh(false);
    seen.current = !finished && transfers.length > 0;
  }, [finished, transfers.length]);
  if (transfers.length === 0) return null;
  const tone: Tone = totals.troubled > 0 ? "danger" : finished ? "success" : "accent";
  return (
    <button type="button" aria-expanded={expanded} aria-label={`传输：${describeTransfers(totals)}`} className={cx("du-files-root du-files-summary", className)} data-fresh={fresh || undefined} onClick={onClick}>
      <ProgressRing className="du-files-transfer-ring" label="总进度" value={percentOf(totals.progress ?? 0)} size={20} thickness={2.25} tone={tone}
        center={(finished || totals.troubled > 0) && <Icon name={totals.troubled > 0 ? "warning" : "check"} size="xs" strokeWidth={2.25} />} />
      <span className="du-files-num">{totals.running > 0 && totals.progress !== undefined ? `${Math.floor(totals.progress * 100)}%` : describeTransfers(totals)}</span>
    </button>
  );
}
