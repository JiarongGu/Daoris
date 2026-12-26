// One message. A person's words stand to one side in a bubble, as they were typed. An agent's run across the column as a document. Words that were given to the
// agents from elsewhere are neither: they stand in a frame that says what they are.
import type { RootProps } from "../foundation/utils.ts";
import { Area } from "../foundation/Input.tsx";
import { memo, useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode, type Ref } from "react";
import { Icon } from "../foundation/Icon.tsx";
import { Spinner } from "../foundation/Spinner.tsx";
import { Button, IconButton, CopyButton } from "../foundation/Button.tsx";
import { formatBytes } from "../foundation/format.ts";
import { clockTime, fullTime, moment } from "./core/clock";
import { composing, cx, useAction, useSize, useTaller } from "./core/hooks";
import { Part, useFoldable } from "./core/Seek";
import { listOf, longFold, rowsOf } from "./core/text";
import type { Joined } from "./core/story";
import { previewText } from "@daoris/documents";
import { Problem, Toolbar } from "./parts/Bar";
import { FileRows, inFile, usePreview, weightOf } from "./parts/Files";
import { Fold, FoldEnd } from "./parts/Fold";
import { ParticipantMark, ParticipantName } from "./parts/Person";
import { MessageProse } from "./MessageProse";
import { useReadingWords } from "./reading-words";
import { WorkLine } from "./ToolCard";
import { useConversationSettings, useWords } from "./ConversationProvider";
import type { Attachment, ConversationHandlers, ConversationSize, Handled, MessageData, Moment, Participant, Quote } from "./types";
import "./base.css";
import "./message.css";
import "./reading.css";
import type { MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import "./tool-card.css";

export function TimeOf({ at, className }: { at?: Moment; className?: string }) {
  const { locale } = useConversationSettings(), value = moment(at);
  return value === undefined ? null : <time className={cx("du-conversation-time", className)} dateTime={new Date(value).toISOString()} title={fullTime(value, locale)}>{clockTime(value, locale)}</time>;
}

/** 从这里起是谁在说。换了人才显示，同一个智能体接着答不再写一遍。 */
export const SpeakerHead = memo(function SpeakerHead({ who, onOpen, model = true }: { who: Participant; onOpen?: (who: Participant) => void; model?: boolean }) {
  const detail = model ? undefined : [who.maker, who.model].filter(Boolean).join(" · ");
  return <div className="du-conversation-speaker" title={detail || undefined}><ParticipantMark who={who} size="xs" /><ParticipantName who={who} model={model} onOpen={onOpen} /></div>;
});

export interface AttachmentChipProps extends RootProps<HTMLSpanElement> { attachment: Attachment; onOpen?: () => void; onRemove?: () => void; removeLabel?: string }

export function AttachmentChip({ attachment, onOpen, onRemove, removeLabel, className, style, ref }: AttachmentChipProps) {
  const words = useWords(), { name, size, revision, kind = "file", state = "ready", error } = attachment, spot = useRef<HTMLSpanElement>(null), preview = usePreview(attachment, spot);
  const inner = <>
    <span ref={spot} className="du-conversation-chip-face">{state === "loading" ? <Spinner size="sm" /> : preview ? <img src={preview} alt="" /> : <Icon name={kind === "image" ? "image" : kind === "link" ? "link" : kind === "text" ? "lines" : "file"} />}</span>
    <span className="du-conversation-chip-words"><span>{name}</span><small>{revision != null && <>{words.attachment.revision(revision)} · </>}{state === "loading" ? words.attachment.loading : state === "failed" ? error ?? words.attachment.failed : size === undefined ? name.includes(".") ? name.split(".").at(-1)!.toUpperCase() : "" : formatBytes(size)}</small></span>
  </>;
  return <span style={style} ref={ref} className={cx("du-conversation-chip", className)} data-state={state} data-part={`attachment/${attachment.id}`}>
    {onOpen && state === "ready" ? <button type="button" title={name} onClick={onOpen}>{inner}</button> : <span title={name}>{inner}</span>}
    {onRemove && <IconButton size="xs" icon="close" label={removeLabel ?? words.close} onClick={onRemove} />}
  </span>;
}

const cardsMost = 5;

/** What came with a message. A few files are cards. Of many the first are, and all of them are a list with an end to its height once the reader asks for them. */
function MessageFiles({ files, onOpen }: { files: readonly Attachment[]; onOpen?: (file: Attachment) => void }) {
  const words = useWords(), many = files.length > cardsMost + 1, [open, turn] = useFoldable("files", place => many && files.slice(cardsMost).some(file => inFile(place, file)));
  const size = weightOf(files), all = many && open;
  return <div className="du-conversation-chips" data-all={all || undefined}>
    {all ? <FileRows files={files} label={words.attachment.label} facts={({ revision }) => ({ note: revision == null ? undefined : words.attachment.revision(revision) })} onOpen={onOpen} />
      : (many ? files.slice(0, cardsMost) : files).map(file => <AttachmentChip key={file.id} attachment={file} onOpen={onOpen && (() => onOpen(file))} />)}
    {many && <button key="more" type="button" className="du-conversation-chips-more" aria-expanded={open} onClick={turn}>
      <span>{open ? words.collapse : words.showMore(files.length - cardsMost)}</span><small>{words.attachment.total(files.length, size ? formatBytes(size) : "")}</small></button>}
  </div>;
}

export function QuotedPassage({ quote, onOpen, part = "quote", className, style }: { quote: Quote; onOpen?: () => void; /** 一条消息引了几段时，每一段有自己的名字。 */ part?: string } & Pick<RootProps, "className" | "style">) {
  const words = useWords(), text = previewText(quote.text), inner = <>{quote.from && <b>{quote.from}</b>}<span data-part={quote.message ? undefined : part}>{text}</span></>;
  return onOpen ? <button style={style} type="button" className={cx("du-conversation-quoted", className)} aria-label={words.list([words.message.toQuoted, text])} onClick={onOpen}>{inner}</button> : <blockquote style={style} className={cx("du-conversation-quoted", className)}>{inner}</blockquote>;
}

export interface MessageEditorProps extends Pick<RootProps, "className" | "style"> { text: string; label?: string; hint?: string; onSave: (text: string) => Handled; onCancel: () => void }

/** 原地改消息。没存上时，写的内容还在。 */
export function MessageEditor({ text: first, label, hint, onSave, onCancel, className, style }: MessageEditorProps) {
  const words = useWords(), [text, setText] = useState(first), save = useAction(onSave), ref = useRef<HTMLTextAreaElement>(null);
  useEffect(() => {
    const node = ref.current;
    node?.focus({ preventScroll: true });
    node?.setSelectionRange(node.value.length, node.value.length);
  }, []);
  const send = async () => {
    if (!text.trim()) return;
    if (text === first || await save.run(text)) onCancel();
  };
  const keyed = (event: KeyboardEvent) => {
    if (composing(event)) return;
    if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); if (!save.busy) onCancel(); }
    else if (event.key === "Enter" && !event.shiftKey && !event.altKey) { event.preventDefault(); event.stopPropagation(); if (!event.repeat) void send(); }
    else if (/^(Arrow|Home|End)/.test(event.key)) event.stopPropagation();
  };
  return <div style={style} className={cx("du-conversation-message-editor", className)}>
    <Area size="sm" ref={ref} minRows={2} value={text} aria-label={label ?? words.message.editLabel} readOnly={save.busy} onChange={next => { setText(next); save.clear(); }} onKeyDown={keyed} />
    <Problem>{save.error}</Problem>
    <div className="du-conversation-acts"><small title={words.message.keys}>{hint ?? words.message.editHint}</small><Button size="sm" variant="ghost" disabled={save.busy} onClick={onCancel}>{words.cancel}</Button>
      <Button size="sm" variant="solid" busy={save.busy} disabled={!text.trim()} onClick={() => void send()}>{words.save}</Button></div>
  </div>;
}

