import { useEffect, useId, useRef, useState } from "react";
import type { ClipboardEvent, KeyboardEvent, PointerEvent as ReactPointerEvent } from "react";
import { Empty } from "../foundation/empty.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import type { Awaitable, TimeInput } from "./types.ts";
import type { AssigneeOption } from "./AssigneePicker.tsx";
import type { ChecklistChange, ChecklistItem } from "./checklistModel.ts";
import { AssigneePicker } from "./AssigneePicker.tsx";
import { applyChecklistChange, parseChecklist } from "./checklistModel.ts";
import { useAnnouncer, useLatest, useNow, useShift } from "./internal/hooks.ts";
import { arrayMove, isComposing, isThenable, messageOf, nextId } from "./internal/util.ts";
import { dueInfo, fullTime } from "./internal/time.ts";
import { LiveRegion, Notice, Skeleton, UndoBar } from "./internal/Feedback.tsx";
import "./styles/base.css";
import "./styles/board.css";
import "./styles/lists.css";

export interface ChecklistProps {
  items?: readonly ChecklistItem[];
  defaultItems?: readonly ChecklistItem[];
  /** 返回 Promise 时先行显示结果，拒绝则退回并说明。 */
  onChange?: (items: ChecklistItem[], change: ChecklistChange) => Awaitable<unknown>;
  title?: string;
  readOnly?: boolean;
  /** 只能勾选，不能增删改。 */
  fixed?: boolean;
  /** 给出候选人后，每一项都能单独指派。 */
  people?: readonly AssigneeOption[];
  currentUserId?: string;
  defaultHideDone?: boolean;
  loading?: boolean;
  emptyText?: string;
  now?: TimeInput;
}

interface Waiting {
  key: string;
  change: ChecklistChange;
}

const NONE: readonly ChecklistItem[] = [];

