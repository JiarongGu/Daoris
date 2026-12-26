import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { fullTime } from "../foundation/format.ts";
import { useWords } from "../foundation/words.tsx";
import { useWorkspaceWords } from "./words.ts";
import { Grip } from "../foundation/Grip.tsx";
import { useReorder } from "../foundation/reorder.ts";
import { UndoNotice } from "../foundation/Toast.tsx";
import { InlineField } from "../forms/inputs/Inline.tsx";
import { CheckInput } from "../foundation/Check.tsx";
import { useEffect, useId, useRef, useState } from "react";
import type { ClipboardEvent, KeyboardEvent } from "react";
import { Empty } from "../foundation/Empty.tsx";
import { Icon } from "../foundation/Icon.tsx";
import { Button, IconButton } from "../foundation/Button.tsx";
import type { Awaitable, TimeInput } from "./types.ts";
import type { AssigneeOption } from "./AssigneePicker.tsx";
import type { ChecklistChange, ChecklistItem } from "./checklistModel.ts";
import { AssigneePicker } from "./AssigneePicker.tsx";
import { applyChecklistChange, parseChecklist } from "./checklistModel.ts";
import { useAnnouncer, useLatest, useNow } from "./internal/hooks.ts";
import { isComposing, isThenable, messageOf, nextId } from "./internal/util.ts";
import { dueInfo } from "./internal/time.ts";
import { LiveRegion } from "./internal/Feedback.tsx";
import "./styles/base.css";
import "./styles/board.css";
import { SkeletonRows } from "../foundation/Loading.tsx";
import { Callout } from "../foundation/Feedback.tsx";
import "./styles/lists.css";

export interface ChecklistProps extends RootProps<HTMLElement> {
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
  empty?: string;
  now?: TimeInput;
}

interface Waiting {
  key: string;
  change: ChecklistChange;
}

const NONE: readonly ChecklistItem[] = [];