export function VersionSwitcher({ current, count, onChange, className, style, ref }: { current: number; count: number; onChange: (version: number) => void } & RootProps<HTMLSpanElement>) {
  const words = useWords();
  return <span style={style} ref={ref} className={cx("du-conversation-versions", className)} role="group" aria-label={words.message.version(current, count)}>
    <IconButton size="xs" icon="chevronLeft" label={words.message.previous} disabled={current <= 1} onClick={() => onChange(current - 1)} /><span aria-hidden="true">{words.of(current, count)}</span>
    <IconButton size="xs" icon="chevronRight" label={words.message.next} disabled={current >= count} onClick={() => onChange(current + 1)} />
  </span>;
}

/** 多少行才值得给回到开头的路。 */
const tall = 24;

interface MessageActsProps extends Pick<MessageProps, "message" | "menu" | "onQuote" | "onRetry" | "onBranch" | "onToStart"> { onEdit?: () => void; edit?: Ref<HTMLButtonElement> }

/** 对一条消息能做的事，一排图标。 */
function MessageActs({ message, menu, onQuote, onRetry, onBranch, onToStart, onEdit, edit }: MessageActsProps) {
  const words = useWords(), reading = useReadingWords(), retry = useAction(onRetry), { id, from, text, state = "done" } = message, person = from.kind === "person", quotable = !!onQuote && !!text;
  const quote = () => onQuote?.({ text, from: from.name, message: id });
  const entries: MenuEntryList = [
    ...quotable && person ? [{ id: "quote", label: words.message.quote, icon: "quote" as const, onSelect: quote }] : [],
    ...onBranch && state !== "failed" ? [{ id: "branch", label: words.message.branch, icon: "branch" as const, onSelect: () => void onBranch(id) }] : [],
    ...menu?.(message) ?? [],
  ];
  // A menu of one is a press that takes two.
  const first = entries[0], lone = entries.length === 1 && first && (!first.type || first.type === "item") && first.icon && !first.disabled && !first.disabledReason ? first : undefined;
  return <><Toolbar label={words.message.actions} className="du-conversation-message-acts">
    {text && <CopyButton size="sm" value={text} />}
    {onEdit && <IconButton size="sm" icon="edit" label={words.message.edit} ref={edit} onClick={onEdit} />}
    {!person && quotable && <IconButton size="sm" icon="quote" label={words.message.quote} onClick={quote} />}
    {!person && onRetry && state !== "failed" && <IconButton size="sm" icon="refresh" label={words.message.again} busy={retry.busy} onClick={() => void retry.run(id)} />}
    {lone ? <IconButton size="sm" icon={lone.icon || "more"} label={lone.label} onClick={lone.onSelect} /> : <MenuButton entries={entries} align={person ? "end" : "start"} />}
    {!person && onToStart && rowsOf(text) > tall && <IconButton size="sm" icon="chevronFirst" className="du-conversation-message-start" label={reading.toStart} onClick={() => onToStart(id)} />}
  </Toolbar><Problem>{retry.error}</Problem></>;
}

