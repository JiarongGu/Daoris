import { useEffect, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Empty, ErrorState } from "../foundation/empty.tsx";
import { Spinner } from "../foundation/spinner.tsx";
import { Button, IconButton, TextButton } from "../foundation/button.tsx";
import { formatDay, formatFullTime, formatTimeOfDay, toDate, daysApart } from "./format.ts";
import { FileLabel } from "./glyph.tsx";
import { commandKey, composing, cx, useEvent, useNow } from "./hooks.ts";
import { Icon, type FilesIconName } from "./icons.tsx";
import type { FileEntry, FileTime } from "./types.ts";
import { Actor } from "./VersionHistory.tsx";
import type { FileActor } from "./VersionHistory.tsx";
import "./base.css";
import "./history.css";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { SkeletonRows } from "../foundation/loading.tsx";
import "./navigate.css";

export type OperationType = "create" | "upload" | "rename" | "move" | "copy" | "delete" | "restore" | "edit" | "tag" | "reorder";

/** done 已生效，undone 已撤销，working 正在撤销或重做，failed 撤销没成。 */
export type OperationState = "done" | "undone" | "working" | "failed";

export interface FileOperation {
  id: string;
  type: OperationType;
  at: FileTime;
  actor?: FileActor;
  targets: readonly Pick<FileEntry, "id" | "name" | "kind">[];
  /** 改名前的名字，或移动前的位置。 */
  from?: string;
  to?: string;
  state?: OperationState;
  /** 不能撤销时写原因，例如“回收处已经清空”。写了就不给撤销。 */
  locked?: string;
  /** 撤销没成的原因。 */
  reason?: string;
}

export interface OperationHistoryProps {
  /** 从新到旧。 */
  operations: readonly FileOperation[];
  label?: string;
  onUndo?: (operation: FileOperation) => void;
  onRedo?: (operation: FileOperation) => void;
  /** 退回到这一步刚做完时。operations 是要依次撤销的，从新到旧。 */
  onRewind?: (to: FileOperation, operations: readonly FileOperation[]) => void;
  onReveal?: (target: Pick<FileEntry, "id" | "name" | "kind">) => void;
  /** 只看哪些人、哪些事。 */
  filterable?: boolean;
  loading?: boolean;
  error?: string | null;
  onRetry?: () => void;
  hasMore?: boolean;
  onLoadMore?: () => void;
  now?: FileTime;
  className?: string;
}

const marks: Record<OperationType, { icon: FilesIconName; word: string }> = {
  create: { icon: "folderPlus", word: "新建" },
  upload: { icon: "upload", word: "上传" },
  rename: { icon: "edit", word: "改名" },
  move: { icon: "move", word: "移动" },
  copy: { icon: "copy", word: "复制" },
  delete: { icon: "trash", word: "删除" },
  restore: { icon: "undo", word: "恢复" },
  edit: { icon: "edit", word: "修改" },
  tag: { icon: "tag", word: "改标签" },
  reorder: { icon: "sort", word: "调整顺序" },
};

/** 一句话说清做了什么。撤销提示和历史用同一句。 */
export function describeOperation(operation: Pick<FileOperation, "type" | "targets" | "from" | "to">): string {
  const { type, targets, from, to } = operation;
  const single = targets.length === 1;
  const first = targets[0]?.name ?? "";
  const what = single ? `“${first}”` : ` ${targets.length} 项`;
  switch (type) {
    case "rename":
      return single && from ? `把“${from}”改名为“${to ?? first}”` : `给${what}改了名`;
    case "move":
      return `把${what}移到“${to ?? ""}”`;
    case "copy":
      return `把${what}复制到“${to ?? ""}”`;
    case "delete":
      return `删除了${what}`;
    case "restore":
      return `恢复了${what}`;
    case "upload":
      return `上传了${what}${to ? `到“${to}”` : ""}`;
    case "create":
      return `新建了${what}`;
    case "edit":
      return `修改了${what}`;
    case "tag":
      return `改了${what}的标签`;
    case "reorder":
      return `调整了${to ? `“${to}”里的` : ""}顺序`;
  }
}

const stateOf = (operation: FileOperation): OperationState => operation.state ?? "done";
const canUndo = (operation: FileOperation) => operation.locked === undefined && (stateOf(operation) === "done" || stateOf(operation) === "failed");

