import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useId, useMemo, useRef, useState, type FocusEvent, type KeyboardEvent, type ReactNode } from "react";
import {
  announce, Button, cx, Icon, IconButton, InlineMessage, isComposing, isTyping, Menu, ProgressBar, renderIcon, Timestamp, useActing, useLatest, useNow, useRoving,
  type IconName, type MenuEntry, type Tone,
} from "../base.ts";
import { pileNotices, type NoticePile } from "../core/notices.ts";
import type { DesktopNotice, Handled } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import { QuickReply } from "./QuickReply.tsx";
import "./notice.css";

const looks: Record<DesktopNotice["kind"], { icon: IconName; tone: Tone }> = {
  "needs-you": { icon: "chat", tone: "warning" }, failed: { icon: "alert", tone: "danger" }, done: { icon: "success", tone: "success" }, limit: { icon: "bolt", tone: "warning" },
  handoff: { icon: "share", tone: "info" }, schedule: { icon: "clock", tone: "neutral" }, note: { icon: "info", tone: "neutral" },
};

export interface NoticeActs {
  /** 去看这件事，通常回到那个会话。 */
  onOpen?: (notice: DesktopNotice) => void;
  /** 按了通知上的按钮。 */
  onAction?: (notice: DesktopNotice, act: string) => Handled;
  /** 回了一句。没有送到就抛错，写的字会留着。 */
  onReply?: (notice: DesktopNotice, text: string) => Handled;
  /** 收起。只是不再浮在桌面上，通知中心里仍然有。 */
  onDismiss?: (notices: readonly string[]) => Handled;
  /** 可以推迟到什么时候。不给就没有推迟。 */
  snoozes?: readonly { id: string; label: string }[];
  onSnooze?: (notice: DesktopNotice, snooze: string) => Handled;
  /** 换掉回复用的输入，例如放完整的输入栏。 */
  renderReply?: (notice: DesktopNotice, close: () => void) => ReactNode;
}

export interface NoticeCardProps extends NoticeActs, RootProps<HTMLElement> {
  notice: DesktopNotice;
  /** 卡片最下面多出来的内容。 */
  children?: ReactNode;
}