/** 一条回答的末尾：版本、能做的事和说完的时间。一轮结束后，它画在那一轮的末行里。 */
export function AnswerFoot({ message, menu, onQuote, onRetry, onBranch, onVersion, onToStart }: Pick<MessageProps, "message" | "menu" | "onQuote" | "onRetry" | "onBranch" | "onVersion" | "onToStart">) {
  const words = useWords();
  return <><Versions message={message} onVersion={onVersion} /><MessageActs {...{ message, menu, onQuote, onRetry, onBranch, onToStart }} />{message.edited && <small>{words.message.edited}</small>}<TimeOf at={message.at} /></>;
}

const Versions = ({ message: { id, version }, onVersion }: Pick<MessageProps, "message" | "onVersion">) =>
  version && version.count > 1 && onVersion ? <VersionSwitcher {...version} onChange={next => onVersion(id, next)} /> : null;

export interface MessageProps extends Pick<ConversationHandlers, "onQuote" | "onEdit" | "onRetry" | "onBranch" | "onCancel" | "onVersion" | "onOpenAttachment" | "onOpenLink" | "onOpenParticipant">, RootProps {
  message: MessageData;
  /** 在智能体的话上面显示名字。同一个智能体接着说时关掉。 */
  head?: boolean;
  /** 最新一条的操作一直可见，其余移上去才出现。 */
  latest?: boolean;
  /** 回答末尾的那一排操作画在别处时关掉。 */
  foot?: boolean;
  /** 同一个人连着说的话靠在一起，气泡相接。`above` 接着上一条，`below` 下面还有。智能体说完还要接着做事时写 `below`，操作就不占一行。 */
  joined?: Joined;
  size?: ConversationSize;
  /** 自己画正文，代替内置的 Markdown。 */
  content?: (message: MessageData) => ReactNode;
  /** 三个点里另外的选项。 */
  menu?: (message: MessageData) => MenuEntryList;
  onOpenQuote?: (message: string, quote: Quote) => void;
  /** 这是一条回信时，去看它回的那一处。 */
  onToOrigin?: () => void;
  /** 给了，长回答的末尾就有回到开头的按钮。 */
  onToStart?: (message: string) => void;
}

