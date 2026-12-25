import type { MenuEntry } from "../navigation/overlay/Menu.tsx";
import { Fragment, useEffect, useId, useImperativeHandle, useMemo, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode, Ref } from "react";
import { Badge } from "../foundation/status.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import { escapePattern } from "../foundation/utils.ts";
import type { Awaitable, Person, TimeInput } from "./types.ts";
import type { Comment, CommentDraft, Discussion } from "./discussionModel.ts";
import { fold, pinyinInitials } from "../foundation/search.ts";
import { Avatar, PersonLine } from "./People.tsx";
import { useAction, useAutoGrow, useNow } from "./internal/hooks.ts";
import { cx, isComposing } from "./internal/util.ts";
import { fullTime, relativeTime } from "./internal/time.ts";
import { Floating } from "./internal/Floating.tsx";
import "./styles/base.css";
import "./styles/people.css";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { Callout } from "../foundation/feedback.tsx";
import "./styles/discussion.css";

/** 把正文里的「@名字」标出来；名字长的先匹配，「林见」不会抢走「林见青」。 */
export function MentionText({ text, people = [] }: { text: string; people?: readonly Person[] }) {
  const pattern = useMemo(() => {
    const names = people.map((person) => person.name).filter(Boolean).sort((a, b) => b.length - a.length);
    return names.length > 0 ? new RegExp(`(@(?:${names.map(escapePattern).join("|")}))`, "g") : null;
  }, [people]);
  if (!pattern) return text;
  return text.split(pattern).map((part, index) => (index % 2 === 1
    ? <span key={index} className="du-workspace-mention">{part}</span>
    : <Fragment key={index}>{part}</Fragment>));
}

export interface CommentComposerHandle {
  focus: () => void;
}

export interface CommentComposerProps {
  onSubmit: (draft: CommentDraft) => Awaitable<unknown>;
  onCancel?: () => void;
  /** 可以 @ 的人。 */
  people?: readonly Person[];
  author?: Person;
  defaultText?: string;
  placeholder?: string;
  label?: string;
  submitLabel?: string;
  /** enter：回车发送，Shift+回车换行；mod-enter：Ctrl/⌘+回车发送。 */
  submitKey?: "enter" | "mod-enter";
  autoFocus?: boolean;
  disabled?: boolean;
  ref?: Ref<CommentComposerHandle>;
}

interface MentionQuery {
  from: number;
  to: number;
  text: string;
}

/** 光标前最近的「@…」。前面紧挨字母数字的是邮箱之类，不算。 */
function mentionAt(text: string, caret: number): MentionQuery | null {
  const match = /(^|[^A-Za-z0-9._%+-])@([^\s@，。；：！？,;:!?]{0,24})$/.exec(text.slice(0, caret));
  if (!match) return null;
  const query = match[2] ?? "";
  return { from: caret - query.length - 1, to: caret, text: query };
}