/** 一条桌面通知。焦点在卡片上时回车打开，R 回复，Delete 收起。 */
export function NoticeCard({ notice, onOpen, onAction, onReply, onDismiss, snoozes = [], onSnooze, renderReply, className, children, style, ref }: NoticeCardProps) {
  const words = useCompanionWords();
  const id = useId();
  const card = useRef<HTMLElement>(null);
  const outer = useMergedRef(card, ref);
  const acting = useActing(words.failed);
  const [replying, setReplying] = useState(false);
  const [replied, setReplied] = useState(false);
  // 写了一半收起来，再打开时还在。
  const [draft, setDraft] = useState("");
  const now = useNow(60_000);
  const { kind, title, text, at, from, source, actions, reply, icon, progress } = notice;
  const look = looks[kind];
  const canReply = reply !== undefined && (onReply !== undefined || renderReply !== undefined);
  const close = () => { setReplying(false); card.current?.focus(); };
  const dismiss = onDismiss && (() => { void acting.run("dismiss", () => onDismiss([notice.id])); });
  const later: MenuEntry[] = onSnooze ? snoozes.map((one) => ({ id: one.id, label: one.label, onSelect: () => { void acting.run("snooze", () => onSnooze(notice, one.id)); } })) : [];
  const keys = (event: KeyboardEvent<HTMLElement>) => {
    if (event.defaultPrevented || isComposing(event) || event.ctrlKey || event.metaKey || event.altKey || isTyping(event.target)) return;
    if (!event.currentTarget.contains(event.target as Node)) return;
    if (event.key === "Enter" && event.target === event.currentTarget && onOpen) onOpen(notice);
    else if (event.key.toLowerCase() === "r" && canReply) setReplying(true);
    else if (event.key === "Delete" && dismiss) dismiss();
    else return;
    event.preventDefault();
  };
  const face = (
    <>
      <b id={`${id}-title`}>{title}</b>
      {text && <span className="du-companion-notice-text">{text}</span>}
    </>
  );
  return (
    <article style={style} ref={outer} tabIndex={0} data-notice={notice.id} data-kind={kind} aria-labelledby={`${id}-title`} aria-describedby={`${id}-from`} className={cx("du-companion-notice", className)} onKeyDown={keys}>
      <header>
        <span className={cx("du-companion-notice-mark", `du-foundation-status-${look.tone}`)}>{icon ? renderIcon(icon, "md") : <Icon name={look.icon} size="md" />}</span>
        <span id={`${id}-from`} className="du-companion-notice-from">{[words.notice.kinds[kind], source?.name, from?.name].filter(Boolean).join(" · ")} · <Timestamp at={at} hint={false} /></span>
        <span className="du-companion-notice-tools">
          {later.length > 0 && <Menu label={words.notice.snooze} align="end" entries={later} trigger={<IconButton size="xs" icon="clock" label={words.notice.snooze} />} />}
          {dismiss && <IconButton size="xs" icon="close" label={words.notice.dismiss} onClick={dismiss} />}
        </span>
      </header>
      {onOpen ? <button type="button" className="du-companion-notice-body" onClick={() => onOpen(notice)}>{face}</button> : <div className="du-companion-notice-body">{face}</div>}
      {progress !== undefined && <ProgressBar value={progress * 100} label={title} size="sm" />}
      {!replying && ((actions?.length && onAction) || canReply) && (
        <div className="du-companion-notice-acts">
          {onAction && actions?.map((act) => (
            <Button key={act.id} size="sm" variant={act.primary ? "solid" : "outline"} tone={act.danger ? "danger" : undefined} busy={acting.busy === act.id} onClick={() => { void acting.run(act.id, () => onAction(notice, act.id)); }}>{act.label}</Button>
          ))}
          {canReply && <Button size="sm" variant="ghost" icon="reply" onClick={() => { setReplied(false); setReplying(true); }}>{words.notice.reply}</Button>}
          {replied && <InlineMessage tone="success">{words.notice.sent}</InlineMessage>}
        </div>
      )}
      {replying && (renderReply ? renderReply(notice, close) : (
        <QuickReply autoFocus value={draft} onChange={setDraft} label={words.notice.replyTo(title)} placeholder={reply?.placeholder} suggestions={reply?.suggestions} onCancel={close}
          onSend={(said) => {
            const done = () => { setReplied(true); setDraft(""); close(); };
            const answer = onReply?.(notice, said);
            // 等到真的送到了再收起输入，失败时留在原处。
            if (answer instanceof Promise) return answer.then(done);
            done();
            return undefined;
          }} />
      ))}
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
      {children}
    </article>
  );
}

export interface NoticeStackProps extends NoticeActs, RootProps<HTMLElement> {
  notices: readonly DesktopNotice[];
  /** 最多露几叠，其余收成一行。默认 4。 */
  max?: number;
  /** 去通知中心看全部。不给就在原地展开。 */
  onAll?: () => void;
  /** 指针或焦点在里面。为真时宿主先别让它们自己消失。 */
  onHoldChange?: (held: boolean) => void;
  /** 新来的念出来，默认开。首次出现时不念。 */
  speak?: boolean;
}