export function Checklist({
  items, defaultItems = NONE, onChange, title = "检查清单", readOnly = false, fixed = false, people, currentUserId,
  defaultHideDone = false, loading = false, emptyText = "还没有要检查的事", now,
}: ChecklistProps) {
  const id = useId();
  const at = useNow(now);
  const list = useRef<HTMLUListElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const wanted = useRef<string | null>(null);
  const cancelSort = useRef<(() => void) | null>(null);
  const [inner, setInner] = useState(defaultItems);
  const [waiting, setWaiting] = useState<readonly Waiting[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [hideDone, setHideDone] = useState(defaultHideDone);
  const [editing, setEditing] = useState<string | null>(null);
  const [draft, setDraft] = useState("");
  const [removed, setRemoved] = useState<{ item: ChecklistItem; index: number } | null>(null);
  const [sorting, setSorting] = useState<{ id: string; to: number } | null>(null);
  const [message, announce] = useAnnouncer();

  const base = items ?? inner;
  const settled = waiting.reduce<readonly ChecklistItem[]>((view, entry) => applyChecklistChange(view, entry.change), base);
  const latest = useLatest({ settled, items, onChange });
  const editable = !readOnly && !fixed;
  const done = settled.filter((item) => item.done).length;
  const complete = settled.length > 0 && done === settled.length;
  const from = sorting ? settled.findIndex((item) => item.id === sorting.id) : -1;
  const ordered = sorting && from >= 0 ? arrayMove(settled, from, sorting.to) : settled;
  const shown = hideDone ? ordered.filter((item) => !item.done || item.id === editing) : ordered;

  useShift(list);
  useEffect(() => () => cancelSort.current?.(), []);
  useEffect(() => {
    const target = wanted.current;
    if (target === null) return;
    wanted.current = null;
    document.getElementById(target)?.focus();
  });

  const send = (change: ChecklistChange) => {
    const next = applyChecklistChange(latest.current.settled, change);
    setError(null);
    let result: unknown;
    try {
      result = latest.current.onChange?.(next, change);
    } catch (reason) {
      setError(messageOf(reason));
      return;
    }
    if (!isThenable(result)) {
      if (latest.current.items === undefined) setInner((view) => applyChecklistChange(view, change));
      return;
    }
    const key = nextId("change");
    const settle = () => setWaiting((entries) => entries.filter((entry) => entry.key !== key));
    setWaiting((entries) => [...entries, { key, change }]);
    result.then(
      () => {
        if (latest.current.items === undefined) setInner((view) => applyChecklistChange(view, change));
        settle();
      },
      (reason: unknown) => {
        setError(messageOf(reason, "刚才的改动没有保存"));
        if (change.type === "add") setDraft((text) => text || change.items.map((item) => item.text).join("；"));
        settle();
      },
    );
  };

  const add = (entries: Array<{ text: string; done: boolean }>) => {
    if (entries.length === 0) return;
    send({ type: "add", index: settled.length, items: entries.map((entry) => ({ id: nextId("item"), ...entry })) });
    setDraft("");
    if (entries.length > 1) announce(`已添加 ${entries.length} 项`);
  };

  const onPaste = (event: ClipboardEvent<HTMLInputElement>) => {
    const text = event.clipboardData.getData("text/plain");
    if (!/\r?\n/.test(text.trim())) return;
    event.preventDefault();
    const lines = parseChecklist(text);
    const lead = draft.trim();
    add(lead ? [{ text: lead, done: false }, ...lines] : lines);
  };

  const remove = (item: ChecklistItem) => {
    const index = settled.findIndex((entry) => entry.id === item.id);
    const seen = shown.findIndex((entry) => entry.id === item.id);
    const beside = shown[seen + 1] ?? shown[seen - 1];
    wanted.current = beside ? `${id}-box-${beside.id}` : `${id}-add`;
    setRemoved({ item, index });
    send({ type: "remove", item, index });
    announce(`已删除「${item.text}」，可以撤销`);
  };

  // 隐藏已完成时，相邻的是看得见的那一项，所以按可见顺序换算目标位置
  const nudge = (item: ChecklistItem, step: 1 | -1, focus: string) => {
    const neighbour = shown[shown.findIndex((entry) => entry.id === item.id) + step];
    if (!neighbour) return;
    wanted.current = focus;
    const start = settled.findIndex((entry) => entry.id === item.id);
    const to = settled.findIndex((entry) => entry.id === neighbour.id);
    send({ type: "move", id: item.id, from: start, to });
    announce(`「${item.text}」移到第 ${to + 1} 位，共 ${settled.length} 项`);
  };

  const startSort = (event: ReactPointerEvent<HTMLElement>, item: ChecklistItem) => {
    if (event.button !== 0 || !event.isPrimary || cancelSort.current) return;
    const { pointerId } = event;
    const start = settled.findIndex((entry) => entry.id === item.id);
    let to = start;
    const locate = (y: number) => {
      const root = list.current;
      if (!root) return start;
      const top = root.getBoundingClientRect().top - root.scrollTop;
      let last = -1;
      for (const row of root.querySelectorAll<HTMLElement>("[data-shift]")) {
        if (row.dataset.shift === item.id) continue;
        if (y < top + row.offsetTop + row.offsetHeight / 2) break;
        last = latest.current.settled.findIndex((entry) => entry.id === row.dataset.shift);
      }
      // last 是上方那一项的原下标；拿走自己之后，排在后面的都往前挪一位
      return last < start ? last + 1 : last;
    };
    const onMove = (move: PointerEvent) => {
      if (move.pointerId !== pointerId) return;
      const next = locate(move.clientY);
      if (next === to) return;
      to = next;
      setSorting({ id: item.id, to });
    };
    const finish = (keep: boolean) => {
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
      window.removeEventListener("pointercancel", onCancel);
      window.removeEventListener("keydown", onKey, true);
      cancelSort.current = null;
      setSorting(null);
      if (keep && to !== start) {
        send({ type: "move", id: item.id, from: start, to });
        announce(`「${item.text}」移到第 ${to + 1} 位，共 ${latest.current.settled.length} 项`);
      }
    };
    const onUp = (up: PointerEvent) => {
      if (up.pointerId === pointerId) finish(true);
    };
    const onCancel = () => finish(false);
    const onKey = (key: globalThis.KeyboardEvent) => {
      if (key.key !== "Escape") return;
      key.preventDefault();
      key.stopPropagation();
      finish(false);
    };
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    window.addEventListener("pointercancel", onCancel);
    window.addEventListener("keydown", onKey, true);
    cancelSort.current = onCancel;
    setSorting({ id: item.id, to });
  };

  const onRowKey = (event: KeyboardEvent, item: ChecklistItem) => {
    if (!editable || editing === item.id) return;
    if (event.altKey && (event.key === "ArrowUp" || event.key === "ArrowDown")) {
      event.preventDefault();
      const focus = event.target instanceof HTMLElement && event.target.id ? event.target.id : `${id}-box-${item.id}`;
      nudge(item, event.key === "ArrowUp" ? -1 : 1, focus);
    } else if (event.key === "F2") {
      event.preventDefault();
      setEditing(item.id);
    }
  };

  const stopEditing = (item: ChecklistItem, text: string | null) => {
    const next = text?.trim();
    setEditing(null);
    if (next && next !== item.text) send({ type: "edit", id: item.id, text: next });
  };

  return (
    <section className="du-workspace-root du-workspace-checklist" aria-labelledby={`${id}-title`}>
      <header className="du-workspace-head">
        <h3 id={`${id}-title`}>{title}</h3>
        {!loading && settled.length > 0 && (
          <span className="du-workspace-count" data-tone={complete ? "success" : undefined}>
            {complete ? "全部完成" : `${done}/${settled.length}`}
          </span>
        )}
        {done > 0 && !complete && (
          <Button size="sm" variant="ghost" className="du-workspace-push" aria-pressed={hideDone} onClick={() => setHideDone(!hideDone)}>
            {hideDone ? `显示已完成 ${done} 项` : "隐藏已完成"}
          </Button>
        )}
      </header>
      {!loading && settled.length > 0 && (
        <div className="du-workspace-progress" role="progressbar" aria-label="完成进度" aria-valuemin={0} aria-valuemax={settled.length} aria-valuenow={done} aria-valuetext={`完成 ${done} 项，共 ${settled.length} 项`} data-complete={complete || undefined}>
          <span style={{ inlineSize: `${(done / settled.length) * 100}%` }} />
        </div>
      )}
      {error && <Notice onDismiss={() => setError(null)}>{error}</Notice>}
      {loading ? <Skeleton rows={4} label="正在载入清单" /> : settled.length === 0 && readOnly ? (
        <Empty art={<Icon name="success" size="lg" />} title={emptyText} />
      ) : (
        <ul ref={list} className="du-workspace-check-list" data-sorting={sorting ? true : undefined}>
          {shown.map((item) => {
            const due = item.due === undefined ? null : dueInfo(item.due, at);
            const boxId = `${id}-box-${item.id}`;
            const saving = waiting.some(({ change }) => ("id" in change && change.id === item.id) || (change.type === "add" && change.items.some((entry) => entry.id === item.id)));
            return (
              <li
                key={item.id}
                className="du-workspace-check-row"
                data-shift={item.id}
                data-done={item.done || undefined}
                data-active={sorting?.id === item.id || undefined}
                aria-busy={saving || undefined}
                onKeyDown={(event) => onRowKey(event, item)}
              >
                {editable && (
                  <button
                    type="button"
                    id={`${id}-grip-${item.id}`}
                    className="du-workspace-grip"
                    aria-label={`移动「${item.text}」，按上下方向键`}
                    onPointerDown={(event) => startSort(event, item)}
                    onKeyDown={(event) => {
                      if (event.altKey || (event.key !== "ArrowUp" && event.key !== "ArrowDown")) return;
                      event.preventDefault();
                      nudge(item, event.key === "ArrowUp" ? -1 : 1, event.currentTarget.id);
                    }}
                  >
                    <Icon name="drag" size="sm" />
                  </button>
                )}
                <span className="du-workspace-check">
                  <input
                    id={boxId}
                    type="checkbox"
                    checked={item.done}
                    disabled={readOnly || Boolean(item.locked)}
                    aria-describedby={item.locked || item.note ? `${boxId}-note` : undefined}
                    onChange={(event) => send({ type: "toggle", id: item.id, done: event.target.checked })}
                  />
                  <Icon name="check" size="xs" />
                </span>
                {editing === item.id ? (
                  <EditText
                    text={item.text}
                    onDone={(text, byKey) => {
                      if (byKey) wanted.current = boxId;
                      stopEditing(item, text);
                    }}
                  />
                ) : (
                  <span className="du-workspace-check-body">
                    <label htmlFor={boxId}>{item.text}</label>
                    {(item.locked || item.note) && (
                      <small id={`${boxId}-note`}>
                        {item.locked && <Icon name="lock" size="xs" />}
                        {item.locked ?? item.note}
                      </small>
                    )}
                  </span>
                )}
                {editing !== item.id && (
                  <span className="du-workspace-check-side">
                    {due && item.due !== undefined && (
                      <span className="du-workspace-meta" data-due={item.done ? "later" : due.state} title={fullTime(item.due)}>
                        <Icon name="calendar" size="sm" /><span className="du-foundation-hidden">截止</span>{due.label}
                      </span>
                    )}
                    {editable && (
                      <span className="du-workspace-reveal">
                        <IconButton size="xs" icon="edit" label={`修改「${item.text}」`} onClick={() => setEditing(item.id)} />
                        <IconButton size="xs" tone="danger" icon="trash" label={`删除「${item.text}」`} onClick={() => remove(item)} />
                      </span>
                    )}
                    {(people || item.assignee) && (
                      <AssigneePicker
                        appearance="avatar"
                        size="sm"
                        label={`「${item.text}」的负责人`}
                        options={people ?? []}
                        people={item.assignee ? [item.assignee] : []}
                        value={item.assignee ? [item.assignee.id] : []}
                        currentUserId={currentUserId}
                        readOnly={!people || readOnly || fixed}
                        onChange={(ids) => send({ type: "assign", id: item.id, assignee: people?.find((person) => person.id === ids[0]) })}
                      />
                    )}
                  </span>
                )}
              </li>
            );
          })}
          {settled.length === 0 && <li className="du-workspace-check-empty">{emptyText}</li>}
          {settled.length > 0 && shown.length === 0 && <li className="du-workspace-check-empty">剩下的都做完了</li>}
        </ul>
      )}
      {removed && (
        <UndoBar
          key={removed.item.id}
          onExpire={() => setRemoved(null)}
          onUndo={() => {
            wanted.current = `${id}-box-${removed.item.id}`;
            send({ type: "restore", item: removed.item, index: removed.index });
            setRemoved(null);
          }}
        >
          已删除「{removed.item.text}」
        </UndoBar>
      )}
      {editable && !loading && (
        <div className="du-workspace-check-add">
          <Icon name="plus" size="sm" />
          <input
            ref={input}
            id={`${id}-add`}
            value={draft}
            aria-label="添加一项"
            placeholder="添加一项，回车确认；可粘贴多行"
            onChange={(event) => setDraft(event.target.value)}
            onPaste={onPaste}
            onKeyDown={(event) => {
              if (event.key !== "Enter" || isComposing(event)) return;
              event.preventDefault();
              const text = draft.trim();
              if (text) add([{ text, done: false }]);
            }}
          />
          {draft.trim() && <Button size="sm" variant="ghost" onClick={() => { add([{ text: draft.trim(), done: false }]); input.current?.focus(); }}>添加</Button>}
        </div>
      )}
      <LiveRegion message={message} />
    </section>
  );
}

/** 就地修改：回车和失焦保存，Esc 放弃。 */
function EditText({ text, onDone }: { text: string; onDone: (text: string | null, byKey: boolean) => void }) {
  const input = useRef<HTMLInputElement>(null);
  const [value, setValue] = useState(text);
  const closed = useRef(false);
  const close = (next: string | null, byKey: boolean) => {
    // 回车保存之后元素被移除，浏览器可能再触发一次失焦
    if (closed.current) return;
    closed.current = true;
    onDone(next, byKey);
  };
  useEffect(() => {
    input.current?.focus();
    input.current?.select();
  }, []);
  return (
    <input
      ref={input}
      className="du-workspace-input du-workspace-check-edit"
      value={value}
      aria-label="修改内容"
      onChange={(event) => setValue(event.target.value)}
      onBlur={() => close(value, false)}
      onKeyDown={(event) => {
        event.stopPropagation();
        if (isComposing(event)) return;
        if (event.key === "Enter") close(value, true);
        else if (event.key === "Escape") close(null, true);
        else return;
        event.preventDefault();
      }}
    />
  );
}
