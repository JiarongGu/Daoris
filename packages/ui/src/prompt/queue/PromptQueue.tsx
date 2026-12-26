/*
  排在后面的话。能拖着换次序、拿回来改、现在就送、中途递过去。
  哪一条到了哪一步都由应用说，这里不自己往前推。
*/
import { useReorder } from "../../foundation/reorder.ts";
import { Grip } from "../../foundation/Grip.tsx";
import { useRef, useState, type ComponentPropsWithRef } from "react";
import { IconButton, TextButton } from "../../foundation/Button.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { cx, moveItem, type RootProps } from "../../foundation/utils.ts";
import { untilText } from "../core/format.ts";
import { Layer } from "../core/Layer.tsx";
import { EntryMenu } from "../parts/EntryMenu.tsx";
import type { Handled, QueuedPrompt, ToolEntry } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/queue.css";

export interface PromptQueueProps extends RootProps<HTMLElement> {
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
}

const movable = (item: QueuedPrompt) => item.state === "waiting" || item.state === "held" || item.state === "failed";

function Row({ item, at, actions, handle, ...rest }: { item: QueuedPrompt; at: number; actions: PromptQueueProps; handle: ComponentPropsWithRef<"button"> | undefined } & ComponentPropsWithRef<"li">) {
  const words = usePromptWords();
  const more = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const now = useNow(item.due === undefined ? 0 : 30_000);
  const { id, state } = item;
  const free = movable(item);
  const entries: ToolEntry[] = [
    ...(actions.onSendNow && free ? [{ id: "now", label: words.queue.now, icon: "bolt", onSelect: () => { actions.onSendNow!(id); } } as const] : []),
    ...(actions.onSteer && free ? [{ id: "steer", label: words.queue.steer, icon: "merge", description: words.send.how.steer[1], onSelect: () => { actions.onSteer!(id); } } as const] : []),
    ...(actions.onEdit && free ? [{ id: "edit", label: words.queue.edit, icon: "edit", onSelect: () => { actions.onEdit!(id); } } as const] : []),
    ...(actions.onRemove && state !== "sending" ? [{ type: "line", id: "line" } as const, { id: "remove", label: words.queue.remove, icon: "trash", danger: true, onSelect: () => { actions.onRemove!(id); } } as const] : []),
  ];
  const facts = [
    state === "waiting" ? item.due !== undefined ? words.queue.due(untilText(item.due, now, words)) : at === 0 && !actions.paused ? words.queue.next : "" : words.queue.states[state],
    item.to?.name, item.attachments ? words.queue.files(item.attachments) : "", state === "failed" || state === "held" ? item.error : "",
  ].filter(Boolean);
  return (
    <li {...rest} data-id={id} data-state={state} className="du-prompt-queued">
      {handle ? <Grip {...handle}>{state === "sending" || state === "steering" ? <Spinner size="sm" /> : state === "failed" ? <Icon name="alert" size="sm" /> : undefined}</Grip>
        : <span className="du-foundation-grip" aria-hidden="true">{state === "sending" || state === "steering" ? <Spinner size="sm" /> : <Icon name={state === "failed" ? "alert" : item.due ? "clock" : "layers"} size="sm" />}</span>}
      <span className="du-prompt-queued-body"><span className="du-prompt-queued-text">{item.text}</span>{facts.length > 0 && <small>{facts.join(" · ")}</small>}</span>
      <span className="du-prompt-queued-acts">
        {state === "failed" && actions.onRetry && <IconButton size="xs" icon="refresh" label={words.retry} action={() => actions.onRetry!(id)} />}
        {actions.onEdit && free && <IconButton size="xs" icon="edit" label={words.queue.edit} action={() => actions.onEdit!(id)} />}
        {actions.onRemove && state !== "sending" && <IconButton size="xs" icon="trash" label={words.queue.remove} action={() => actions.onRemove!(id)} />}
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
  const folded = !open && items.length > limit + 1, shown = folded ? items.slice(0, limit) : items;
  // 已经递过去的不能再排，也越不过去。
  const order = useReorder<HTMLOListElement>({ keys: shown.map(({ id }) => id), name: at => shown[at]!.text.slice(0, 24), movable: at => movable(shown[at]!), onMove: (from, to) => onReorder?.(moveItem(items.map(item => item.id), from, to)) });
  if (items.length === 0) return null;
  return (
    <section style={props.style} ref={props.ref} className={cx("du-prompt-queue", className)} aria-label={words.queue.title(items.length)} data-paused={paused || undefined}>
      <header>
        <span>{words.queue.title(items.length)}{paused && <small>{words.queue.paused}</small>}</span>
        {onPausedChange && <TextButton tone="neutral" icon={paused ? "play" : "pause"} onClick={() => onPausedChange(!paused)} className="du-prompt-link">{paused ? words.queue.resume : words.queue.pause}</TextButton>}
      </header>
      <ol {...order.box}>
        {shown.map((item, at) => <Row key={item.id} {...order.item(at)} item={item} at={at} actions={props} handle={onReorder && items.length > 1 ? order.handle(at) : undefined} />)}
      </ol>
      {(folded || (open && items.length > limit + 1)) && (
        <TextButton tone="neutral" end={folded ? "chevronDown" : "chevronUp"} onClick={() => setOpen(!open)} className="du-prompt-link du-prompt-queue-more">{folded ? words.queue.more(items.length - limit) : words.collapse}</TextButton>
      )}
    </section>
  );
}