/** 操作历史：谁在什么时候动了什么。能单独撤销，也能退回到某一步。撤销过的留在原位，可以重做。 */
export function OperationHistory(props: OperationHistoryProps) {
  const { operations, label = "操作历史", onUndo, onRedo, onRewind, onReveal, filterable = true, loading, error, onRetry, hasMore, onLoadMore, className } = props;
  const [types, setTypes] = useState<readonly OperationType[]>([]);
  const [people, setPeople] = useState<readonly string[]>([]);
  const [open, setOpen] = useState<ReadonlySet<string>>(() => new Set());
  /* 指着“退回到这里”时，先标出哪些会被撤销。 */
  const [aiming, setAiming] = useState<string | null>(null);
  const [asking, setAsking] = useState<string | null>(null);
  const [focusId, setFocusId] = useState<string | null>(null);
  const list = useRef<HTMLOListElement>(null);
  const now = useNow(props.now);

  const shown = operations.filter((operation) => (types.length === 0 || types.includes(operation.type)) && (people.length === 0 || people.includes(operation.actor?.name ?? "")));
  const base = toDate(now) ?? new Date();
  const days: { key: number; day: string; list: FileOperation[] }[] = [];
  for (const operation of shown) {
    const key = daysApart(toDate(operation.at) ?? base, base);
    const last = days.at(-1);
    if (last && last.key === key) last.list.push(operation);
    else days.push({ key, day: formatDay(operation.at, now), list: [operation] });
  }

  const latest = operations.find(canUndo);
  const redoable = [...operations].reverse().find((operation) => stateOf(operation) === "undone");
  const current = shown.find((operation) => operation.id === focusId)?.id ?? shown[0]?.id ?? null;

  /** 要退回到 id 刚做完时，得撤销哪些。 */
  const above = (id: string) => operations.slice(0, operations.findIndex((operation) => operation.id === id)).filter((operation) => stateOf(operation) !== "undone");
  const affected = new Set(aiming || asking ? above(asking ?? aiming ?? "").map((operation) => operation.id) : []);

  const typeCounts = new Map<OperationType, number>();
  const nameCounts = new Map<string, number>();
  for (const operation of operations) {
    typeCounts.set(operation.type, (typeCounts.get(operation.type) ?? 0) + 1);
    if (operation.actor) nameCounts.set(operation.actor.name, (nameCounts.get(operation.actor.name) ?? 0) + 1);
  }
  const toggle = <T,>(all: readonly T[], one: T) => (all.includes(one) ? all.filter((other) => other !== one) : [...all, one]);
  const narrowed = types.length + people.length > 0;

  const flip = (id: string) =>
    setOpen((before) => {
      const next = new Set(before);
      if (!next.delete(id)) next.add(id);
      return next;
    });

  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (composing(event)) return;
    if (commandKey(event) && event.key.toLowerCase() === "z") {
      const redo = event.shiftKey;
      const operation = redo ? redoable : latest;
      const act = redo ? onRedo : onUndo;
      if (!operation || !act) return;
      event.preventDefault();
      event.stopPropagation();
      act(operation);
      return;
    }
    if ((event.target as Element).closest("button")) return;
    const at = shown.findIndex((operation) => operation.id === current);
    const operation = shown[at];
    const go = (to: FileOperation | undefined) => {
      event.preventDefault();
      if (!to) return;
      setFocusId(to.id);
      Array.from(list.current?.querySelectorAll<HTMLElement>("[data-operation]") ?? []).find((element) => element.dataset.operation === to.id)?.focus();
    };
    if (event.key === "ArrowDown") go(shown[at + 1]);
    else if (event.key === "ArrowUp") go(shown[at - 1]);
    else if (event.key === "Home") go(shown[0]);
    else if (event.key === "End") go(shown.at(-1));
    else if ((event.key === "Enter" || event.key === " ") && operation && operation.targets.length > 1) {
      event.preventDefault();
      flip(operation.id);
    } else if (event.key === "Escape" && asking) {
      event.preventDefault();
      event.stopPropagation();
      setAsking(null);
    }
  };

  return (
    <section aria-label={label} className={cx("du-files-root du-files-operations", className)} onKeyDown={onKeyDown}>
      <div className="du-files-operations-bar">
        {onUndo && (
          <Button size="sm" variant="ghost" icon="undo" disabledReason={latest ? undefined : "没有可以撤销的"} hint={latest && `撤销：${describeOperation(latest)}`} onClick={() => latest && onUndo(latest)}>
            撤销
          </Button>
        )}
        {onRedo && (
          <Button size="sm" variant="ghost" icon="redo" disabledReason={redoable ? undefined : "没有可以重做的"} hint={redoable && `重做：${describeOperation(redoable)}`} onClick={() => redoable && onRedo(redoable)}>
            重做
          </Button>
        )}
        <span className="du-files-tools-space" />
        {filterable && operations.length > 0 && (
          <MenuButton
            label="只看哪些"
            align="end"
            size="sm"
            variant={narrowed ? "soft" : "ghost"}
            tone={narrowed ? "accent" : undefined}
            icon="filter"
            className="du-files-operations-filter"
            entries={[
              ...[...nameCounts].map(([name, count]) => ({ id: `by:${name}`, label: name, description: String(count), checked: people.includes(name), keepOpen: true, onSelect: () => setPeople(toggle(people, name)) })),
              { type: "separator" }, ...[...typeCounts].map(([type, count]) => ({ id: type, label: marks[type].word, icon: <Icon name={marks[type].icon} />, description: String(count), checked: types.includes(type), keepOpen: true, onSelect: () => setTypes(toggle(types, type)) })),
              ...(narrowed
                ? [
                    { type: "separator" as const }, {
                      id: "all",
                      label: "全部都看",
                      
                      onSelect: () => {
                        setTypes([]);
                        setPeople([]);
                      },
                    },
                  ]
                : []),
            ]}
          >
            {narrowed ? "已筛选" : "筛选"}
          </MenuButton>
        )}
      </div>
      {error ? (
        <ErrorState title="没有取到历史" actions={onRetry && <Button size="sm" icon="refresh" busy={loading} onClick={onRetry}>再试一次</Button>} description={error} />
      ) : operations.length === 0 ? (
        loading ? (
          <SkeletonRows rows={5} label="正在取历史" />
        ) : (
          <Empty art={<Icon name="clock" size="xl" />} title="还没有动过" description="改名、移动、删除都会记在这里，能撤销。" />
        )
      ) : shown.length === 0 ? (
        <Empty art={<Icon name="filter" size="xl" />} title="没有符合的" actions={<Button size="sm" onClick={() => {
                setTypes([]);
                setPeople([]);
              }}>
              全部都看
            </Button>} />
      ) : (
        <ol ref={list} className="du-files-operations-list">
          {days.map(({ key, day, list: mine }) => (
            <li key={`${key}-${mine[0]?.id}`}>
              <p className="du-files-day">{day}</p>
              <ol>
                {mine.map((operation) => {
                  const state = stateOf(operation);
                  const many = operation.targets.length > 1;
                  const unfolded = open.has(operation.id);
                  const rewind = onRewind ? above(operation.id) : [];
                  const stuck = rewind.find((one) => one.locked !== undefined);
                  return (
                    <li
                      key={operation.id}
                      data-operation={operation.id}
                      data-state={state}
                      data-affected={affected.has(operation.id) || undefined}
                      tabIndex={operation.id === current ? 0 : -1}
                      className="du-files-operation"
                      onFocus={(event) => {
                        if (event.target === event.currentTarget) setFocusId(operation.id);
                      }}
                    >
                      <span className="du-files-operation-mark" data-type={operation.type} aria-hidden="true">
                        {state === "working" ? <Spinner size="sm" /> : <Icon name={marks[operation.type].icon} size="sm" />}
                      </span>
                      <div className="du-files-operation-main">
                        <p className="du-files-operation-text">
                          {describeOperation(operation)}
                          {state === "undone" && <em>已撤销</em>}
                        </p>
                        <p className="du-files-version-meta">
                          {operation.actor && (
                            <span>
                              <Actor actor={operation.actor} size={15} />
                              {operation.actor.name}
                            </span>
                          )}
                          <time title={formatFullTime(operation.at)}>{formatTimeOfDay(operation.at)}</time>
                          {operation.type === "move" && operation.from && <span>原来在“{operation.from}”</span>}
                          {many && (
                            <TextButton aria-expanded={unfolded} onClick={() => flip(operation.id)}>
                              {unfolded ? "收起" : "看是哪些"}
                            </TextButton>
                          )}
                        </p>
                        {state === "failed" && (
                          <p className="du-files-operation-problem" role="alert">
                            没有撤销成{operation.reason ? `：${operation.reason}` : ""}
                          </p>
                        )}
                        {many && unfolded && (
                          <ul className="du-files-operation-targets">
                            {operation.targets.map((target) => (
                              <li key={target.id}>
                                {onReveal && operation.type !== "delete" ? (
                                  <button type="button" title="找到它" onClick={() => onReveal(target)}>
                                    <FileLabel entry={target} size={15} />
                                  </button>
                                ) : (
                                  <FileLabel entry={target} size={15} />
                                )}
                              </li>
                            ))}
                          </ul>
                        )}
                        {asking === operation.id && (
                          <div className="du-files-ask" role="group" aria-label="确认退回">
                            <p>
                              会依次撤销上面标出的 {rewind.length} 步，退回到这一步刚做完的时候。之后还能重做。
                            </p>
                            <div>
                              <Button size="sm" variant="solid" autoFocus onClick={() => {
                                  setAsking(null);
                                  setAiming(null);
                                  onRewind?.(operation, rewind);
                                }}>
                                退回到这里
                              </Button>
                              <Button size="sm" variant="ghost" onClick={() => setAsking(null)}>
                                先不
                              </Button>
                            </div>
                          </div>
                        )}
                      </div>
                      <div className="du-files-operation-acts">
                        {!many && onReveal && operation.type !== "delete" && operation.targets[0] && (
                          <IconButton icon="folder" label={`找到“${operation.targets[0].name}”`} size="xs" onClick={() => operation.targets[0] && onReveal(operation.targets[0])} />
                        )}
                        {onRewind && rewind.length > 1 && state !== "undone" && asking !== operation.id && (
                          <IconButton icon="clock" label={`退回到这里，撤销 ${rewind.length} 步`} size="xs" disabledReason={stuck && `退不回去：${stuck.locked}`} onPointerEnter={() => setAiming(operation.id)} onPointerLeave={() => setAiming(null)} onFocus={() => setAiming(operation.id)} onBlur={() => setAiming(null)} onClick={() => setAsking(operation.id)} />
                        )}
                        {operation.locked !== undefined && state === "done" ? (
                          <span className="du-files-operation-lock" title={operation.locked}>
                            <Icon name="lock" size="xs" />
                            <span className="du-foundation-hidden">不能撤销：{operation.locked}</span>
                          </span>
                        ) : state === "undone" && onRedo ? (
                          <Button size="sm" variant="ghost" onClick={() => onRedo(operation)}>
                            重做
                          </Button>
                        ) : (
                          canUndo(operation) &&
                          onUndo && (
                            <Button size="sm" variant="ghost" onClick={() => onUndo(operation)}>
                              {state === "failed" ? "再试" : "撤销"}
                            </Button>
                          )
                        )}
                      </div>
                    </li>
                  );
                })}
              </ol>
            </li>
          ))}
          {hasMore && onLoadMore && (
            <li>
              <Button size="sm" variant="ghost" busy={loading} onClick={onLoadMore} className="du-files-history-more">
                再往前看
              </Button>
            </li>
          )}
        </ol>
      )}
    </section>
  );
}