export function Checklist({
  items, defaultItems = NONE, onChange, title: ownTitle, readOnly = false, fixed = false, people, currentUserId,
  defaultHideDone = false, loading = false, empty: ownEmptyText, now, className, style, ref,
}: ChecklistProps) {
  const w = useWorkspaceWords(), { locale } = useWords();
  const title = ownTitle ?? w.checklist;
  const emptyText = ownEmptyText ?? w.nothingToCheck;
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
  const [message, announce] = useAnnouncer();

  const base = items ?? inner;
  const settled = waiting.reduce<readonly ChecklistItem[]>((view, entry) => applyChecklistChange(view, entry.change), base);
  const latest = useLatest({ settled, items, onChange });
  const editable = !readOnly && !fixed;
  const done = settled.filter((item) => item.done).length;
  const complete = settled.length > 0 && done === settled.length;
  const shown = hideDone ? settled.filter((item) => !item.done || item.id === editing) : settled;
  // 隐藏已完成时，相邻的是看得见的那一项，所以按可见顺序换算目标位置
  const order = useReorder<HTMLUListElement>({ keys: shown.map(({ id }) => id), name: (at) => shown[at]?.text ?? "", onMove: (from, to) => { const item = shown[from], there = shown[to]; if (item && there) send({ type: "move", id: item.id, from: settled.indexOf(item), to: settled.indexOf(there) }); } });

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
      setError(messageOf(reason, w.failed));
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
        setError(messageOf(reason, w.changeNotSaved));
        if (change.type === "add") setDraft((text) => text || change.items.map((item) => item.text).join("；"));
        settle();
      },
    );
  };

  const add = (entries: Array<{ text: string; done: boolean }>) => {
    if (entries.length === 0) return;
    send({ type: "add", index: settled.length, items: entries.map((entry) => ({ id: nextId("item"), ...entry })) });
    setDraft("");
    if (entries.length > 1) announce(w.addedItems(entries.length));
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
    announce(w.deletedUndo(item.text));
  };

  // 隐藏已完成时，相邻的是看得见的那一项，所以按可见顺序换算目标位置
  const nudge = (item: ChecklistItem, step: 1 | -1, focus: string) => {
    const neighbour = shown[shown.findIndex((entry) => entry.id === item.id) + step];
    if (!neighbour) return;
    wanted.current = focus;
    const start = settled.findIndex((entry) => entry.id === item.id);
    const to = settled.findIndex((entry) => entry.id === neighbour.id);
    send({ type: "move", id: item.id, from: start, to });
    announce(w.itemMoved(item.text, to + 1, settled.length));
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
    <section style={style} ref={ref} className={cx("du-workspace-root du-workspace-checklist", className)} aria-labelledby={`${id}-title`}>
      <header className="du-workspace-head">
        <h3 id={`${id}-title`}>{title}</h3>
        {!loading && settled.length > 0 && (
          <span className="du-workspace-count" data-tone={complete ? "success" : undefined}>
            {complete ? w.allDone : `${done}/${settled.length}`}
          </span>
        )}
        {done > 0 && !complete && (
          <Button size="sm" variant="ghost" className="du-workspace-push" aria-pressed={hideDone} onClick={() => setHideDone(!hideDone)}>
            {hideDone ? w.showDone(done) : w.hideDone}
          </Button>
        )}
      </header>
      {!loading && settled.length > 0 && (
        <div className="du-workspace-progress" role="progressbar" aria-label={w.progress} aria-valuemin={0} aria-valuemax={settled.length} aria-valuenow={done} aria-valuetext={w.doneOf(done, settled.length)} data-complete={complete || undefined}>
          <span style={{ inlineSize: `${(done / settled.length) * 100}%` }} />
        </div>
      )}
      {error && <Callout size="sm" tone="danger" live onDismiss={() => setError(null)}>{error}</Callout>}
      {loading ? <SkeletonRows rows={4} label={w.loadingList} /> : settled.length === 0 && readOnly ? (
        <Empty art={<Icon name="success" size="lg" />} title={emptyText} />
      ) : (
        <ul {...order.box} className="du-workspace-check-list">
          {shown.map((item, at_) => {
            const due = item.due === undefined ? null : dueInfo(item.due, at, w, locale);
            const boxId = `${id}-box-${item.id}`;
            const saving = waiting.some(({ change }) => ("id" in change && change.id === item.id) || (change.type === "add" && change.items.some((entry) => entry.id === item.id)));
            return (
              <li
                key={item.id}
                className="du-workspace-check-row"
                {...order.item(at_)}
                data-done={item.done || undefined}
                aria-busy={saving || undefined}
                onKeyDown={(event) => onRowKey(event, item)}
              >
                {editable && (
                  <Grip quiet {...order.handle(at_)} />
                )}
                <CheckInput
                    id={boxId}
                    checked={item.done}
                    disabled={readOnly || Boolean(item.locked)}
                    aria-describedby={item.locked || item.note ? `${boxId}-note` : undefined}
                    onChange={(on) => send({ type: "toggle", id: item.id, done: on })}
                  />
                {editing === item.id ? (
                  <InlineField value={item.text} label={w.editText} allowEmpty onCommit={(text) => stopEditing(item, text)}
                    onClose={(byKey, saved) => { if (byKey) wanted.current = boxId; if (!saved) stopEditing(item, null); }} />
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
                      <span className="du-workspace-meta" data-due={item.done ? "later" : due.state} title={fullTime(item.due, locale)}>
                        <Icon name="calendar" size="sm" /><span className="du-foundation-hidden">{w.dueBy}</span>{due.label}
                      </span>
                    )}
                    {editable && (
                      <span className="du-workspace-reveal">
                        <IconButton size="xs" icon="edit" label={w.editItem(item.text)} onClick={() => setEditing(item.id)} />
                        <IconButton size="xs" tone="danger" icon="trash" label={w.deleteItem(item.text)} onClick={() => remove(item)} />
                      </span>
                    )}
                    {(people || item.assignee) && (
                      <AssigneePicker
                        variant="avatar"
                        size="sm"
                        label={w.assigneeOf(item.text)}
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
          {settled.length > 0 && shown.length === 0 && <li className="du-workspace-check-empty">{w.restDone}</li>}
        </ul>
      )}
      {removed && (
        <UndoNotice
          key={removed.item.id}
          onClose={() => setRemoved(null)}
          onUndo={() => {
            wanted.current = `${id}-box-${removed.item.id}`;
            send({ type: "restore", item: removed.item, index: removed.index });
            setRemoved(null);
          }}
        >
          {w.deleted(removed.item.text)}
        </UndoNotice>
      )}
      {editable && !loading && (
        <div className="du-workspace-check-add">
          <Icon name="plus" size="sm" />
          <input
            ref={input}
            id={`${id}-add`}
            value={draft}
            aria-label={w.addItem}
            placeholder={w.addItemHint}
            onChange={(event) => setDraft(event.target.value)}
            onPaste={onPaste}
            onKeyDown={(event) => {
              if (event.key !== "Enter" || isComposing(event)) return;
              event.preventDefault();
              const text = draft.trim();
              if (text) add([{ text, done: false }]);
            }}
          />
          {draft.trim() && <Button size="sm" variant="ghost" onClick={() => { add([{ text: draft.trim(), done: false }]); input.current?.focus(); }}>{w.add}</Button>}
        </div>
      )}
      <LiveRegion message={message} />
    </section>
  );
}