export function CommentComposer({
  onSubmit, onCancel, people = [], author, defaultText = "", placeholder = "写下你的看法，@ 可以叫人", label = "评论",
  submitLabel = "发送", submitKey = "mod-enter", autoFocus = false, disabled = false, ref,
}: CommentComposerProps) {
  const id = useId();
  const box = useRef<HTMLDivElement>(null);
  const area = useRef<HTMLTextAreaElement>(null);
  const caret = useRef<number | null>(null);
  const [text, setText] = useState(defaultText);
  const [mention, setMention] = useState<MentionQuery | null>(null);
  const [active, setActive] = useState(0);
  const action = useAction();
  const matches = mention ? people.filter((person) => [person.name, ...(person.keywords ?? [])].some((word) => fold(word).includes(fold(mention.text)) || pinyinInitials(word).startsWith(fold(mention.text)))).slice(0, 8) : [];
  const listing = matches.length > 0;
  const at = Math.min(active, matches.length - 1);
  const busy = action.pending !== null;

  useAutoGrow(area, text);
  useImperativeHandle(ref, () => ({ focus: () => area.current?.focus() }), []);
  useEffect(() => {
    const el = area.current;
    if (!autoFocus || !el) return;
    el.focus();
    el.setSelectionRange(el.value.length, el.value.length);
  }, [autoFocus]);
  useEffect(() => {
    if (caret.current === null) return;
    area.current?.setSelectionRange(caret.current, caret.current);
    caret.current = null;
  }, [text]);

  const track = () => {
    const el = area.current;
    if (!el || people.length === 0) return;
    const next = el.selectionStart === el.selectionEnd ? mentionAt(el.value, el.selectionStart) : null;
    if (next?.from !== mention?.from || next?.text !== mention?.text) setActive(0);
    setMention(next);
  };
  const insert = (person: Person) => {
    if (!mention) return;
    const word = `@${person.name} `;
    caret.current = mention.from + word.length;
    setText(text.slice(0, mention.from) + word + text.slice(mention.to));
    setMention(null);
    area.current?.focus();
  };
  const submit = async () => {
    const body = text.trim();
    if (!body || busy || disabled) return;
    const mentions = people.filter((person) => body.includes(`@${person.name}`)).map((person) => person.id);
    if (await action.run("send", () => onSubmit({ text: body, mentions }))) setText("");
  };

  const onKey = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (isComposing(event)) return;
    const person = matches[at];
    if (listing && (event.key === "ArrowDown" || event.key === "ArrowUp")) {
      setActive((at + (event.key === "ArrowDown" ? 1 : -1) + matches.length) % matches.length);
    } else if (listing && person && (event.key === "Enter" || event.key === "Tab") && !event.ctrlKey && !event.metaKey) {
      insert(person);
    } else if (event.key === "Enter" && (event.ctrlKey || event.metaKey || (submitKey === "enter" && !event.shiftKey))) {
      void submit();
    } else if (event.key === "Escape" && onCancel && !text.trim()) {
      // 写了内容就不因为一次 Esc 丢掉，要用取消按钮
      event.stopPropagation();
      onCancel();
    } else return;
    event.preventDefault();
  };

  return (
    <div className="du-workspace-root du-workspace-composer" data-author={author ? true : undefined}>
      {author && <Avatar person={author} size="sm" decorative />}
      <div className="du-workspace-composer-main">
        <div ref={box} className="du-workspace-composer-box" data-disabled={disabled || undefined}>
          <textarea
            ref={area}
            rows={1}
            value={text}
            disabled={disabled}
            readOnly={busy}
            placeholder={placeholder}
            aria-label={label}
            aria-controls={listing ? `${id}-mentions` : undefined}
            aria-activedescendant={listing ? `${id}-${at}` : undefined}
            aria-keyshortcuts={submitKey === "enter" ? "Enter" : "Control+Enter Meta+Enter"}
            onChange={(event) => {
              setText(event.target.value);
              track();
            }}
            onSelect={track}
            onBlur={() => setMention(null)}
            onKeyDown={onKey}
          />
          <div className="du-workspace-composer-tools">
            {onCancel && <Button size="sm" variant="ghost" disabled={busy} onClick={onCancel}>取消</Button>}
            <Button size="sm" variant="solid" icon="arrowUp" busy={busy} disabled={disabled || !text.trim()} onClick={() => void submit()} hint={submitKey === "enter" ? "回车发送" : "Ctrl+回车发送"}>
              {submitLabel}
            </Button>
          </div>
        </div>
        {action.error && <Callout size="sm" tone="danger" live onRetry={() => void submit()} onDismiss={action.clear}>{action.error}</Callout>}
      </div>
      <Floating open={listing} anchor={box} keepSelection className="du-workspace-menu" onClose={() => setMention(null)}>
        <div id={`${id}-mentions`} role="listbox" aria-label="提到谁">
          {matches.map((person, index) => (
            <div
              key={person.id}
              id={`${id}-${index}`}
              role="option"
              aria-selected={index === at}
              data-active={index === at}
              className="du-workspace-palette-row"
              onPointerMove={() => index !== at && setActive(index)}
              onClick={() => insert(person)}
            >
              <PersonLine person={person} size="sm" />
            </div>
          ))}
        </div>
      </Floating>
    </div>
  );
}

export interface DiscussionThreadProps {
  thread: Discussion;
  currentUser?: Person;
  people?: readonly Person[];
  now?: TimeInput;
  /** 讨论所指的原文或对象，显示在最上面。 */
  subject?: ReactNode;
  /** false 时只显示首条和数量，点开由外面控制。 */
  expanded?: boolean;
  /** 展开时最多直接露出几条，中间的收起。 */
  visibleComments?: number;
  submitKey?: CommentComposerProps["submitKey"];
  onReply?: (threadId: string, draft: CommentDraft) => Awaitable<unknown>;
  onResolvedChange?: (threadId: string, resolved: boolean) => Awaitable<unknown>;
  onEdit?: (threadId: string, commentId: string, draft: CommentDraft) => Awaitable<unknown>;
  onDelete?: (threadId: string, commentId: string) => Awaitable<unknown>;
  onRetry?: (threadId: string, commentId: string) => void;
  className?: string;
}

