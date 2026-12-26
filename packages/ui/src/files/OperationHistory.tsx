import type { RootProps } from "../foundation/utils.ts";
import { useFileWords, type FileWords } from "./words.ts";
import { Avatar } from "../foundation/Avatar.tsx";
import { Person } from "../foundation/Person.tsx";
import { useRef, useState } from "react";
import type { KeyboardEvent } from "react";
import { Empty, ErrorState } from "../foundation/Empty.tsx";
import { Spinner } from "../foundation/Spinner.tsx";
import { Button, IconButton, TextButton } from "../foundation/Button.tsx";
import { dayTitle } from "../foundation/format.ts";
import { useWords } from "../foundation/words.tsx";
import { formatFullTime, formatTimeOfDay, toDate, daysApart } from "./format.ts";
import { FileLabel } from "./Glyph.tsx";
import { commandKey, composing, cx, useNow } from "./hooks.ts";
import { Icon, type FilesIconName } from "./icons.tsx";
import type { FileEntry, FileTime } from "./types.ts";
import type { VersionAuthor } from "./VersionHistory.tsx";
import "./base.css";
import "./history.css";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { SkeletonRows } from "../foundation/Loading.tsx";
import "./navigate.css";

export type OperationType = "create" | "upload" | "rename" | "move" | "copy" | "delete" | "restore" | "edit" | "tag" | "reorder";

/** done 已生效，undone 已撤销，working 正在撤销或重做，failed 撤销没成。 */
export type OperationState = "done" | "undone" | "working" | "failed";

