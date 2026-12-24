/*
  排在后面的话。能拖着换次序、拿回来改、现在就送、中途递过去。
  哪一条到了哪一步都由应用说，这里不自己往前推。
*/
import { useLayoutEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from "react";
import { announce } from "../../foundation/announce.ts";
import { IconButton, TextButton } from "../../foundation/button.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/icon.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { cx } from "../../foundation/utils.ts";
import { untilText } from "../core/format.ts";
import { Layer } from "../core/layer.tsx";
import { EntryMenu } from "../parts/menu.tsx";
import type { Handled, QueuedPrompt, ToolEntry } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/queue.css";

export interface PromptQueueProps {
  items: readonly QueuedPrompt[];
  paused?: boolean;
  onPausedChange?: (paused: boolean) => void;
  /** 新的次序，全部编号。 */
  onReorder?: (ids: string[]) => void;
  onEdit?: (id: string) => Handled;
  onRemove?: (id: string) => Handled;
  /** 停下手上的，马上送这一条。 */
  onSendNow?: (id: string) => Handled;
  /** 不打断，在下一个空隙递过去。 */
  onSteer?: (id: string) => Handled;
  onRetry?: (id: string) => Handled;
  /** 先显示几条，默认 3。 */
  limit?: number;
  className?: string;
}

const movable = (item: QueuedPrompt) => item.state === "waiting" || item.state === "held" || item.state === "failed";

function Row({ item, at, count, acts, reorder, lifted, onGrip, onGripKey }: {
  item: QueuedPrompt; at: number; count: number; acts: PromptQueueProps; reorder: boolean; lifted: boolean;
  onGrip: (event: PointerEvent<HTMLButtonElement>) => void; onGripKey: (event: KeyboardEvent<HTMLButtonElement>) => void;
}) {
  const words = usePromptWords();
  const more = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const now = useNow(item.due === undefined ? 0 : 30_000);
  const { id, state } = item;
  const free = movable(item);
  const entries: ToolEntry[] = [
    ...(acts.onSendNow && free ? [{ id: "now", label: words.queue.now, icon: "bolt", onSelect: () => { acts.onSendNow!(id); } } as const] : []),
    ...(acts.onSteer && free ? [{ id: "steer", label: words.queue.steer, icon: "merge", detail: words.send.how.steer[1], onSelect: () => { acts.onSteer!(id); } } as const] : []),
    ...(acts.onEdit && free ? [{ id: "edit", label: words.queue.edit, icon: "edit", onSelect: () => { acts.onEdit!(id); } } as const] : []),
    ...(acts.onRemove && state !== "sending" ? [{ type: "line", id: "line" } as const, { id: "remove", label: words.queue.remove, icon: "trash", danger: true, onSelect: () => { acts.onRemove!(id); } } as const] : []),
  ];
  const facts = [
    state === "waiting" ? item.due !== undefined ? words.queue.due(untilText(item.due, now, words)) : at === 0 && !acts.paused ? words.queue.next : "" : words.queue.states[state],
    item.to?.name, item.attachments ? words.queue.files(item.attachments) : "", state === "failed" || state === "held" ? item.problem : "",
  ].filter(Boolean);
  return (
    <li data-id={id} data-state={state} data-lifted={lifted || undefined} className="du-prompt-queued">
      {reorder ? (
        <button type="button" className="du-prompt-grip" disabled={!free} aria-label={`${words.queue.move}：${item.text.slice(0, 24)}（${at + 1}/${count}）`} title={words.queue.move} onPointerDown={onGrip} onKeyDown={onGripKey}>
          {state === "sending" || state === "steering" ? <Spinner size={13} /> : state === "failed" ? <Icon name="alert" size={14} /> : <Icon name="drag" size={14} />}
        </button>
      ) : <span className="du-prompt-grip" aria-hidden="true">{state === "sending" || state === "steering" ? <Spinner size={13} /> : <Icon name={state === "failed" ? "alert" : item.due ? "clock" : "layers"} size={14} />}</span>}
      <span className="du-prompt-queued-body"><span className="du-prompt-queued-text">{item.text}</span>{facts.length > 0 && <small>{facts.join(" · ")}</small>}</span>
      <span className="du-prompt-queued-acts">
        {state === "failed" && acts.onRetry && <IconButton size="xs" icon="refresh" label={words.retry} action={() => acts.onRetry!(id)} />}
        {acts.onEdit && free && <IconButton size="xs" icon="edit" label={words.queue.edit} action={() => acts.onEdit!(id)} />}
        {acts.onRemove && state !== "sending" && <IconButton size="xs" icon="trash" label={words.queue.remove} action={() => acts.onRemove!(id)} />}
        {entries.length > 2 && free && <IconButton ref={more} size="xs" icon="more" label={words.queue.menu} aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen(!open)} />}
      </span>
      <Layer open={open} onClose={() => setOpen(false)} anchor={more} label={words.queue.menu} width={250} align="end"><EntryMenu label={words.queue.menu} entries={entries} onClose={() => setOpen(false)} /></Layer>
    </li>
  );
}

