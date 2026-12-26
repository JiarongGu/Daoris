// The flow of a conversation. It follows what is written while the reader is at the foot, and keeps the line being read still everywhere else.
import { Empty, ErrorState } from "../foundation/Empty.tsx";
import { cx, type RootProps } from "../foundation/utils.ts";
import type { MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { memo, useCallback, useEffect, useImperativeHandle, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type KeyboardEvent, type MouseEvent, type ReactNode, type Ref, type RefObject } from "react";
import { previewText } from "@daoris/documents";
import { type IconName, Icon } from "../foundation/Icon.tsx";
import { Spinner } from "../foundation/Spinner.tsx";
import { InlineFilesContext, type InlineFiles } from "./MessageProse";
import { Button } from "../foundation/Button.tsx";
import { dayLabel, moment, useNow } from "./core/clock";
import { useFloat } from "../foundation/float.ts";
import { matchOf, placeOnly, soughtOf } from "./core/find";
import { calm, nearEnd, reaching, rowOf, topOf, useFollow } from "./core/follow";
import { stride, useCopy, useLatest, useSize, useStable } from "./core/hooks";
import { useLanding } from "./core/landing";
import type { ReadingPlace } from "./core/memory";
import { createSeeking, EntryContext, FrameContext, Part, SeekingContext, type FlowFrame, type Folds } from "./core/Seek";
import { asks, byPerson, goesBack, layOut, putAway, repliedIn, spoken, waitsFor, type FlowRow, type Trail } from "./core/story";
import { listOf } from "./core/text";
import { StepLine, TurnSummary } from "./Activity";
import { HandoffCard, handoffWords } from "./Handoff";
import { AnswerFoot, Message, SpeakerHead } from "./Message";
import { PermissionCard } from "./PermissionCard";
import { useConversationSettings, useWords } from "./ConversationProvider";
import { QuestionCard } from "./QuestionCard";
import { AskedBar, askedRoom, LateLine, LaterPress, TrailLine, useMatters, Ways, type AskedHandle, type Matter } from "./Reading";
import { useReadingWords } from "./reading-words";
import { Reasoning } from "./Reasoning";
import { CompareAnswers, ExchangeCard, ReviewCard } from "./Team";
import { ToolGroup } from "./ToolCard";
import type { ConversationEntry, ConversationHandlers, ConversationPlace, ConversationSize, Handled, MessageData, Quote } from "./types";
import "./base.css";
import "./flow.css";

export interface PlaceOptions {
  /** 到了以后标出来。默认标。 */
  mark?: boolean;
  /** 焦点也移过去。 */
  focus?: boolean;
  /** 一处一处看过去时用：为它展开的折叠，在去下一处时收回，标记由带路的一方自己画。 */
  passing?: boolean;
  /** 那几个字不在会话流里显示时，例如写在附件里，直接交给 `onOpenPlace` 打开。默认打开，`passing` 时不打开。 */
  open?: boolean;
  /** 停稳以后告诉你。`drawn` 为假，表示停在了装着它的那一部分，字本身不在会话流里。 */
  onArrive?: (drawn: boolean) => void;
}

export interface ConversationFlowHandle {
  /** 回到最新一条，并继续跟随。 */
  toLatest: (smooth?: boolean) => void;
  /** 滚到某一条并亮一下，消息编号也可以。它收在过程里时先展开。没有载入时返回 false。 */
  toEntry: (id: string, options?: { mark?: boolean; focus?: boolean }) => boolean;
  /** 停在一段问答的开头：一问，或者后来又接着它的那一段。收着的过程不展开。没有载入时返回 false。 */
  toExchange: (id: string) => boolean;
  /** 停在一条内容里的某几个字上。收着它的过程、工具、卡片和长文字会先展开，里面自己滚动的也滚到那一行。没有载入时返回 false。 */
  toPlace: (place: ConversationPlace, options?: PlaceOptions) => boolean;
  /** 直接停在上次读到的那一行，并守住它，直到人自己滚动。那一条没有载入时返回 false。 */
  resume: (place: ReadingPlace) => boolean;
  /** 让会话流里的某一处可见。收着它的折叠会先展开。`start` 让它停在顶端，例如去一节的开头。 */
  reveal: (target: Element | Range, options?: { start?: boolean }) => void;
  /** 焦点移到正在读的那一条，不滚动。停在最新处时是最新一条。 */
  focus: () => void;
  /** 滚动的那个元素。 */
  room: () => HTMLElement | null;
}

export interface ConversationFlowProps extends ConversationHandlers {
  /** 按发生的顺序排列。没变的条目请保持同一个对象，这样不会重画。 */
  entries: ConversationEntry[];
  loading?: boolean;
  /** 没载入成的原因。说不出原因就给空字符串。 */
  error?: string;
  /** 载入失败时的重试。某一条的重试是 onRetry。 */
  onReload?: () => Handled;
  /** 第一条之前还有没有更早的内容。 */
  earlier?: "none" | "more" | "loading" | "failed";
  /** 滚到顶部附近时请求更早的内容。 */
  onLoadEarlier?: () => void;
  /** 第一条没看过的内容。打开时停在这里。 */
  unreadFrom?: string;
  /** `words` 只看说过的话、等人决定的事和出错的地方。 */
  view?: "full" | "words";
  /** 几位智能体同时在场。人每说一次话，接着回答的都重新写名字，因为上一位未必就是这一位。 */
  together?: boolean;
  /** 一条内容都没有时显示什么。 */
  empty?: ReactNode;
  /** 一轮结束后，回答之前的思考和工具收成一行，点开还在原处。`open` 总是摊开。默认 `folded`。 */
  trails?: "folded" | "open";
  /** 人展开和收起过什么，直接记在这一份里。换走再回来时给同一份，就还是离开时的样子。`useReadingPlace` 返回的就是它。 */
  folds?: Folds;
  /** 往下读长回答时，它对应的提问停在顶上，点它回去。默认开。 */
  keepQuestion?: boolean;
  /** 人刚发出的话停在哪里。`top` 停在顶端，回答在它下面展开，字写进来时眼前不动；`foot` 总跟着最末一行。默认 `top`。 */
  sentTo?: "top" | "foot";
  /** 给读屏软件的名字。 */
  label?: string;
  size?: ConversationSize;
  /** 自己画正文，代替内置的 Markdown。 */
  content?: (message: MessageData) => ReactNode;
  /** 把回复和表格里提到的文件名接到本次会话的产出。 */
  inlineFiles?: InlineFiles;
  /** 每条消息的三个点里另外的选项。 */
  menu?: (message: MessageData) => MenuEntryList;
  /** 人到达底部或离开底部时通知。 */
  onFollowingChange?: (following: boolean) => void;
  /** 打开会话流里不显示的文字，例如附件和交付的内容，并停在那一处。附件不写它时用 `onOpenAttachment`。 */
  onOpenPlace?: (place: ConversationPlace) => void;
  /** 放在会话流上的内容：`ConversationFind` 占最上面一条，提问目录浮在旁边。 */
  children?: ReactNode;
  ref?: Ref<ConversationFlowHandle>;
}

interface EntryProps extends Pick<FlowRow, "entry" | "head" | "joined" | "ends" | "ended" | "again" | "files" | "going" | "reply" | "later"> { latest: boolean; /** What the stretch further down says that answers the same question on. */ gist?: string; /** What a reply answers is here to go to. */ origin?: string; /** Which of the messages that are quoted are here to go to. */ sources?: string; /** A line above it has said already what was done in it. */ told?: boolean; size: ConversationSize; actions: ConversationHandlers; content?: ConversationFlowProps["content"]; menu?: ConversationFlowProps["menu"]; onOpenQuote: (message: string, quote: Quote) => void; onToStart: (message: string) => void; onNavigate: (entry: string) => void; onToExchange: (id: string) => void }

/** Every part is given by itself, so an entry that did not change is not drawn again while another is being written. */
const EntryView = memo(function EntryView({ entry, head, joined, ends, ended, again, files, going, reply, later, gist = "", origin, sources, told, latest, size, actions, content, menu, onOpenQuote, onToStart, onNavigate, onToExchange }: EntryProps): ReactNode {
  const { onPermission, onAnswer, onHandoff, onFinding, onPickAnswer, onOpenParticipant, onOpenLink, onRetry, onOpenChange, onOpenTarget } = actions, { id } = entry;
  const said = head && <SpeakerHead who={head} model={!ended || !head.role} onOpen={onOpenParticipant} />;
  switch (entry.kind) {
    case "message": return <>{said}<Message message={sourced(dated(entry), sources)} head={false} foot={!ended} latest={latest} joined={joined} size={size} content={content} menu={menu} onOpenQuote={onOpenQuote} onToOrigin={origin === undefined ? undefined : () => onNavigate(origin)} onToStart={onToStart} {...messageActs(actions)} /></>;
    case "reasoning": return <>{said}<Reasoning reasoning={entry.reasoning} size={size} onOpenLink={onOpenLink} /></>;
    case "work": return <>{said}<ToolGroup work={entry.work} bare={told} files={files} going={going} size={size} onStopCall={actions.onStopCall} onRetryCall={actions.onRetryCall} onOpenTarget={onOpenTarget} onOpenChange={onOpenChange} onOpenLink={onOpenLink} /></>;
    case "permission": return <PermissionCard permission={entry.permission} size={size} onAnswer={onPermission && (answer => onPermission(entry.permission.id, answer))} />;
    case "question": return <QuestionCard question={entry.question} size={size} onOpenLink={onOpenLink} onAnswer={onAnswer && (answer => onAnswer(entry.question.id, answer))} />;
    case "handoff": return <HandoffCard handoff={entry.handoff} actions={entry.handoff.actions} size={size} onOpenLink={onOpenLink} onOpenParticipant={onOpenParticipant} onAction={onHandoff && (act => onHandoff(entry.handoff.id, act))} onOpenItem={onOpenTarget && (item => onOpenTarget(item.id, entry.handoff.id))} onToReply={reply === undefined ? undefined : () => onNavigate(reply)} />;
    case "exchange": return <ExchangeCard exchange={entry.exchange} size={size} onOpenLink={onOpenLink} onOpenParticipant={onOpenParticipant} />;
    case "review": return <ReviewCard review={entry.review} size={size} onOpenLink={onOpenLink} onOpenParticipant={onOpenParticipant} onFinding={onFinding && ((finding, act, note) => onFinding(entry.review.id, finding, act, note))} />;
    case "compare": return <CompareAnswers compare={entry.compare} size={size} onOpenLink={onOpenLink} onSelect={onPickAnswer && (answer => onPickAnswer(entry.compare.id, answer))} />;
    case "turn": return <TurnSummary turn={entry.turn} again={again} start={ends && <AnswerFoot message={dated(ends)} menu={menu} onToStart={onToStart} {...messageActs(actions)} />} tail={later && <LaterPress gist={gist} onClick={() => onToExchange(later)} />} size={size} onOpenChange={onOpenChange} onRetry={onRetry && entry.turn.state !== "done" ? () => onRetry(entry.turn.id) : undefined} />;
    case "step": return <StepLine title={entry.title} state={entry.state} error={entry.error} facts={entry.facts} size={size} />;
    case "custom": return <>{said}<Part id="text" data-custom={id}>{entry.render()}</Part></>;
  }
});

const dated = ({ at, message }: Extract<ConversationEntry, { kind: "message" }>): MessageData => message.at === undefined && at !== undefined ? { ...message, at } : message;
/** A passage whose message is not here is read like any other, without a press that leads nowhere. */
const sourced = (message: MessageData, here = ""): MessageData => listOf(message.quote).every(quote => quote.message === undefined || here.split("\n").includes(quote.message)) ? message
  : { ...message, quote: listOf(message.quote).map(quote => here.split("\n").includes(quote.message ?? "") ? quote : { ...quote, message: undefined }) };
const messageActs = ({ onQuote, onEdit, onRetry, onBranch, onCancel, onVersion, onOpenAttachment, onOpenLink, onOpenParticipant }: ConversationHandlers) => ({ onQuote, onEdit, onRetry, onBranch, onCancel, onVersion, onOpenAttachment, onOpenLink, onOpenParticipant });

interface RowProps extends Omit<EntryProps, keyof FlowRow | "ends" | "told"> {
  row: FlowRow; at: number; count: number; /** The day that begins above it, in words. */ day?: string; trail?: Trail; shut: boolean; moves?: boolean; marked: boolean; markedLate: boolean;
  /** Given only where the row goes back to an earlier question. */
  matterOf?: (id: string) => Matter; onToggle: (trail: string) => void; onCloseTrail: (trail: string, row: Element | null) => void;
}

/** Laying out makes every row anew, also where all it says is as it was. */
const listed = (a: readonly unknown[] = [], b: readonly unknown[] = []) => a.length === b.length && a.every((one, n) => one === b[n]);
const sameTrail = (a: Trail | undefined, b: Trail | undefined) => a === b || !!a && !!b && a.id === b.id && a.past === b.past && listed(a.entries, b.entries);
const facts = Object.keys({ entry: 1, day: 1, head: 1, who: 1, unread: 1, gap: 1, joined: 1, asking: 1, ask: 1, later: 1, reply: 1, files: 1, going: 1, ends: 1, ended: 1, again: 1 } satisfies Record<Exclude<keyof FlowRow, "late" | "trail">, 1>) as (keyof FlowRow)[];
const sameRow = (a: FlowRow, b: FlowRow) => { for (const name of facts) if (a[name] !== b[name]) return false; return a.late === b.late || a.late?.id === b.late?.id && listed(a.late?.of, b.late?.of); };
const sameProps = (a: RowProps, b: RowProps) => { for (const key in a) { const name = key as keyof RowProps; if (a[name] !== b[name] && !(name === "row" ? sameRow(a.row, b.row) : name === "trail" && sameTrail(a.trail, b.trail))) return false; } return true; };

/** One line of a long conversation is not gone through again because something was written at its foot. */
const Row = memo(function Row({ row, at, count, day, trail, shut, moves, marked, markedLate, matterOf, onToggle, onCloseTrail, size, actions, onToExchange, ...rest }: RowProps) {
  const words = useWords(), reading = useReadingWords(), { entry, head } = row, starts = trail?.id === entry.id, ends = trail && trail.entries.at(-1)!.id === entry.id && trail.entries.length > 3;
  return <div className="du-conversation-flow-row" data-entry={entry.id} data-kind={entry.kind} data-gap={row.day !== undefined || row.unread ? "none" : row.gap} data-joined={byPerson(entry) ? row.joined : undefined}
    data-back={goesBack(row) || undefined} data-trail={trail ? shut ? "shut" : "open" : undefined} data-starts={starts || undefined} data-moves={moves || undefined}>
    {day !== undefined && <p className="du-conversation-flow-day"><time dateTime={new Date(row.day!).toISOString()}>{day}</time></p>}
    {row.unread && <p className="du-conversation-flow-unread"><span>{words.flow.unread}</span></p>}
    {matterOf && <LateLine of={row.late!.of} matterOf={matterOf} marked={markedLate} onNavigate={onToExchange} />}
    {starts && head && <SpeakerHead who={head} onOpen={actions.onOpenParticipant} />}
    {starts && <TrailLine trail={trail} open={!shut} size={size} onToggle={onToggle} />}
    <div className="du-conversation-flow-fold" inert={shut}>
      <article tabIndex={-1} data-anchor={entry.id} data-marked={marked || undefined} aria-posinset={at} aria-setsize={count} aria-label={entry.kind === "message" ? entry.message.given?.as ?? words.message.label(entry.message.from.name) : undefined}>
        <EntryContext value={entry.id}><EntryView {...rest} entry={entry} head={starts ? undefined : head} joined={row.joined} ends={row.ends} ended={row.ended} again={row.again} files={row.files} going={row.going} reply={row.reply} later={row.later}
          told={trail && entry.kind === "work" && trail.entries.every(other => other === entry || other.kind !== "work")} size={size} actions={actions} onToExchange={onToExchange} /></EntryContext>
        {ends && !shut && <button type="button" className="du-conversation-process-end" onClick={event => onCloseTrail(trail.id, event.currentTarget.closest("[data-entry]"))}><Icon name="chevronUp" size="sm" />{reading.foldTrail}</button>}
      </article></div></div>;
}, sameProps);

const Group = memo(function Group({ lines }: { lines: readonly RowProps[] }) {
  return <div className="du-conversation-flow-group">{lines.map(line => <Row key={line.row.entry.id} {...line} />)}</div>;
}, (a, b) => a.lines.length === b.lines.length && a.lines.every((one, n) => sameProps(one, b.lines[n]!)));
/** So many rows stand in one group, and more where the room above the next hangs on the one before it. */
const grouped = 40;
const leansOn = (above: ConversationEntry["kind"] | undefined, { kind }: ConversationEntry) => kind === "handoff" || above === "permission" || above === "question";

/** 刚选中的文字旁边出现的操作。 */
function SelectionActs({ room, nameOf, onQuote }: { room: RefObject<HTMLElement | null>; nameOf: (message: string) => string | undefined; onQuote: (quote: Quote) => void }) {
  const [held, setHeld] = useState<{ text: string; message: string; range: Range }>();
  useEffect(() => {
    const node = room.current;
    if (!node) return;
    const part = (at: Node) => (at instanceof Element ? at : at.parentElement)?.closest<HTMLElement>("[data-quotable]");
    const read = () => {
      const selection = document.getSelection(), range = selection?.rangeCount ? selection.getRangeAt(0) : undefined, text = selection?.toString().trim(), from = range && part(range.startContainer);
      // Three presses select a paragraph up to the start of whatever comes after it.
      const whole = from && node.contains(from) && (part(range.endContainer) === from || range.endOffset === 0);
      setHeld(whole && text ? { text, message: from.dataset.quotable!, range: range.cloneRange() } : undefined);
    };
    const later = () => { setTimeout(read); }, gone = () => { if (document.getSelection()?.isCollapsed) setHeld(undefined); };
    node.addEventListener("pointerup", later);
    node.addEventListener("keyup", later);
    document.addEventListener("selectionchange", gone);
    return () => {
      node.removeEventListener("pointerup", later);
      node.removeEventListener("keyup", later);
      document.removeEventListener("selectionchange", gone);
    };
  }, [room]);
  return held && <SelectionBar key={held.text} range={held.range} text={held.text} onQuote={() => {
    onQuote({ text: held.text, message: held.message, from: nameOf(held.message) });
    document.getSelection()?.removeAllRanges();
    setHeld(undefined);
  }} onClose={() => document.getSelection()?.removeAllRanges()} />;
}

function SelectionBar({ range, text, onQuote, onClose }: { range: Range; text: string; onQuote: () => void; onClose: () => void }) {
  const words = useWords(), { copy, state } = useCopy(), float = useFloat({ anchor: () => range.getBoundingClientRect(), side: "top", align: "center", gap: 8, focus: "none", stay: true, onClose });
  return <div {...float} className={cx(float.className, "du-conversation-selection")} role="toolbar" aria-label={words.message.actions} onPointerDown={event => event.preventDefault()}>
    <Button size="sm" variant="ghost" icon="quote" onClick={onQuote}>{words.message.quote}</Button><Button size="sm" variant="ghost" icon={state === "copied" ? "check" : "copy"} onClick={() => copy(text)}>{state === "copied" ? words.copied : words.copy}</Button>
  </div>;
}

export function ConversationSkeleton({ label, className, style, ref }: { label?: string } & RootProps) {
  const words = useWords();
  return <div style={style} ref={ref} className={cx("du-conversation du-conversation-skeleton", className)} role="status" aria-label={label ?? words.flow.loading}>{["far", "near", "far", "near"].map((side, n) => <div key={n} data-side={side} aria-hidden="true"><i /><i /><i /></div>)}</div>;
}

export interface ConversationEmptyProps extends RootProps { title?: string; description?: string; icon?: IconName; suggestions?: { id: string; title: string; description?: string }[]; onSuggest?: (id: string) => void; children?: ReactNode }

export function ConversationEmpty({ title, description, icon = "chat", suggestions = [], onSuggest, children, className, style, ref }: ConversationEmptyProps) {
  const words = useWords();
  return <Empty style={style} ref={ref} className={cx("du-conversation du-conversation-empty", className)} icon={icon} title={title ?? words.flow.empty} description={description ?? words.flow.emptyDetail}>
    {suggestions.length > 0 && <ul>{suggestions.map(one => <li key={one.id}><button type="button" onClick={() => onSuggest?.(one.id)}><b>{one.title}</b>{one.description && <small>{one.description}</small>}</button></li>)}</ul>}{children}</Empty>;
}

/** 状态变化时朗读一次。正在写的正文不逐字朗读。 */
function Announcer({ entries }: { entries: ConversationEntry[] }) {
  const words = useWords(), [said, setSaid] = useState(""), before = useRef<Map<string, string>>(undefined);
  useEffect(() => {
    const now = new Map<string, string>(), was = before.current;
    let news = "";
    for (const entry of entries.slice(-30)) {
      const state = entry.kind === "message" ? entry.message.state ?? "done" : entry.kind === "permission" ? entry.permission.state : entry.kind === "question" ? entry.question.state : entry.kind === "handoff" ? entry.handoff.state : undefined;
      if (!state) continue;
      now.set(entry.id, state);
      if (!was || was.get(entry.id) === state) continue;
      if (entry.kind === "message" && was.get(entry.id) === "streaming" && state === "done") news = words.flow.replied(entry.message.from.name);
      else if (entry.kind === "handoff" && state !== "offered" && state !== "working" && state !== "waiting") {
        const say = handoffWords(words, entry.handoff);
        news = words.list([say.way, entry.handoff.title, say.states[entry.handoff.state]]);
      }
      else if (state === "waiting" && (entry.kind === "permission" || entry.kind === "question")) news = words.flow.asks(entry.kind === "permission" ? entry.permission.from.name : entry.question.from.name);
    }
    before.current = now;
    if (news) setSaid(news);
  }, [entries, words]);
  return <p className="du-foundation-hidden" role="status">{said}</p>;
}

const many = 120;
/** The things in the flow the arrows stop at. What is folded away is not one of them. */
const stops = (list: HTMLElement | null) => [...list?.querySelectorAll<HTMLElement>("[data-anchor]") ?? []].filter(node => !node.closest("[inert]"));

interface Opened { open: boolean; /** Opened or closed by a press, so it may be seen moving. Taken there by a jump it is simply open. */ moves: boolean; /** Closed again although something in it was gone to. */ refused?: readonly string[] }

/** A trail is open by a press, or for the places in it that were gone to. */
const openIn = (all: ReadonlyMap<string, Opened>, id: string, keys: readonly string[] | undefined) => { const way = all.get(id); return !!way?.open || !!keys?.some(key => !way?.refused?.includes(key)); };
const always = () => true;
const ofTrail = "trail/";
/** Where a stretch that goes back to an earlier question begins. It stands over the trail, so nothing has to open for it. */
const ofLate = "late";

export function ConversationFlow({ entries: given, loading, error, onReload, earlier = "none", onLoadEarlier, unreadFrom, view = "full", together, empty, trails = "folded", folds: kept, keepQuestion = true, sentTo = "top", label, size, content, inlineFiles, menu, onFollowingChange, onOpenPlace, children, ref, ...handlers }: ConversationFlowProps) {
  const status = error !== undefined ? "failed" : loading ? "loading" : "ready";
  const words = useWords(), { locale } = useConversationSettings(), scale = useSize(size), now = useNow(true, "minute"), acts = useStable<ConversationHandlers>(handlers);
  const room = useRef<HTMLDivElement>(null), inner = useRef<HTMLDivElement>(null), list = useRef<HTMLDivElement>(null), tail = useRef<HTMLDivElement>(null), asked = useRef<AskedHandle>(null), sent = useRef<string>(undefined);
  const entries = useMemo(() => view === "words" ? given.filter(spoken) : given, [given, view]), rows = useMemo(() => layOut(entries, unreadFrom, given, together), [entries, unreadFrom, given, together]), matterOf = useMatters(rows);
  const last = entries.at(-1), lastId = last?.id, ready = status === "ready" && entries.length > 0, latest = entries.findLast(entry => entry.kind === "message")?.id, waiting = useMemo(() => waitsFor(entries), [entries]);
  const current = useLatest({ entries, rows, unreadFrom, onEarlier: onLoadEarlier, earlier, onFollowingChange, keepQuestion, onOpenPlace, onOpenAttachment: handlers.onOpenAttachment });

  const entryOf = useCallback((id: string) => current.current.entries.find(entry => entry.id === id || entry.kind === "message" && entry.message.id === id), [current]);
  const find = useCallback((id: string) => { const entry = entryOf(id); return entry && rowOf(list.current, entry.id, current.current.entries.indexOf(entry)); }, [entryOf, current]);
  // Below a question just sent stands enough room for it to be at the top. The answer fills that room, so nothing scrolls until it is full.
  const makeRoom = useCallback(() => {
    const view = room.current, pad = tail.current, rowsIn = list.current;
    if (!view || !pad) return;
    const row = sent.current !== undefined && rowsIn ? find(sent.current) : undefined;
    let need = 0;
    if (row && rowsIn) {
      const box = row.getBoundingClientRect(), below = rowsIn.getBoundingClientRect().bottom - box.bottom;
      // Of a very long question the end stays in sight, and most of the view is left to the answer.
      need = Math.max(0, view.clientHeight - parseFloat(getComputedStyle(inner.current!).paddingBottom) - below - Math.min(box.height, view.clientHeight * .4));
    }
    const height = `${Math.round(need)}px`;
    if (pad.style.height !== height) pad.style.height = height;
  }, [find]);
  const follow = useFollow(room, inner, list, makeRoom), { following, settle, toLatest: down, hold, pin, go } = follow;
  const [seeking] = useState(() => createSeeking(kept)), held = useSyncExternalStore(seeking.subscribe, seeking.held, seeking.held), { land, stop, rest, back, forget } = useLanding(room, find, follow, () => current.current.keepQuestion ? askedRoom : 24, seeking);
  const [marked, setMarked] = useState<string>(), [seen, setSeen] = useState(lastId), active = useRef<string>(undefined);
  if (following && seen !== lastId) setSeen(lastId);
  const unseen = following ? 0 : entries.length - 1 - entries.findLastIndex(entry => entry.id === seen);

  // What was seen in the open is not folded under the reader's eyes. That waits until the conversation has gone on and all of it has left the view.
  const [watched, setWatched] = useState<ReadonlySet<string>>(() => new Set()), [opened, setOpened] = useState<ReadonlyMap<string, Opened>>(() => new Map(Object.entries(seeking.folds).flatMap(([key, open]) => key.startsWith(ofTrail) ? [[key.slice(ofTrail.length), { open, moves: false }]] : [])));
  useLayoutEffect(() => { for (const [id, { open }] of opened) seeking.folds[ofTrail + id] = open; }, [opened, seeking]);
  const folds = trails === "folded" && view === "full", shownNow = useMemo(() => folds ? rows.flatMap(({ entry, trail }) => !trail && !watched.has(entry.id) ? [entry.id] : []) : [], [folds, rows, watched]);
  if (shownNow.length) setWatched(new Set([...watched, ...shownNow]));
  const due = following && rows.some(({ entry, trail }) => trail?.past && watched.has(entry.id));
  useEffect(() => {
    if (!due) return;
    const timer = setTimeout(() => {
      // What still stands in the view would take the words under it along.
      const top = topOf(room.current!), open = new Set(rows.flatMap(({ entry, trail }) => trail?.past && watched.has(entry.id) ? [trail] : [])), gone = new Set([...open].filter(({ entries }) => (find(entries.at(-1)!.id)?.getBoundingClientRect().bottom ?? Infinity) <= top + 1));
      const over = new Set(rows.flatMap(({ entry, trail }) => trail && gone.has(trail) ? [entry.id] : []));
      if (over.size) setWatched(all => new Set([...all].filter(id => !over.has(id))));
    }, 1000);
    return () => clearTimeout(timer);
  }, [due, rows, watched, find]);
  const away = useMemo(() => folds ? putAway(rows, watched) : [], [folds, rows, watched]);
  // A trail is also open for what was gone to in it, until it is closed by hand.
  const through = useMemo(() => {
    const found = new Map<string, string[]>();
    if (held.length) rows.forEach(({ entry }, n) => { const trail = away[n]; if (trail) for (const one of held) if (one.entry === entry.id && one.part !== ofLate) found.set(trail.id, [...found.get(trail.id) ?? [], one.key]); });
    return found;
  }, [held, rows, away]);
  const ways = useLatest(through);
  const toggle = useCallback((id: string) => setOpened(all => { const keys = ways.current.get(id), open = openIn(all, id, keys); return new Map(all).set(id, { open: !open, moves: true, refused: open ? keys : all.get(id)?.refused }); }), [ways]);

  const toLatest = useCallback((smooth?: boolean) => { stop(); forget(); down(smooth); }, [stop, forget, down]);
  const openerOf = useCallback((place: ConversationPlace): (() => void) | undefined => {
    const { onOpenPlace, onOpenAttachment } = current.current, entry = entryOf(place.entry);
    if (onOpenPlace) return () => onOpenPlace(place);
    const file = entry?.kind === "message" ? entry.message.attachments?.find(({ id }) => place.part === `attachment/${id}` || place.part?.startsWith(`attachment/${id}/`)) : undefined;
    return file && onOpenAttachment && entry?.kind === "message" ? () => onOpenAttachment(file, entry.message.id) : undefined;
  }, [current, entryOf]);
  const toPlace = useCallback((place: ConversationPlace, { mark = true, focus = false, passing = false, open = !passing, onArrive }: PlaceOptions = {}) => {
    const entry = entryOf(place.entry);
    if (!entry) return false;
    const match = matchOf(entry, place), sought = match ? soughtOf(match) : placeOnly(entry.id, place.part);
    land({ sought, passing, start: !sought.part && entry.kind === "message", onArrive: (row, drawn) => {
      if (mark && !sought.text) setMarked(entry.id);
      if (focus) row.querySelector<HTMLElement>(`[data-anchor="${CSS.escape(entry.id)}"]`)?.focus({ preventScroll: true });
      if (open && !drawn) openerOf({ ...place, entry: entry.id, part: sought.part })?.();
      onArrive?.(drawn);
    } });
    return true;
  }, [entryOf, land, openerOf]);
  const toEntry = useCallback((id: string, options?: { mark?: boolean; focus?: boolean }) => toPlace({ entry: id }, options), [toPlace]);
  const toExchange = useCallback((id: string) => {
    const target = find(id)?.querySelector("[data-late]") ?? undefined, begins = target || current.current.rows.some(({ asking, ask }) => asking && ask === id);
    if (target) land({ sought: placeOnly(id, ofLate), target, start: true, onArrive: () => setMarked(ofLate + "/" + id) }); else if (!toEntry(id)) return false;
    if (begins) asked.current?.rest(id);
    return true;
  }, [find, land, toEntry, current]);
  const resume = useCallback(({ entry, offset, shut }: ReadingPlace) => {
    const node = entry === undefined ? undefined : find(entry), trail = current.current.rows.find(row => row.entry.id === entry)?.trail;
    if (!node) return false;
    // The way to an answer that was open when they left is one line by now. It opens for the reader who was in the middle of it.
    if (trail && !shut) setOpened(all => all.get(trail.id)?.open ? all : new Map(all).set(trail.id, { open: true, moves: false }));
    go({ node, offset, entry, entryOffset: offset }, false);
    return true;
  }, [find, go, current]);
  const reveal = useCallback((target: Element | Range, { start }: { start?: boolean } = {}) => {
    const at = target instanceof Range ? target.startContainer : target, node = at instanceof Element ? at : at.parentElement, row = node?.closest<HTMLElement>("[data-entry]");
    if (row && room.current?.contains(row)) land({ sought: placeOnly(row.dataset.entry!, node!.closest<HTMLElement>("[data-part]")?.dataset.part), target, start });
  }, [land]);
  const focus = useCallback(() => {
    const view = room.current, all = stops(list.current);
    if (!view || !all.length) return;
    // Right above the foot is as good as at the foot, and there the reader wants to go on following.
    if (nearEnd(view)) { toLatest(false); return all.at(-1)!.focus({ preventScroll: true }); }
    const top = topOf(view), found = seeking.now(), own = found && all.find(node => node.dataset.anchor === found.entry), box = own?.getBoundingClientRect();
    (box && box.bottom > top && box.top < top + view.clientHeight ? own! : all[reaching(all, top + (current.current.keepQuestion ? askedRoom : 24))]!).focus({ preventScroll: true });
  }, [toLatest, seeking, current]);
  useImperativeHandle(ref, () => ({ toLatest, toEntry, toExchange, toPlace, resume, reveal, focus, room: () => room.current }), [toLatest, toEntry, toExchange, toPlace, resume, reveal, focus]);
  const openEntry = useCallback((id: string) => { toEntry(id); }, [toEntry]), toStart = useCallback((id: string) => { toEntry(id, { mark: false }); }, [toEntry]), toSection = useCallback((heading: Element) => { reveal(heading, { start: true }); }, [reveal]);
  // The first line is enough to find a passage by, and it reads the same wherever the lines after it were broken.
  const openQuote = useCallback((message: string, { text }: Quote) => { toPlace({ entry: message, text: text.split("\n").map(line => previewText(line)).find(Boolean) }); }, [toPlace]), here = useMemo(() => new Set(entries.flatMap(entry => entry.kind === "message" ? [entry.id, entry.message.id] : [entry.id])), [entries]);
  const gists = useMemo(() => new Map(repliedIn(given).map(({ id, said }) => [id, said ? previewText(said.message.text, 80) : ""])), [given]);
  const [head, setHead] = useState<HTMLElement | null>(null), frame = useMemo<FlowFrame>(() => ({ seeking, head, shows: view === "words" ? spoken : always, openerOf, rest }), [seeking, head, view, openerOf, rest]);

  useEffect(() => {
    if (!marked) return;
    const timer = setTimeout(() => setMarked(undefined), 2400);
    return () => clearTimeout(timer);
  }, [marked]);
  useEffect(() => { current.current.onFollowingChange?.(following); }, [following, current]);

  // The first sight of a conversation: where the unread words begin, or its foot.
  useLayoutEffect(() => {
    const first = ready && current.current.unreadFrom ? find(current.current.unreadFrom) : undefined;
    if (first) {
      const { entries, unreadFrom } = current.current, view = room.current!;
      view.scrollTop += topOf(first) - topOf(view) - 32;
      // With all of it in sight they are at the end. Otherwise the way down says how much there is.
      if (nearEnd(view)) toLatest(false);
      else { hold(); setSeen(entries[entries.findIndex(({ id }) => id === unreadFrom) - 1]?.id); }
    } else if (ready) toLatest(false);
  }, [ready, find, hold, toLatest, current]);

  // Words the person has just sent bring the foot into view, wherever they were reading.
  const mine = last?.kind === "message" && last.message.from.kind === "person" ? last.id : undefined, queued = last?.kind === "message" && last.message.state === "queued", before = useRef(mine), first = useRef(true);
  useLayoutEffect(() => {
    if (!first.current && mine && mine !== before.current) {
      // Several sent one after another go up together, from the first of them.
      if (sentTo === "foot") sent.current = undefined;
      else if (!queued) { const { rows } = current.current, joined = rows.findLastIndex(row => row.asking && row.joined !== "both" && row.joined !== "above"); sent.current = rows[joined]?.entry.id ?? mine; }
      toLatest();
    } else settle();
    first.current = false;
    before.current = mine;
  }, [rows, mine, queued, sentTo, settle, toLatest, current]);

  // One stop for Tab: the newest entry, or the one the arrows went to.
  const tab = useRef<HTMLElement>(undefined);
  const tabbed = () => {
    const kept = active.current === undefined ? null : list.current?.querySelector<HTMLElement>(`[data-anchor="${CSS.escape(active.current)}"]`);
    let next = kept && !kept.closest("[inert]") ? kept : undefined;
    // Only the end is looked at, however long the conversation is.
    for (let group = list.current?.lastElementChild; group && !next; group = group.previousElementSibling) next = stops(group as HTMLElement).at(-1);
    if (tab.current !== next && tab.current) tab.current.tabIndex = -1;
    if (next) next.tabIndex = 0;
    tab.current = next;
  };
  useLayoutEffect(tabbed);

  const top = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const node = top.current;
    if (!node || earlier !== "more" || typeof IntersectionObserver === "undefined") return;
    // Only a reader who went up asks for more, so a short conversation does not load all of its past by itself.
    const watch = new IntersectionObserver(([seen]) => { if (seen?.isIntersecting && !following) current.current.onEarlier?.(); }, { root: room.current, rootMargin: "240px 0px 0px" });
    watch.observe(node);
    return () => watch.disconnect();
  }, [earlier, following, current]);

  const keyed = (event: KeyboardEvent<HTMLDivElement>) => {
    const target = event.target as HTMLElement, own = target.closest<HTMLElement>("[data-anchor]"), view = room.current;
    if (!own || !view || event.defaultPrevented || event.ctrlKey || event.metaKey) return;
    if (event.altKey) {
      if ((event.key === "ArrowUp" || event.key === "ArrowDown") && !target.closest("input, textarea") && asked.current?.step(event.key === "ArrowUp" ? -1 : 1)) event.preventDefault();
      return;
    }
    if (target !== own) { if (event.key === "Escape") { event.stopPropagation(); own.focus({ preventScroll: true }); } return; }
    if (event.key === "Enter") { const inside = [...own.querySelectorAll<HTMLElement>("button:not([tabindex='-1']), a, input, textarea")].find(node => !node.closest("[inert]")); if (inside) { event.preventDefault(); inside.focus(); } return; }
    // A long answer is read to its end before the arrows leave it.
    const box = own.getBoundingClientRect(), frame = view.getBoundingClientRect(), clear = keepQuestion ? askedRoom : 0, rest = event.key === "ArrowDown" ? box.bottom - frame.bottom : event.key === "ArrowUp" ? box.top - frame.top - Math.min(clear, view.scrollTop) : 0;
    if (event.key === "ArrowDown" && rest > 4 || event.key === "ArrowUp" && rest < -4) { event.preventDefault(); if (event.key === "ArrowUp") hold(); view.scrollBy({ top: Math.sign(rest) * Math.min(Math.abs(rest) + 24, frame.height * .7), behavior: calm() ? "auto" : "smooth" }); return; }
    const all = stops(list.current), to = stride(event.key, all.indexOf(own), all.length);
    if (to === undefined) return;
    event.preventDefault();
    if (to === all.length - 1) toLatest();
    all[to]!.focus({ preventScroll: true });
    if (to < all.length - 1) all[to]!.scrollIntoView({ block: "nearest" });
  };
  // Whatever opens or closes by a press stays under the pointer. Closed from its lower end, its beginning comes back into view.
  const pressed = (event: MouseEvent) => {
    const press = event.target instanceof Element ? event.target.closest<HTMLElement>("[aria-expanded]:not([aria-haspopup])") : null, own = press?.closest("[data-anchor]");
    if (!press || !own) return;
    const closing = press.getAttribute("aria-expanded") === "true";
    if (closing && press.hasAttribute("data-tail")) pin(own, true, keepQuestion ? askedRoom : 24); else pin(press, closing);
  };
  const closeTrail = useCallback((id: string, row: Element | null) => { const next = row?.nextElementSibling ?? row?.parentElement?.nextElementSibling?.firstElementChild; pin(next ?? row!, true); toggle(id);
    list.current?.querySelector<HTMLElement>(`[data-anchor="${CSS.escape(ofTrail + id)}"] button`)?.focus({ preventScroll: true });
  }, [pin, toggle]);
  // Where there are many, how many is not told: every one of them would be drawn again for each that comes.
  const count = earlier === "none" && rows.length <= many ? rows.length : -1;
  const lines = rows.map((row, n): RowProps => {
    const { entry, later } = row, said = entry.kind === "message" ? entry.message : undefined, origin = said?.given?.answers, trail = away[n];
    return {
      row, at: n + 1, count, day: row.day === undefined ? undefined : dayLabel(row.day, now, words, locale), trail, shut: !!trail && !openIn(opened, trail.id, through.get(trail.id)), moves: trail && opened.get(trail.id)?.moves, marked: marked === entry.id, markedLate: marked === `${ofLate}/${entry.id}`,
      matterOf: goesBack(row) ? matterOf : undefined, gist: later && gists.get(later), origin: origin && here.has(origin) ? origin : undefined, sources: listOf(said?.quote).flatMap(({ message }) => message !== undefined && here.has(message) ? [message] : []).join("\n") || undefined, latest: entry.id === latest,
      size: scale, actions: acts, content, menu, onToggle: toggle, onCloseTrail: closeTrail, onOpenQuote: openQuote, onToStart: toStart, onNavigate: openEntry, onToExchange: toExchange,
    };
  });
  // A group goes on beginning where it once began, also after something earlier was loaded above it.
  const [begun] = useState(() => new Set<string>()), groups: RowProps[][] = [];
  for (const line of lines) {
    const { entry } = line.row, group = groups.at(-1);
    if (group && !begun.has(entry.id) && (group.length < grouped || leansOn(group.at(-1)!.row.entry.kind, entry))) group.push(line);
    else { begun.add(entry.id); groups.push([line]); }
  }

  const names = useCallback((id: string) => { const entry = current.current.entries.find(entry => entry.kind === "message" && entry.message.id === id); return entry?.kind === "message" ? entry.message.from.name : undefined; }, [current]);
  return <InlineFilesContext value={inlineFiles}><SeekingContext value={seeking}><div className="du-conversation du-conversation-flow" data-size={scale}>
    <div ref={setHead} className="du-conversation-flow-head" /><div className="du-conversation-flow-stage">
    <div ref={room} className="du-conversation-flow-room" onClickCapture={pressed}>
      <div ref={inner} className="du-conversation-flow-column">
        {status === "loading" ? <ConversationSkeleton /> : status === "failed" ? <ErrorState className="du-conversation-empty" title={words.flow.failed} description={error || undefined} onRetry={onReload} />
          : !entries.length ? empty ?? <ConversationEmpty /> : <>
            <div ref={top} className="du-conversation-flow-top">{earlier === "loading" ? <span role="status"><Spinner size="sm" />{words.flow.loadingEarlier}</span> : earlier === "failed" ? <span role="alert">{words.flow.earlierFailed}<Button size="xs" variant="ghost" onClick={onLoadEarlier}>{words.retry}</Button></span>
              : earlier === "more" ? <Button size="xs" variant="ghost" onClick={() => { hold(); onLoadEarlier?.(); }}>{words.flow.earlier}</Button> : rows.length > many && <span>{words.flow.start}</span>}</div>
            <div ref={list} role="feed" aria-label={label ?? words.flow.label} aria-busy={earlier === "loading"} data-many={rows.length > many || undefined} onKeyDown={keyed}
              onFocus={event => { const own = (event.target as HTMLElement).closest<HTMLElement>("[data-anchor]"); if (own && active.current !== own.dataset.anchor) { active.current = own.dataset.anchor; tabbed(); } }}>
              {groups.map(lines => <Group key={lines[0]!.row.entry.id} lines={lines} />)}
            </div><div ref={tail} className="du-conversation-flow-tail" aria-hidden="true" /></>}
      </div>
    </div>
    <Announcer entries={given} />
    {handlers.onQuote && ready && <SelectionActs room={room} nameOf={names} onQuote={acts.onQuote!} />}
    {ready && <AskedBar ref={asked} rows={rows} matterOf={matterOf} room={room} list={list} shown={keepQuestion} onNavigate={toExchange} onSection={toSection} />}
    {ready && <Ways room={room} following={following} away={follow.away} unseen={unseen} waiting={waiting} find={find} back={back} onLatest={() => toLatest()} onWaiting={id => toEntry(id, { focus: true })} onBack={() => { stop(); if (back) go(back); forget(); }} onReturned={forget} />}
    <FrameContext value={frame}>{children}</FrameContext>
  </div></div></SeekingContext></InlineFilesContext>;
}

/** 这一条是不是交给智能体去回应的话：人说的，或者从别处交来的。提问目录用它挑选。 */
export const asked = (entry: ConversationEntry): entry is Extract<ConversationEntry, { kind: "message" }> => asks(entry) && !!entry.message.text.trim();
export const entryTime = (entry: ConversationEntry) => moment(entry.at);