export interface FileOperation {
  id: string;
  type: OperationType;
  at: FileTime;
  by?: VersionAuthor;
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

export interface OperationHistoryProps extends RootProps<HTMLElement> {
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
}

const marks = (w: FileWords): Record<OperationType, { icon: FilesIconName; word: string }> => ({
  create: { icon: "folderPlus", word: w.opCreate },
  upload: { icon: "upload", word: w.opUpload },
  rename: { icon: "edit", word: w.opRename },
  move: { icon: "move", word: w.move },
  copy: { icon: "copy", word: w.copy },
  delete: { icon: "trash", word: w.opDelete },
  restore: { icon: "undo", word: w.opRestore },
  edit: { icon: "edit", word: w.changed },
  tag: { icon: "tag", word: w.opTag },
  reorder: { icon: "sort", word: w.opReorder },
});

/** 一句话说清做了什么。撤销提示和历史用同一句。 */
export function describeOperation(w: FileWords, operation: Pick<FileOperation, "type" | "targets" | "from" | "to">): string {
  const { type, targets, from, to } = operation;
  const single = targets.length === 1;
  const first = targets[0]?.name ?? "";
  const what = single ? `“${first}”` : w.someItems(targets.length);
  switch (type) {
    case "rename":
      return single && from ? w.didRename(from, to ?? first) : w.didRenameMany(what);
    case "move":
      return w.didMove(what, to ?? "");
    case "copy":
      return w.didCopy(what, to ?? "");
    case "delete":
      return w.didDelete(what);
    case "restore":
      return w.didRestore(what);
    case "upload":
      return w.didUpload(what, to ? w.toPlace(to) : "");
    case "create":
      return w.didCreate(what);
    case "edit":
      return w.didEdit(what);
    case "tag":
      return w.didTag(what);
    case "reorder":
      return w.didReorder(to ? w.inPlace(to) : "");
  }
}

const stateOf = (operation: FileOperation): OperationState => operation.state ?? "done";
const canUndo = (operation: FileOperation) => operation.locked === undefined && (stateOf(operation) === "done" || stateOf(operation) === "failed");

/** 操作历史：谁在什么时候动了什么。能单独撤销，也能退回到某一步。撤销过的留在原位，可以重做。 */
export function OperationHistory(props: OperationHistoryProps) {
  const w = useFileWords();
  const { operations, label = w.operations, onUndo, onRedo, onRewind, onReveal, filterable = true, loading, error, onRetry, hasMore, onLoadMore, className } = props;
  const [types, setTypes] = useState<readonly OperationType[]>([]);
  const [people, setPeople] = useState<readonly string[]>([]);
  const [open, setOpen] = useState<ReadonlySet<string>>(() => new Set());
  /* 指着“退回到这里”时，先标出哪些会被撤销。 */
  const [aiming, setAiming] = useState<string | null>(null);
  const [asking, setAsking] = useState<string | null>(null);
  const [focusId, setFocusId] = useState<string | null>(null);
  const list = useRef<HTMLOListElement>(null);
  const now = useNow(props.now), { locale } = useWords();

  const shown = operations.filter((operation) => (types.length === 0 || types.includes(operation.type)) && (people.length === 0 || people.includes(operation.by?.name ?? "")));
  const base = toDate(now) ?? new Date();
  const days: { key: number; day: string; list: FileOperation[] }[] = [];
  for (const operation of shown) {
    const key = daysApart(toDate(operation.at) ?? base, base);
    const last = days.at(-1);
    if (last && last.key === key) last.list.push(operation);
    else days.push({ key, day: dayTitle(operation.at, now, locale), list: [operation] });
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
    if (operation.by) nameCounts.set(operation.by.name, (nameCounts.get(operation.by.name) ?? 0) + 1);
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
    <section style={props.style} ref={props.ref} aria-label={label} className={cx("du-files-root du-files-operations", className)} onKeyDown={onKeyDown}>
      <div className="du-files-operations-bar">
        {onUndo && (
          <Button size="sm" variant="ghost" icon="undo" disabledReason={latest ? undefined : w.nothingToUndo} hint={latest && w.undoWhat(describeOperation(w, latest))} onClick={() => latest && onUndo(latest)}>
            {w.undo}
          </Button>
        )}
        {onRedo && (
          <Button size="sm" variant="ghost" icon="redo" disabledReason={redoable ? undefined : w.nothingToRedo} hint={redoable && w.redoWhat(describeOperation(w, redoable))} onClick={() => redoable && onRedo(redoable)}>
            {w.redo}
          </Button>
        )}
        <span className="du-files-tools-space" />
        {filterable && operations.length > 0 && (
          <MenuButton
            label={w.whichOnes}
            align="end"
            size="sm"
            variant={narrowed ? "soft" : "ghost"}
            tone={narrowed ? "accent" : undefined}
            icon="filter"
            className="du-files-operations-filter"
            entries={[
              ...[...nameCounts].map(([name, count]) => ({ id: `by:${name}`, label: name, description: String(count), checked: people.includes(name), keepOpen: true, onSelect: () => setPeople(toggle(people, name)) })),
              { type: "separator" }, ...[...typeCounts].map(([type, count]) => ({ id: type, label: marks(w)[type].word, icon: <Icon name={marks(w)[type].icon} />, description: String(count), checked: types.includes(type), keepOpen: true, onSelect: () => setTypes(toggle(types, type)) })),
              ...(narrowed
                ? [
                    { type: "separator" as const }, {
                      id: "all",
                      label: w.showAll,
                      
                      onSelect: () => {
                        setTypes([]);
                        setPeople([]);
                      },
                    },
                  ]
                : []),
            ]}
          >
            {narrowed ? w.filtered : w.filter}
          </MenuButton>
        )}
      </div>
      {error ? (
        <ErrorState title={w.historyNotRead} actions={onRetry && <Button size="sm" icon="refresh" busy={loading} onClick={onRetry}>{w.tryAgain}</Button>} description={error} />
      ) : operations.length === 0 ? (
        loading ? (
          <SkeletonRows rows={5} label={w.readingHistory} />
        ) : (
          <Empty art={<Icon name="clock" size="xl" />} title={w.nothingDone} description={w.allKept} />
        )
      ) : shown.length === 0 ? (
        <Empty art={<Icon name="filter" size="xl" />} title={w.noneMatch} actions={<Button size="sm" onClick={() => {
                setTypes([]);
                setPeople([]);
              }}>
              {w.showAll}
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
                        {state === "working" ? <Spinner size="sm" /> : <Icon name={marks(w)[operation.type].icon} size="sm" />}
                      </span>
                      <div className="du-files-operation-main">
                        <p className="du-files-operation-text">
                          {describeOperation(w, operation)}
                          {state === "undone" && <em>{w.undone}</em>}
                        </p>
                        <p className="du-files-version-meta">
                          {operation.by && <Person name={operation.by.name} avatar={operation.by.avatar ?? <Avatar decorative kind={operation.by.kind ?? "person"} hue={operation.by.hue} name={operation.by.name} size="xs" />} />}
                          <time title={formatFullTime(w, operation.at)}>{formatTimeOfDay(w, operation.at)}</time>
                          {operation.type === "move" && operation.from && <span>{w.wasIn(operation.from)}</span>}
                          {many && (
                            <TextButton aria-expanded={unfolded} onClick={() => flip(operation.id)}>
                              {unfolded ? w.fold : w.seeWhich}
                            </TextButton>
                          )}
                        </p>
                        {state === "failed" && (
                          <p className="du-files-operation-problem" role="alert">
                            {w.undoFailed}{operation.reason ? `：${operation.reason}` : ""}
                          </p>
                        )}
                        {many && unfolded && (
                          <ul className="du-files-operation-targets">
                            {operation.targets.map((target) => (
                              <li key={target.id}>
                                {onReveal && operation.type !== "delete" ? (
                                  <button type="button" title={w.findIt} onClick={() => onReveal(target)}>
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
                          <div className="du-files-ask" role="group" aria-label={w.confirmRewind}>
                            <p>
                              {w.rewindNote(rewind.length)}
                            </p>
                            <div>
                              <Button size="sm" variant="solid" autoFocus onClick={() => {
                                  setAsking(null);
                                  setAiming(null);
                                  onRewind?.(operation, rewind);
                                }}>
                                {w.rewindHere}
                              </Button>
                              <Button size="sm" variant="ghost" onClick={() => setAsking(null)}>
                                {w.notYet}
                              </Button>
                            </div>
                          </div>
                        )}
                      </div>
                      <div className="du-files-operation-acts">
                        {!many && onReveal && operation.type !== "delete" && operation.targets[0] && (
                          <IconButton icon="folder" label={w.findNamed(operation.targets[0].name)} size="xs" onClick={() => operation.targets[0] && onReveal(operation.targets[0])} />
                        )}
                        {onRewind && rewind.length > 1 && state !== "undone" && asking !== operation.id && (
                          <IconButton icon="clock" label={w.rewindSteps(rewind.length)} size="xs" disabledReason={stuck && w.cannotRewind(stuck.locked)} onPointerEnter={() => setAiming(operation.id)} onPointerLeave={() => setAiming(null)} onFocus={() => setAiming(operation.id)} onBlur={() => setAiming(null)} onClick={() => setAsking(operation.id)} />
                        )}
                        {operation.locked !== undefined && state === "done" ? (
                          <span className="du-files-operation-lock" title={operation.locked}>
                            <Icon name="lock" size="xs" />
                            <span className="du-foundation-hidden">{w.cannotUndo}{operation.locked}</span>
                          </span>
                        ) : state === "undone" && onRedo ? (
                          <Button size="sm" variant="ghost" onClick={() => onRedo(operation)}>
                            {w.redo}
                          </Button>
                        ) : (
                          canUndo(operation) &&
                          onUndo && (
                            <Button size="sm" variant="ghost" onClick={() => onUndo(operation)}>
                              {state === "failed" ? w.again : w.undo}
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
                {w.earlier}
              </Button>
            </li>
          )}
        </ol>
      )}
    </section>
  );
}