export function PromptQueue(props: PromptQueueProps) {
  const { items, paused, onPausedChange, onReorder, limit = 3, className } = props;
  const words = usePromptWords();
  const [open, setOpen] = useState(false);
  const [drag, setDrag] = useState<{ id: string; order: string[]; pointer: number }>();
  const list = useRef<HTMLOListElement>(null);
  const refocus = useRef<string>(undefined);
  useLayoutEffect(() => {
    if (!refocus.current) return;
    list.current?.querySelector<HTMLElement>(`[data-id="${CSS.escape(refocus.current)}"] .du-prompt-grip`)?.focus();
    refocus.current = undefined;
  });
  if (items.length === 0) return null;
  const ids = items.map(item => item.id);
  const byId = new Map(items.map(item => [item.id, item]));
  // 拖的途中外面可能送走了一条，以外面的为准。
  const order = drag ? [...drag.order.filter(id => byId.has(id)), ...ids.filter(id => !drag.order.includes(id))] : ids;
  const folded = !open && items.length > limit + 1;
  const shown = folded ? order.slice(0, limit) : order;

  const finish = (next: string[]) => { if (next.some((id, i) => id !== ids[i])) onReorder?.(next); };
  const shift = (id: string, by: number) => {
    const from = ids.indexOf(id), to = from + by;
    const other = items[to];
    if (!other || !movable(other)) return;
    const next = [...ids];
    next.splice(from, 1);
    next.splice(to, 0, id);
    refocus.current = id;
    finish(next);
    announce(words.queue.moved(to + 1, ids.length));
  };
  const grip = (id: string) => (event: PointerEvent<HTMLButtonElement>) => {
    // 停用的按钮在有些浏览器里仍会收到指针事件，已经递过去的不能再排。
    if (event.button !== 0 || !movable(byId.get(id)!)) return;
    event.currentTarget.setPointerCapture(event.pointerId);
    setDrag({ id, order: ids, pointer: event.pointerId });
  };
  const follow = (event: PointerEvent) => {
    if (!drag || event.pointerId !== drag.pointer) return;
    const rows = [...list.current?.querySelectorAll<HTMLElement>("[data-id]") ?? []];
    const over = rows.find(row => { const box = row.getBoundingClientRect(); return event.clientY >= box.top && event.clientY < box.bottom; });
    const target = over?.dataset.id;
    if (!target || target === drag.id || !movable(byId.get(target)!)) return;
    const next = order.filter(id => id !== drag.id);
    next.splice(order.indexOf(target), 0, drag.id);
    setDrag({ ...drag, order: next });
  };
  const drop = (keep: boolean) => { if (!drag) return; if (keep) finish(order); setDrag(undefined); };
  return (
    <section className={cx("du-prompt-queue", className)} aria-label={words.queue.title(items.length)} data-paused={paused || undefined}>
      <header>
        <span>{words.queue.title(items.length)}{paused && <small>{words.queue.paused}</small>}</span>
        {onPausedChange && <TextButton tone="neutral" icon={paused ? "play" : "pause"} onClick={() => onPausedChange(!paused)} className="du-prompt-link">{paused ? words.queue.resume : words.queue.pause}</TextButton>}
      </header>
      <ol ref={list} onPointerMove={follow} onPointerUp={() => drop(true)} onPointerCancel={() => drop(false)}
        onKeyDown={event => { if (event.key === "Escape" && drag) { event.preventDefault(); event.stopPropagation(); drop(false); } }}>
        {shown.map((id, at) => (
          <Row key={id} item={byId.get(id)!} at={at} count={items.length} acts={props} reorder={!!onReorder && items.length > 1} lifted={drag?.id === id} onGrip={grip(id)}
            onGripKey={event => { if (event.altKey && (event.key === "ArrowUp" || event.key === "ArrowDown")) { event.preventDefault(); shift(id, event.key === "ArrowUp" ? -1 : 1); } }} />
        ))}
      </ol>
      {(folded || (open && items.length > limit + 1)) && (
        <TextButton tone="neutral" trailing={folded ? "chevronDown" : "chevronUp"} onClick={() => setOpen(!open)} className="du-prompt-link du-prompt-queue-more">{folded ? words.queue.more(items.length - limit) : words.collapse}</TextButton>
      )}
    </section>
  );
}