/* ---------- 刚做完时的一句提示 ---------- */

export interface UndoNoticeProps {
  /** 换一个值就重新计时。null 表示没有要说的。 */
  id: string | null;
  children: ReactNode;
  onUndo?: () => void;
  undoLabel?: string;
  onClose: () => void;
  /** 停多久，毫秒。鼠标或焦点在上面时不走。0 表示不自动关。 */
  duration?: number;
  tone?: "neutral" | "danger";
  busy?: boolean;
  className?: string;
}

/** 做完之后底下出现的一条：说清做了什么，给一次撤销的机会。 */
export function UndoNotice(props: UndoNoticeProps) {
  /* 换了 id 就是新的一条，计时从头来。 */
  return props.id === null ? null : <Notice key={props.id} {...props} />;
}

function Notice({ children, onUndo, undoLabel = "撤销", onClose, duration = 7000, tone = "neutral", busy, className }: UndoNoticeProps) {
  const [held, setHeld] = useState(false);
  const left = useRef(duration);
  const close = useEvent(onClose);
  useEffect(() => {
    if (duration <= 0 || held || busy) return;
    const start = Date.now();
    const timer = setTimeout(close, left.current);
    return () => {
      clearTimeout(timer);
      /* 至少再留一秒，免得刚移开就没了。 */
      left.current = Math.max(1000, left.current - (Date.now() - start));
    };
  }, [held, busy, duration, close]);
  return (
    <div
      role={tone === "danger" ? "alert" : "status"}
      className={cx("du-files-root du-files-notice", className)}
      data-tone={tone}
      onPointerEnter={() => setHeld(true)}
      onPointerLeave={() => setHeld(false)}
      onFocus={() => setHeld(true)}
      onBlur={() => setHeld(false)}
      onKeyDown={(event) => {
        if (event.key === "Escape") {
          event.stopPropagation();
          close();
        }
      }}
    >
      {duration > 0 && !busy && (
        <svg className="du-files-notice-clock" data-held={held || undefined} viewBox="0 0 16 16" width="16" height="16" aria-hidden="true">
          <circle cx="8" cy="8" r="6.25" />
          <circle cx="8" cy="8" r="6.25" pathLength={1} style={{ animationDuration: `${duration}ms` }} />
        </svg>
      )}
      {busy && <Spinner size="sm" />}
      <span className="du-files-notice-text">{children}</span>
      {onUndo && (
        <button type="button" className="du-files-notice-undo" disabled={busy} onClick={onUndo}>
          {undoLabel}
        </button>
      )}
      <button type="button" className="du-files-notice-close" aria-label="关掉" title="关掉" onClick={close}>
        <Icon name="close" size="sm" />
      </button>
    </div>
  );
}
