/*
  几件事一起等着人的时候排在这里。展开的一件是整张卡片，就地答复；其余各占一行，说清是谁、为什么、等了多久。
  答完的由应用从 items 里拿掉，展开的位置轮到它后面的一件，键盘也跟过去。新来的只多出一行，不抢走正在答的那一件。
*/
import { useLayoutEffect, useRef, type KeyboardEvent, type ReactNode } from "react";
import { ParticipantMark } from "../../conversation/parts/Person.tsx";
import { useControlled, useNow, useMergedRef } from "../../foundation/hooks.ts";
import { Counter } from "../../foundation/Status.tsx";
import { isComposing, type RootProps, cx } from "../../foundation/utils.ts";
import { agoText, clockText, timeOf } from "../core/format.ts";
import type { Moment, Participant } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/request-list.css";

export interface RequestItem {
  id: string;
  from: Participant;
  /** 是谁、在等什么，一句话说完。 */
  title: string;
  /** 属于哪件事。 */
  about?: string | undefined;
  /** 内容的开头：问题、要运行的命令、核对的意见。 */
  preview?: string | undefined;
  since?: Moment | undefined;
  /** 到这时还没答复就失效。 */
  deadline?: Moment | undefined;
  /** 答复到了哪一步：草稿、正在发送、未确认。 */
  status?: string | undefined;
  /** 答复要写字。展开时光标直接进输入框。 */
  writes?: boolean | undefined;
}

export interface RequestListProps extends RootProps<HTMLElement> {
  items: readonly RequestItem[];
  title?: string;
  openId?: string;
  onOpenChange?: (id: string | undefined) => void;
  /** 最后一件也办完了，而键盘原本在这里：由应用给它一个去处。 */
  onEmpty?: () => void;
  /** 展开的那一件。用 PermissionRequest、QuestionRequest 或 RequestCard 画。 */
  children: (item: RequestItem) => ReactNode;
}

/** 该展开哪一件：正在看的还在就不动；它办完了，轮到原来排在它后面的，后面没有就往前。 */
export function nextRequest(ids: readonly string[], open: string | undefined, before: readonly string[]): string | undefined {
  if (open !== undefined && ids.includes(open)) return open;
  const at = open === undefined ? -1 : before.indexOf(open);
  return before.slice(at + 1).find(id => ids.includes(id)) ?? before.slice(0, Math.max(at, 0)).findLast(id => ids.includes(id)) ?? ids[0];
}

export function RequestList({ items, title, openId, onOpenChange, onEmpty, children, className, style, ref }: RequestListProps) {
  const words = usePromptWords();
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const ids = items.map(item => item.id);
  const [open, setOpen] = useControlled<string | undefined>(openId, ids[0], onOpenChange);
  const before = useRef<readonly string[]>(ids);
  const shown = nextRequest(ids, open, before.current);
  // 键盘是不是在这里，以及有没有人刚点开一件。
  const inside = useRef(false);
  const called = useRef(false);
  const now = useNow(items.some(item => item.deadline !== undefined) ? 1000 : 30_000);

  useLayoutEffect(() => {
    before.current = ids;
    if (shown !== open) setOpen(shown);
    // 办完的那件带着焦点一起消失，焦点会掉到页面上。人自己移到别处的不去抢。
    const lost = inside.current && (document.activeElement === null || document.activeElement === document.body);
    if (!called.current && !lost) return;
    called.current = false;
    if (shown === undefined) { inside.current = false; onEmpty?.(); return; }
    const card = root.current?.querySelector<HTMLElement>("[data-open] [data-request]");
    const field = items.find(item => item.id === shown)?.writes ? card?.querySelector<HTMLElement>('[role="textbox"], textarea') : undefined;
    (field ?? card)?.focus();
  }, [shown, ids.join("\n")]);

  if (!items.length) return null;
  const go = (id: string) => { called.current = true; setOpen(id); };
  const keyed = (event: KeyboardEvent<HTMLElement>) => {
    const by = event.altKey && !event.ctrlKey && !event.metaKey && !isComposing(event) ? event.key === "ArrowDown" ? 1 : event.key === "ArrowUp" ? -1 : 0 : 0;
    if (!by || ids.length < 2) return;
    event.preventDefault();
    go(ids[(ids.indexOf(shown!) + by + ids.length) % ids.length]!);
  };
  const line = (item: RequestItem) => {
    const left = item.deadline === undefined ? 0 : timeOf(item.deadline) - now;
    return (
      <button type="button" className="du-prompt-requests-line" onClick={() => go(item.id)}>
        <ParticipantMark who={item.from} size="sm" />
        <span className="du-prompt-requests-words">
          <span><b>{item.title}</b>{item.status && <em>{item.status}</em>}</span>
          {(item.about || item.preview) && <small>{[item.about, item.preview].filter(Boolean).join(" · ")}</small>}
        </span>
        {left > 0 ? <time data-soon="">{words.request.expires(clockText(left, words))}</time> : item.since !== undefined && <time>{agoText(item.since, now, words)}</time>}
      </button>
    );
  };
  return (
    <section style={style} ref={outer} className={cx("du-prompt-requests", className)} aria-label={title ?? words.request.list} onKeyDown={keyed}
      onFocus={() => { inside.current = true; }} onBlur={event => { if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) inside.current = false; }}>
      <header><h2>{title ?? words.request.list}</h2><Counter value={items.length} tone="accent" />{items.length > 1 && <small>{words.request.turn}</small>}</header>
      <ol>{items.map(item => <li key={item.id} data-id={item.id} data-open={item.id === shown || undefined}>{item.id === shown ? children(item) : line(item)}</li>)}</ol>
    </section>
  );
}