/** 桌面角落的一摞通知。同一处来的叠在一起，等人决定的在最前。何时消失由宿主决定。 */
export function NoticeStack({ notices, max = 4, onAll, onHoldChange, speak = true, className, style, ref, ...acts }: NoticeStackProps) {
  const words = useCompanionWords();
  const hint = useId();
  const now = useNow(30_000);
  const piles = useMemo(() => pileNotices(notices, now), [notices, now]);
  const [open, setOpen] = useState<ReadonlySet<string>>(new Set());
  const [whole, setWhole] = useState(false);
  const move = useRoving({ selector: "[data-notice]", orientation: "vertical", loop: false });
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);

  // 指针和焦点各算各的，有一个在就算停留。
  const inside = useRef({ pointer: false, focus: false });
  const held = useRef(false);
  const tell = useLatest(onHoldChange);
  const hold = (part: "pointer" | "focus", on: boolean) => {
    inside.current[part] = on;
    const next = inside.current.pointer || inside.current.focus;
    if (next === held.current) return;
    held.current = next;
    tell(next);
  };
  const empty = piles.length === 0;
  // 最后一条在指针下面消失时，不会再有离开的事件。
  useEffect(() => { if (empty) { inside.current = { pointer: false, focus: false }; if (held.current) { held.current = false; tell(false); } } }, [empty, tell]);

  const known = useRef<Set<string>>(undefined);
  useEffect(() => {
    const seen = known.current;
    const fresh = seen && piles.flatMap((pile) => pile.notices).filter((notice) => !seen.has(notice.id));
    known.current = new Set(piles.flatMap((pile) => pile.notices.map((notice) => notice.id)));
    if (speak && fresh?.length) announce(fresh.map((notice) => words.notice.arrived(notice.title)).join("。"));
  }, [piles, speak, words]);

  if (empty) return null;
  const shown = whole ? piles : piles.slice(0, max);
  const rest = piles.length - shown.length;
  const fold = (pile: string, on: boolean) => setOpen((old) => { const next = new Set(old); if (on) next.add(pile); else next.delete(pile); return next; });
  const dismiss = acts.onDismiss && ((ids: readonly string[]) => {
    // 卡片消失之前，先把里面的焦点交给旁边那条。
    const cards = [...root.current?.querySelectorAll<HTMLElement>("[data-notice]") ?? []];
    const going = new Set(ids);
    const at = cards.findIndex((card) => card.contains(document.activeElement) && going.has(card.dataset.notice!));
    const staying = (card: HTMLElement) => !going.has(card.dataset.notice!);
    if (at >= 0) (cards.slice(at + 1).find(staying) ?? cards.slice(0, at).findLast(staying))?.focus();
    return acts.onDismiss?.(ids);
  });
  return (
    <section style={style} ref={outer} aria-label={words.notice.list} aria-describedby={hint} className={cx("du-companion-notices", className)} onKeyDown={(event) => { if (!isTyping(event.target)) move(event); }}
      onPointerEnter={() => hold("pointer", true)} onPointerLeave={() => hold("pointer", false)}
      onFocus={() => hold("focus", true)} onBlur={(event: FocusEvent<HTMLElement>) => { if (!event.currentTarget.contains(event.relatedTarget)) hold("focus", false); }}>
      <span id={hint} hidden>{words.notice.keys}</span>
      {shown.map((pile) => <Pile key={pile.id} pile={pile} open={open.has(pile.id)} onOpenChange={(on) => fold(pile.id, on)} actions={{ ...acts, onDismiss: dismiss }} />)}
      {rest > 0 && <Button size="sm" variant="soft" className="du-companion-notices-rest" onClick={() => { if (onAll) onAll(); else setWhole(true); }}>{words.notice.rest(rest)} · {words.notice.all}</Button>}
    </section>
  );
}

function Pile({ pile, open, onOpenChange, actions }: { pile: NoticePile; open: boolean; onOpenChange: (open: boolean) => void; actions: NoticeActs }) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const [top] = pile.notices;
  const behind = pile.notices.length - 1;
  const { onDismiss } = actions;
  if (!top) return null;
  if (behind === 0) return <NoticeCard notice={top} {...actions} />;
  const toggle = <Button size="xs" variant="ghost" aria-expanded={open} icon={open ? "chevronUp" : "chevronDown"} onClick={() => onOpenChange(!open)}>{open ? words.notice.fold : words.notice.more(behind)}</Button>;
  if (!open) {
    return (
      <div className="du-companion-pile" data-deep={Math.min(behind, 2)}>
        <NoticeCard notice={top} {...actions}><div className="du-companion-pile-more">{toggle}</div></NoticeCard>
      </div>
    );
  }
  return (
    <div role="group" aria-label={pile.name} className="du-companion-pile" data-open="">
      <div className="du-companion-pile-head">
        <b>{pile.name}</b>{toggle}
        {onDismiss && <Button size="xs" variant="ghost" busy={acting.busy !== undefined} onClick={() => { void acting.run("all", () => onDismiss(pile.notices.map((notice) => notice.id))); }}>{words.notice.dismissAll}</Button>}
      </div>
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
      {pile.notices.map((notice) => <NoticeCard key={notice.id} notice={notice} {...actions} />)}
    </div>
  );
}
