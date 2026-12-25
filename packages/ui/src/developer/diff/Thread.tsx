/** 一串审阅评论：回复、改、删、标为已解决，没发出去的能重发。 */
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { use, useState, type ReactNode } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { Button } from "../../foundation/button.tsx";
import { Avatar } from "../../foundation/avatar.tsx";
import { useCopy } from "../../foundation/hooks.ts";
import { Timestamp } from "../../foundation/time.tsx";
import { cx } from "../../foundation/utils.ts";
import type { ReviewComment, ReviewHandlers, ReviewThread } from "../core/review.ts";
import { useTask } from "../hooks/basics.ts";
import { DraftContext } from "../hooks/drafts.ts";
import { useWords } from "../words.ts";
import { CommentBody } from "./CommentBody.tsx";
import { Composer } from "./Composer.tsx";
import "../styles/base.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import "../styles/review.css";

export interface ThreadCardProps extends ReviewHandlers {
  thread: ReviewThread;
  language?: string;
  original?: readonly string[];
  /** 正被「下一条评论」走到。 */
  active?: boolean;
  /** 位置的说法；在代码行下面时不用给。 */
  place?: ReactNode;
  className?: string;
}

export function ThreadCard(props: ThreadCardProps) {
  const { thread, language, original, active, place, className, onReply, onResolve, onEdit, onDelete, onResend, onApplySuggestion } = props;
  const words = useWords();
  const { copy } = useCopy();
  const store = use(DraftContext);
  const replyKey = `reply|${thread.id}`;
  const [replying, setReplying] = useState(() => !!store?.has(replyKey));
  const [editing, setEditing] = useState<string | null>(() => thread.comments.find((comment) => store?.has(`edit|${comment.id}`))?.id ?? null);
  const [opened, setOpened] = useState(false);
  const settle = useTask();
  const act = useTask();
  const folded = !!thread.resolved && !opened && !active;
  const first = thread.comments[0];
  const last = thread.comments[thread.comments.length - 1];
  const draft = thread.comments.every((comment) => comment.state === "draft");

  const resolve = (resolved: boolean) => void settle.run(() => onResolve?.(thread, resolved)).then((done) => { if (done) setOpened(false); });

  if (folded && first) {
    return (
      <button type="button" className={cx("du-developer-thread-folded", className)} data-thread={thread.id} aria-expanded="false" onClick={() => setOpened(true)}>
        <Icon name="success" size="sm" />
        <span>{words.resolvedBy(thread.resolvedBy)}</span>
        <em>{first.author.name}：{first.body.replace(/\s+/g, " ").slice(0, 80)}</em>
        {thread.comments.length > 1 && <small>{words.commentCount(thread.comments.length)}</small>}
        <Icon name="chevronDown" size="sm" />
      </button>
    );
  }

  const menu = (comment: ReviewComment): MenuEntryList => [
    { id: "copy", label: words.copyText, icon: "copy", onSelect: () => void copy(comment.body) },
    ...(comment.own && onEdit ? [{ id: "edit", label: words.edit, icon: "edit" as const, onSelect: () => setEditing(comment.id) }] : []),
    ...(comment.own && onDelete ? [{ type: "separator" as const }, { id: "delete", label: words.remove, icon: "trash" as const, danger: true, onSelect: () => void act.run(() => onDelete(thread, comment)) }] : []),
  ];

  return (
    <article className={cx("du-developer-thread", className)} data-thread={thread.id} data-active={active || undefined} data-resolved={thread.resolved || undefined} data-draft={draft || undefined} aria-label={words.threadBy(first?.author.name ?? "")}>
      {(place || thread.outdated || thread.resolved || draft) && (
        <header>
          {place && <span className="du-developer-thread-place">{place}</span>}
          {draft && <span className="du-developer-tag" data-tone="accent">{words.draftComment}</span>}
          {thread.outdated && <span className="du-developer-tag" title={words.outdatedHint}>{words.outdated}</span>}
          {thread.resolved && (
            <button type="button" className="du-developer-tag" data-tone="success" aria-expanded="true" onClick={() => setOpened(false)}>
              {words.resolvedBy(thread.resolvedBy)}<Icon name="chevronUp" size="xs" />
            </button>
          )}
        </header>
      )}
      <ol>
        {thread.comments.map((comment) => (
          <li key={comment.id} data-state={comment.state}>
            <Avatar name={comment.author.name} src={comment.author.avatar} icon={comment.author.agent ? "agent" : undefined} size="sm" decorative />
            <div>
              <div className="du-developer-comment-head">
                <strong>{comment.author.name}</strong>
                {comment.author.agent && <span className="du-developer-tag">AI</span>}
                {comment.state === "sending" ? <span className="du-developer-writing"><Spinner size="xs" />{words.sending}</span> : <Timestamp at={comment.time} />}
                {comment.edited && <span>{words.edited}</span>}
                <MenuButton label={words.commentActions(comment.author.name)} entries={menu(comment)} />
              </div>
              {editing === comment.id ? (
                <Composer
                  keep={`edit|${comment.id}`} initial={comment.body} original={original} language={language} submitLabel={words.save}
                  onCancel={() => setEditing(null)}
                  onSubmit={async (body) => { await onEdit?.(thread, comment, body); setEditing(null); }}
                />
              ) : (
                <CommentBody
                  body={comment.body} language={language} original={original} applying={act.busy}
                  onApply={onApplySuggestion && !thread.outdated && !thread.resolved ? (lines) => void act.run(() => onApplySuggestion(thread, comment, lines)) : undefined}
                />
              )}
              {comment.state === "failed" && (
                <p className="du-developer-comment-failed" role="alert">
                  <Icon name="alert" size="sm" />{words.notSent}{comment.problem && `：${comment.problem}`}
                  {onResend && <Button size="xs" variant="ghost" onClick={() => void act.run(() => onResend(thread, comment))}>{words.resend}</Button>}
                </p>
              )}
            </div>
          </li>
        ))}
      </ol>
      {(act.problem || settle.problem) && <p className="du-developer-comment-failed" role="alert"><Icon name="alert" size="sm" />{act.problem ?? settle.problem}</p>}
      {(onReply || onResolve) && last && (
        <footer>
          {replying && onReply ? (
            <Composer
              keep={replyKey} placeholder={words.reply} original={original} language={language} submitLabel={words.reply} onCancel={() => setReplying(false)}
              onSubmit={async (body) => { await onReply(thread, body); setReplying(false); }}
            />
          ) : (
            <>
              {onReply && <button type="button" className="du-developer-reply" onClick={() => setReplying(true)}>{words.replyTo}</button>}
              {onResolve && !draft && (
                <Button size="xs" variant="ghost" icon={thread.resolved ? "undo" : "check"} busy={settle.busy} onClick={() => resolve(!thread.resolved)}>
                  {thread.resolved ? words.reopen : words.resolve}
                </Button>
              )}
            </>
          )}
        </footer>
      )}
    </article>
  );
}