/** 一段可以回复、可以了结的讨论。可以挂在任何东西旁边，不只是文字。 */
export function DiscussionThread({
  thread, currentUser, people = [], now, subject, expanded = true, visibleComments = 4, submitKey, onReply, onResolvedChange,
  onEdit, onDelete, onRetry, className,
}: DiscussionThreadProps) {
  const at = useNow(now);
  const [all, setAll] = useState(false);
  const action = useAction();
  const { comments, resolved } = thread;
  const everyone = useMemo(() => {
    const seen = new Map(people.map((person) => [person.id, person]));
    for (const comment of comments) if (!seen.has(comment.author.id)) seen.set(comment.author.id, comment.author);
    return [...seen.values()];
  }, [people, comments]);
  const folded = expanded && !all && comments.length > visibleComments;
  const first = comments[0];
  const tail = !expanded ? [] : folded ? comments.slice(comments.length - visibleComments + 1) : comments.slice(1);
  const others = everyone.filter((person) => person.id !== currentUser?.id);

  const show = (comment: Comment) => (
    <CommentView
      key={comment.id}
      comment={comment}
      now={at}
      people={everyone}
      mine={comment.author.id === currentUser?.id}
      onEdit={onEdit && ((draft) => onEdit(thread.id, comment.id, draft))}
      onDelete={onDelete && (() => onDelete(thread.id, comment.id))}
      onRetry={onRetry && (() => onRetry(thread.id, comment.id))}
    />
  );

  return (
    <div className={cx("du-workspace-root", "du-workspace-thread", className)} data-resolved={resolved ? true : undefined}>
      {subject && <div className="du-workspace-thread-subject">{subject}</div>}
      {resolved && (
        <p className="du-workspace-thread-resolved">
          <Icon name="success" size="sm" />
          <span>{resolved.by ? `${resolved.by.name}标为已解决` : "已解决"}{resolved.at !== undefined && `，${relativeTime(resolved.at, at)}`}</span>
        </p>
      )}
      <ul className="du-workspace-comments">
        {first && show(first)}
        {folded && (
          <li><button type="button" className="du-workspace-more" onClick={() => setAll(true)}>展开中间 {comments.length - visibleComments} 条</button></li>
        )}
        {tail.map(show)}
      </ul>
      {!expanded && comments.length > 1 && <p className="du-workspace-hint">还有 {comments.length - 1} 条回复</p>}
      {action.error && <Callout size="sm" tone="danger" live onDismiss={action.clear}>{action.error}</Callout>}
      {expanded && !resolved && onReply && (
        <CommentComposer
          people={others}
          placeholder="回复"
          label="回复"
          submitLabel="回复"
          submitKey={submitKey}
          onSubmit={(draft) => onReply(thread.id, draft)}
        />
      )}
      {expanded && onResolvedChange && (
        <div className="du-workspace-row">
          <Button size="sm" variant="ghost" icon={resolved ? "undo" : "success"} busy={action.pending !== null} onClick={() => void action.run("resolve", () => onResolvedChange(thread.id, !resolved))}>
            {resolved ? "重新讨论" : "标为已解决"}
          </Button>
        </div>
      )}
    </div>
  );
}

interface CommentViewProps {
  comment: Comment;
  now: number;
  people: readonly Person[];
  mine: boolean;
  onEdit?: (draft: CommentDraft) => Awaitable<unknown>;
  onDelete?: () => Awaitable<unknown>;
  onRetry?: () => void;
}

function CommentView({ comment, now, people, mine, onEdit, onDelete, onRetry }: CommentViewProps) {
  const [editing, setEditing] = useState(false);
  const [asking, setAsking] = useState(false);
  const action = useAction();
  const entries: MenuEntry[] = [];
  if (mine && onEdit) entries.push({ id: "edit", label: "修改", onSelect: () => setEditing(true) });
  if (mine && onDelete) entries.push({ id: "delete", label: "删除", danger: true, onSelect: () => setAsking(true) });

  return (
    <li className="du-workspace-comment" data-state={comment.state}>
      <Avatar person={comment.author} size="sm" decorative />
      <div className="du-workspace-comment-main">
        <div className="du-workspace-comment-head">
          <span className="du-workspace-comment-author">{comment.author.name}</span>
          {comment.author.kind === "agent" && <Badge size="sm">智能体</Badge>}
          <time title={fullTime(comment.at)}>{comment.state === "sending" ? "正在发送" : relativeTime(comment.at, now)}</time>
          {comment.editedAt !== undefined && <span className="du-workspace-comment-edited" title={fullTime(comment.editedAt)}>改过</span>}
          {entries.length > 0 && !editing && !comment.state && (
            <span className="du-workspace-reveal du-workspace-push">
              <MenuButton icon="more" label={`${comment.author.name}这条评论的操作`} size="xs" entries={entries} />
            </span>
          )}
        </div>
        {editing && onEdit ? (
          <CommentComposer
            autoFocus
            defaultText={comment.text}
            people={people}
            label="修改评论"
            submitLabel="保存"
            onCancel={() => setEditing(false)}
            onSubmit={async (draft) => {
              await onEdit(draft);
              setEditing(false);
            }}
          />
        ) : <p className="du-workspace-comment-text"><MentionText text={comment.text} people={people} /></p>}
        {comment.state === "failed" && <Callout size="sm" tone="danger" live onRetry={onRetry}>没有发出去</Callout>}
        {asking && onDelete && (
          <div className="du-workspace-row" role="group" aria-label="确认删除">
            <span className="du-workspace-hint">删除后不能恢复</span>
            <Button size="sm" variant="ghost" autoFocus onClick={() => setAsking(false)}>留着</Button>
            <Button size="sm" variant="solid" tone="danger" busy={action.pending !== null} onClick={() => void action.run("delete", onDelete)}>删除</Button>
          </div>
        )}
        {action.error && <Callout size="sm" tone="danger" live onDismiss={action.clear}>{action.error}</Callout>}
      </div>
    </li>
  );
}