/** 交给智能体的话超过这么高就先收起，不管是人说的还是从别处来的。 */
const tallest = 264;
/** So few plain words stay below it in the narrowest window and the largest letters. */
const fewLines = (text: string) => text.length / 8 + text.split("\n").length <= 9;

/** What came back to an agent that goes on with it. The agent's own words tell what came of it, so this is one line like the rest of the way there, and opens to what was written. */
function CameBack({ message, menu, content, onQuote, onOpenLink, onToOrigin, size, children }: Pick<MessageProps, "message" | "menu" | "content" | "onQuote" | "onOpenLink" | "onToOrigin"> & { size: ConversationSize; children: ReactNode }) {
  const words = useWords(), reading = useReadingWords(), id = useId(), [open, turn] = useFoldable("text", ({ part }) => part === "text"), { from, text, given, at } = message, { as, about } = given!;
  const said = [...from.name === as ? [] : [from.name], as, ...about ? [about] : []].join(" · "), begins = previewText(text, 120);
  return <section aria-label={words.list([said])}>
    <WorkLine said={said} open={open} controls={id} onTurn={turn}><span className="du-conversation-tool-icon"><Icon name="reply" size="sm" /></span>
      <span className="du-conversation-tool-words"><span>{said}</span>{!open && begins && <span>{begins}</span>}</span></WorkLine>
    <Fold open={open} id={id}><div className="du-conversation-came">
      {children}<Part id="text" className="du-conversation-given-text" data-quotable={message.id}>{content?.(message) ?? <MessageProse text={text} onOpenLink={onOpenLink} size={size} />}</Part>
      <div className="du-conversation-message-foot"><MessageActs {...{ message, menu, onQuote }} /><TimeOf at={at} />{onToOrigin && <button type="button" className="du-conversation-goto" onClick={onToOrigin}><Icon name="arrowUp" size="sm" />{reading.toOrigin}</button>}{rowsOf(text) > longFold && <FoldEnd id={id} onTurn={turn} />}</div>
    </div></Fold>
  </section>;
}

