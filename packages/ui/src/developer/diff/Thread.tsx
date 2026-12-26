/** 一串审阅评论：回复、改、删、标为已解决，没发出去的能重发。 */
import { Chip } from "../../foundation/Chip.tsx";
import { Badge } from "../../foundation/Status.tsx";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { use, useState, type ReactNode } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { Button } from "../../foundation/Button.tsx";
import { Avatar } from "../../foundation/Avatar.tsx";
import { useCopy } from "../../foundation/hooks.ts";
import { Timestamp } from "../../foundation/Time.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import type { ReviewComment, ReviewHandlers, ReviewThread } from "../core/review.ts";
import { useTask } from "../hooks/basics.ts";
import { DraftContext } from "../hooks/drafts.ts";
import { useWords } from "../words.ts";
import { CommentBody } from "./CommentBody.tsx";
import { CodeCommentComposer } from "./CodeCommentComposer.tsx";
import "../styles/base.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import "../styles/review.css";

export interface ThreadCardProps extends ReviewHandlers, Pick<RootProps, "className" | "style"> {
  thread: ReviewThread;
  language?: string;
  original?: readonly string[];
  /** 正被「下一条评论」走到。 */
  current?: boolean;
  /** 位置的说法；在代码行下面时不用给。 */
  place?: ReactNode;
}

export function ThreadCard(props: ThreadCardProps) {
  const { thread, language, original, current, place, className, onReply, onResolve, onEdit, onDelete, onResend, onApplySuggestion } = props;
  const words = useWords();
  const { copy } = useCopy();
  const store = use(DraftContext);
  const replyKey = `reply|${thread.id}`;
  const [replying, setReplying] = useState(() => !!store?.has(replyKey));
  const [editing, setEditing] = useState<string | null>(() => thread.comments.find((comment) => store?.has(`edit|${comment.id}`))?.id ?? null);
  const [opened, setOpened] = useState(false);
  const settle = useTask();
  const act = useTask();
  const folded = !!thread.resolved && !opened && !current;
  const first = thread.comments[0];
  const last = thread.comments[thread.comments.length - 1];
  const draft = thread.comments.every((comment) => comment.state === "draft");

  const resolve = (resolved: boolean) => void settle.run(() => onResolve?.(thread, resolved)).then((done) => { if (done) setOpened(false); });

  if (folded && first) {
    return (
      <button style={props.style} type="button" className={cx("du-developer-thread-folded", className)} data-thread={thread.id} aria-expanded="false" onClick={() => setOpened(true)}>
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
    <article style={props.style} className={cx("du-developer-thread", className)} data-thread={thread.id} data-active={current || undefined} data-resolved={thread.resolved || undefined} data-draft={draft || undefined} aria-label={words.threadBy(first?.author.name ?? "")}>
      {(place || thread.outdated || thread.resolved || draft) && (
        <header>
          {place && <span className="du-developer-thread-place">{place}</span>}
          {draft && <Badge size="sm" tone="accent">{words.draftComment}</Badge>}
          {thread.outdated && <Badge size="sm" title={words.outdatedHint}>{words.outdated}</Badge>}
          {thread.resolved && (
            <Chip size="xs" aria-expanded="true" onClick={() => setOpened(false)}>
              {words.resolvedBy(thread.resolvedBy)}<Icon name="chevronUp" size="xs" />
            </Chip>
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
                {comment.author.agent && <Badge size="sm">AI</Badge>}
                {comment.state === "sending" ? <span className="du-developer-writing"><Spinner size="xs" />{words.sending}</span> : <Timestamp at={comment.time} />}
                {comment.edited && <span>{words.edited}</span>}
                <MenuButton label={words.commentActions(comment.author.name)} entries={menu(comment)} />
              </div>
              {editing === comment.id ? (
                <CodeCommentComposer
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
                  <Icon name="alert" size="sm" />{words.notSent}{comment.error && `：${comment.error}`}
                  {onResend && <Button size="xs" variant="ghost" onClick={() => void act.run(() => onResend(thread, comment))}>{words.resend}</Button>}
                </p>
              )}
            </div>
          </li>
        ))}
      </ol>
      {(act.error || settle.error) && <p className="du-developer-comment-failed" role="alert"><Icon name="alert" size="sm" />{act.error ?? settle.error}</p>}
      {(onReply || onResolve) && last && (
        <footer>
          {replying && onReply ? (
            <CodeCommentComposer
              keep={replyKey} placeholder={words.reply} original={original} language={language} submitLabel={words.reply} onCancel={() => setReplying(false)}
              onSubmit={async (body) => { await onReply(thread, body); setReplying(false); }}
            />
          ) : (
            <>
              {onReply && <Button size="sm" block onClick={() => setReplying(true)}>{words.replyTo}</Button>}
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