export function Message({ message, head = true, latest, foot = true, joined, size, content, menu, onQuote, onEdit, onRetry, onBranch, onCancel, onVersion, onOpenAttachment, onOpenLink, onOpenParticipant, onOpenQuote, onToOrigin, onToStart, className, style, ref }: MessageProps) {
  const words = useWords(), reading = useReadingWords(), scale = useSize(size), [editing, setEditing] = useState(false), [open, turn] = useFoldable("text", ({ part, text }) => part === "text" && !!text), body = useRef<HTMLDivElement>(null), press = useRef<HTMLButtonElement>(null), back = useRef(false);
  const retry = useAction(onRetry), cancel = useAction(onCancel), { id, from, text, state = "done", attachments = [], quote, version, given } = message;
  const person = from.kind === "person", taller = useTaller(body, tallest, editing, person && !given && !content && fewLines(text)), settled = state !== "sending" && state !== "queued" && state !== "streaming";
  // The press that opened the editor is gone while it is open, so the focus is given back once it is drawn again.
  useEffect(() => { if (!editing && back.current) { back.current = false; press.current?.focus(); } }, [editing]);

  if (from.kind === "system") return <div style={style} ref={ref} className={cx("du-conversation du-conversation-message", className)} data-kind="system" data-size={scale}><MessageProse part="text" text={text} onOpenLink={onOpenLink} size={scale} /></div>;

  const files = attachments.length > 0 && <MessageFiles files={attachments} onOpen={onOpenAttachment && (file => onOpenAttachment(file, id))} />;
  const more = taller && <button type="button" className="du-conversation-bubble-more" aria-expanded={open} data-tail onClick={turn}>
    <Icon name={open ? "fold" : "unfold"} size="sm" />{open ? words.collapse : words.expandAll}{!open && <small>{reading.letters([...text].length)}</small>}</button>;
  const became = <>
    {state === "failed" && <div className="du-conversation-message-failed" role="alert"><Icon name="warning" size="sm" /><span data-part="problem">{words.list([person || given ? words.message.notSent : words.message.interrupted, ...message.error ? [message.error] : []])}</span>
      {onRetry && <Button size="xs" variant="ghost" busy={retry.busy} onClick={() => void retry.run(id)}>{words.retry}</Button>}</div>}
    {state === "stopped" && <p className="du-conversation-message-note">{words.message.stopped}</p>}
    {(state === "sending" || state === "queued") && <p className="du-conversation-message-note" role="status">{state === "sending" ? words.message.sending : words.message.queued}
      {state === "queued" && onCancel && <Button size="xs" variant="ghost" busy={cancel.busy} onClick={() => void cancel.run(id)}>{words.cancel}</Button>}</p>}
    <Problem>{retry.error ?? cancel.error}</Problem>
  </>;

  if (given && !given.asks && state === "done")
    return <div style={style} ref={ref} className={cx("du-conversation du-conversation-message", className)} data-kind="given" data-state={state} data-size={scale}><CameBack {...{ message, menu, content, onQuote, onOpenLink, onToOrigin }} size={scale}>{files}</CameBack></div>;
  if (given) {
    const named = from.name !== given.as;
    return <div style={style} ref={ref} className={cx("du-conversation du-conversation-message", className)} data-kind="given" data-asks={given.asks || undefined} data-state={state} data-size={scale}>
      <section className="du-conversation-given" aria-label={words.list([...named ? [from.name] : [], given.as])}>
        <header>{named ? <><ParticipantMark who={from} size="xs" /><ParticipantName who={from} model={false} onOpen={onOpenParticipant} /><span>{given.as}</span></> : <><Icon name="clipboard" size="md" /><b>{given.as}</b></>}
          {settled && <MessageActs {...{ message, menu, onQuote }} />}<TimeOf at={message.at} /></header>
        {files}
        <Part id="text" ref={body as Ref<HTMLElement | null>} className="du-conversation-given-text" data-quotable={id} data-cut={taller && !open || undefined}>{content?.(message) ?? <MessageProse text={text} onOpenLink={onOpenLink} size={scale} />}</Part>
        {more}
      </section>
      {became}
    </div>;
  }

  const passage = listOf(quote).map((quote, n) => <QuotedPassage key={n} quote={quote} part={n ? `quote/${n}` : "quote"} onOpen={quote.message && onOpenQuote ? () => onOpenQuote(quote.message!, quote) : undefined} />);

  return <div style={style} ref={ref} className={cx("du-conversation du-conversation-message", className)} data-kind={person ? "person" : "agent"} data-state={state} data-size={scale} data-latest={latest || undefined} data-joined={joined} data-editing={editing || undefined} aria-busy={state === "streaming" || undefined}>
    {!person && head && <SpeakerHead who={from} onOpen={onOpenParticipant} />}
    {message.to && <p className="du-conversation-message-to">{words.message.to(message.to.name)}</p>}
    {(!person || editing || !text) && passage}
    {files}
    {editing && onEdit ? <MessageEditor text={text} onSave={next => onEdit(id, next)} onCancel={() => { back.current = true; setEditing(false); }} />
      : person ? <div className="du-conversation-message-said">
        {/* The passage it answers is part of what was said, so it stands in the same bubble. */}
        {text && <div className="du-conversation-bubble">{passage}
          <Part id="text" ref={body as Ref<HTMLElement | null>} className="du-conversation-bubble-text" data-quotable={id} data-cut={taller && !open || undefined}>{content?.(message) ?? text}</Part>
          {more}
        </div>}
        {settled && <div className="du-conversation-message-side"><TimeOf at={message.at} /><MessageActs {...{ message, menu, onQuote, onBranch }} edit={press} onEdit={onEdit && (() => setEditing(true))} /></div>}
      </div>
      : <Part id="text" className="du-conversation-message-body" data-quotable={id}>{content?.(message) ?? <MessageProse text={text} live={state === "streaming"} onOpenLink={onOpenLink} size={scale} />}</Part>}
    {became}
    {settled && !editing && (person ? (message.edited || version && version.count > 1 && onVersion) && <div className="du-conversation-message-foot">{message.edited && <small>{words.message.edited}</small>}<Versions message={message} onVersion={onVersion} /></div>
      : foot && <div className="du-conversation-message-foot"><AnswerFoot {...{ message, menu, onQuote, onRetry, onBranch, onVersion, onToStart }} /></div>)}
  </div>;
}
