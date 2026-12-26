import { useMergedRef } from "../../foundation/hooks.ts";
import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type HTMLAttributes, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { Avatar } from "../../foundation/avatar.tsx";
import { ConfirmButton, IconButton, TextButton } from "../../foundation/button.tsx";
import { Person as PersonName } from "../../foundation/person.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { InlineMarkdown } from "../article/inline-markdown.tsx";
import type { ResolvedAnchor } from "../core/anchor.ts";
import type { Annotation, Comment, HighlightTone, Moment, Person } from "../core/people.ts";
import { useDocumentWords } from "../words.tsx";
import { CommentComposer, type CommentComposerProps } from "./composer.tsx";
import { HighlightSwatches } from "./selection.tsx";
import { Segments } from "../../foundation/segments.tsx";
import "./comments.css";

/* ---------- 小件 ---------- */

/** 名字、身份与时间，一行。 */
export function Byline({ person, at, note, size = "sm" }: { person: Person; at?: Moment | undefined; note?: ReactNode; size?: "xs" | "sm" }) {
  const words = useDocumentWords();
  const agent = person.kind === "agent";
  return (
    <span className="du-documents-byline">
      <PersonName name={person.name} avatar={<Avatar name={person.name} src={person.avatar} size={size} kind={person.kind} decorative />} tags={(person.role || agent) && <Badge size="sm">{person.role ?? words.agent}</Badge>} />
      {at !== undefined && <Timestamp at={at} />}
      {note}
    </span>
  );
}

/* ---------- 一条讨论 ---------- */

/** 没给的动作就没有对应的按钮，权限由应用决定给不给。 */
export interface CommentHandlers {
  onReply?: ((id: string, text: string, mentions: string[]) => unknown) | undefined;
  onEdit?: ((id: string, commentId: string, text: string) => unknown) | undefined;
  /** 删掉一条。删的是第一条时整串都没了，由应用处理。 */
  onDelete?: ((id: string, commentId: string) => unknown) | undefined;
  onResolve?: ((id: string, resolved: boolean) => void) | undefined;
  /** 重发没送到的。 */
  onRetry?: ((id: string, commentId: string) => void) | undefined;
  /** 带读者去原文。 */
  onShow?: ((id: string) => void) | undefined;
  onTone?: ((id: string, tone: HighlightTone) => void) | undefined;
  /** 去掉划线。 */
  onRemove?: ((id: string) => void) | undefined;
}

export interface CommentThreadProps extends CommentHandlers, Omit<HTMLAttributes<HTMLElement>, "id" | "title">, Pick<RootProps<HTMLElement>, "ref"> {
  annotation: Annotation;
  /** 正在操作的人。只有自己的话能改能删。 */
  me?: string | undefined;
  /** 可以 @ 的人。 */
  people?: readonly Person[] | undefined;
  sendKey?: CommentComposerProps["sendKey"];
  /** 说的是什么，写在最上面。没有钉在文字上的讨论用它。 */
  title?: ReactNode;
  current?: boolean | undefined;
  onCurrentChange?: ((id: string) => void) | undefined;
  /** 原文已经找不到了。 */
  lost?: boolean | undefined;
  /** 显示原话。侧栏列表里要，正文旁边不用。 */
  quote?: boolean | undefined;
}

export function CommentThread({
  annotation, me, people, sendKey, title, current, onCurrentChange, lost, quote, onReply, onEdit, onDelete, onResolve, onRetry, onShow, onTone, onRemove, className, onKeyDown, ref, ...rest
}: CommentThreadProps) {
  const words = useDocumentWords();
  const name = useId();
  const [allReplies, setAllReplies] = useState(false);
  const { id, comments = [], resolved } = annotation;
  const mine = me !== undefined && annotation.author.id === me;
  const others = useMemo(() => people?.filter((person) => person.id !== me), [people, me]);
  const everyone = useMemo(() => [...new Map([...(people ?? []), ...comments.map((comment) => comment.author)].map((person) => [person.id, person])).values()], [people, comments]);
  // 没在看的长讨论只露开头和最新一条
  const folds = !current && !allReplies && comments.length > 3;
  const shown = folds ? [comments[0], comments[comments.length - 1]] : comments;
  return (
    <section ref={ref} aria-labelledby={name} tabIndex={0} {...rest} className={cx("du-documents-thread", className)} data-active={current || undefined} data-resolved={resolved ? "" : undefined} data-tone={annotation.tone ?? "yellow"}
      onClick={() => { if (!current) onCurrentChange?.(id); }}
      onKeyDown={(event: KeyboardEvent<HTMLElement>) => {
        onKeyDown?.(event);
        if (event.target !== event.currentTarget || event.defaultPrevented) return;
        if (event.key === "Enter" || event.key === " ") { event.preventDefault(); onCurrentChange?.(id); }
      }}>
      <span id={name} className="du-foundation-hidden">{comments[0] ? words.commentBy(comments[0].author.name) : words.highlight}{annotation.anchor && `：${annotation.anchor.quote.slice(0, 40)}`}</span>
      {title && <div className="du-documents-thread-title">{title}</div>}
      {annotation.anchor && (quote || lost) && (
        <button type="button" className="du-documents-thread-quote" disabled={lost || !onShow} title={lost ? undefined : words.showInText} onClick={(event) => { event.stopPropagation(); onShow?.(id); }}>
          <q>{annotation.anchor.quote.replace(/\n+/gu, " ")}</q>
          {lost && <small>{words.lostAnchor}</small>}
        </button>
      )}
      {comments.length === 0 && (
        <div className="du-documents-thread-bare">
          <Byline person={annotation.author} at={annotation.at} />
          <div className="du-documents-thread-tools">
            {onTone && <HighlightSwatches value={annotation.tone ?? "yellow"} onChange={(tone) => onTone(id, tone)} />}
            {onRemove && (mine || me === undefined) && <IconButton size="xs" icon="trash" label={words.removeHighlight} onClick={() => onRemove(id)} />}
          </div>
        </div>
      )}
      <div className="du-documents-thread-list">
        {shown.map((comment, at) => (
          <div key={comment.id} className="du-documents-thread-item">
            {folds && at === 1 && <TextButton onClick={(event) => { event.stopPropagation(); setAllReplies(true); }}>{words.moreReplies(comments.length - 2)}</TextButton>}
            <CommentItem comment={comment} people={everyone} sendKey={sendKey} mine={me !== undefined && comment.author.id === me}
              onEdit={onEdit && ((text) => onEdit(id, comment.id, text))} onDelete={onDelete && (() => onDelete(id, comment.id))} onRetry={onRetry && (() => onRetry(id, comment.id))}
              tools={at === 0 && onResolve && (
                <IconButton size="xs" icon={resolved ? "undo" : "check"} label={resolved ? words.reopen : words.resolve} onClick={(event) => { event.stopPropagation(); onResolve(id, !resolved); }} />
              )} />
          </div>
        ))}
      </div>
      {resolved && <p className="du-documents-thread-resolved">{words.resolvedBy(resolved.by.name)}</p>}
      {onReply && !resolved && (current || comments.length === 0) && (
        <CommentComposer people={others} sendKey={sendKey} folded={comments.length > 0} placeholder={comments.length > 0 ? words.replyPlaceholder : words.commentPlaceholder} submitLabel={comments.length > 0 ? words.reply : words.send} onSubmit={(text, mentions) => onReply(id, text, mentions)} />
      )}
    </section>
  );
}

interface CommentItemProps {
  comment: Comment;
  people: readonly Person[];
  sendKey: CommentComposerProps["sendKey"];
  mine: boolean;
  onEdit: ((text: string) => unknown) | undefined;
  onDelete: (() => unknown) | undefined;
  onRetry: (() => void) | undefined;
  tools: ReactNode;
}

function CommentItem({ comment, people, sendKey, mine, onEdit, onDelete, onRetry, tools }: CommentItemProps) {
  const words = useDocumentWords();
  const common = useWords();
  const [editing, setEditing] = useState(false);
  const settled = comment.state === undefined;
  return (
    <article className="du-documents-comment" data-state={comment.state}>
      <header>
        <Byline person={comment.author} at={comment.at} note={comment.edited && <span className="du-documents-byline-note">{words.edited}</span>} />
        <span className="du-documents-comment-tools">
          {mine && settled && onEdit && !editing && <IconButton size="xs" icon="edit" label={words.edit} onClick={(event) => { event.stopPropagation(); setEditing(true); }} />}
          {tools}
        </span>
      </header>
      {editing ? (
        <CommentComposer initial={comment.text} people={people} sendKey={sendKey} autoFocus submitLabel={words.save} onCancel={() => setEditing(false)}
          end={onDelete && <ConfirmButton size="xs" variant="ghost" confirmLabel={words.deleteConfirm} onConfirm={onDelete}>{words.deleteComment}</ConfirmButton>}
          onSubmit={(text) => {
            const result = onEdit?.(text);
            if (result instanceof Promise) return result.then(() => setEditing(false));
            setEditing(false);
            return undefined;
          }} />
      ) : <div className="du-documents-comment-text"><InlineMarkdown basic people={people} text={comment.text} /></div>}
      {comment.state === "sending" && <p className="du-documents-comment-state" role="status">{words.sending}</p>}
      {comment.state === "failed" && (
        <p className="du-documents-comment-state" role="alert" data-failed="">
          {words.sendFailed}
          {onRetry && <TextButton onClick={(event) => { event.stopPropagation(); onRetry(); }}>{common.retry}</TextButton>}
        </p>
      )}
    </article>
  );
}

/* ---------- 正文旁边 ---------- */

export interface StackedNote {
  id: string;
  top: number;
  height: number;
}

/**
 * 旁注尽量与各自那一行平齐，挤不下就顺次往下让。
 * 正在看的那一条一定对准，前面的往上让，后面的往下让。
 */
export function stackNotes(notes: readonly StackedNote[], active?: string, gap = 10): number[] {
  const tops = notes.map((note) => note.top);
  const middle = notes.findIndex((note) => note.id === active);
  for (let at = middle - 1; at >= 0; at -= 1) tops[at] = Math.min(tops[at], tops[at + 1] - gap - notes[at].height);
  if (tops[0] < 0) tops[0] = 0;
  for (let at = 1; at < notes.length; at += 1) tops[at] = Math.max(tops[at], tops[at - 1] + notes[at - 1].height + gap);
  return tops;
}

export interface MarginNote {
  /** 与正文里的标注同一个编号。 */
  id: string;
  content: ReactNode;
  /** 正文里没有标记时，自己说明在窗口里的高度，例如正在写的新批注。 */
  locate?: () => number | undefined;
}

export interface MarginNotesProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  /** 按正文先后排好。 */
  notes: readonly MarginNote[];
  /** 正文。与旁注放在同一个滚动区里，一起滚。 */
  root: RefObject<HTMLElement | null>;
  current?: string | undefined;
  version?: unknown;
}

/** 正文旁的一列批注，跟着各自那一行走。 */
export function MarginNotes({ notes, root, current, version, className, ref, ...rest }: MarginNotesProps) {
  const host = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(host, ref);
  const latest = useRef({ notes, active: current });
  const order = notes.map((note) => note.id).join(" ");
  useLayoutEffect(() => { latest.current = { notes, active: current }; });
  useLayoutEffect(() => {
    const column = host.current;
    const text = root.current;
    if (!column || !text) return;
    const arrange = () => {
      const base = column.getBoundingClientRect().top;
      const cards = new Map([...column.children].map((card) => [card.getAttribute("data-note"), card as HTMLElement]));
      const placed: StackedNote[] = [];
      for (const note of latest.current.notes) {
        const card = cards.get(note.id);
        if (!card) continue;
        const mark = text.querySelector(`[data-du-mark~="${CSS.escape(note.id)}"]`);
        const top = mark ? mark.getBoundingClientRect().top : note.locate?.();
        card.toggleAttribute("data-lost", top === undefined);
        if (top !== undefined) placed.push({ id: note.id, top: top - base - 6, height: card.offsetHeight });
      }
      const tops = stackNotes(placed, latest.current.active);
      placed.forEach((note, at) => { const card = cards.get(note.id); if (card) card.style.translate = `0 ${Math.round(tops[at])}px`; });
      const last = placed.length - 1;
      column.style.minHeight = last < 0 ? "" : `${Math.round(tops[last] + placed[last].height)}px`;
    };
    arrange();
    // 第一次直接就位，之后的移动才有过渡
    const frame = requestAnimationFrame(() => column.setAttribute("data-ready", ""));
    const observer = new ResizeObserver(arrange);
    observer.observe(text);
    [...column.children].forEach((card) => observer.observe(card));
    return () => { cancelAnimationFrame(frame); observer.disconnect(); };
  }, [root, order, current, version]);
  return (
    <div ref={outer} {...rest} className={cx("du-documents-margin", className)}>
      {notes.map((note) => <div key={note.id} data-note={note.id} className="du-documents-margin-note" data-active={note.id === current || undefined}>{note.content}</div>)}
    </div>
  );
}

/* ---------- 列表 ---------- */

type CommentFilter = "open" | "resolved" | "all";

export interface CommentPanelProps extends CommentHandlers, Omit<HTMLAttributes<HTMLElement>, "id">, Pick<RootProps<HTMLElement>, "ref"> {
  annotations: readonly Annotation[];
  /** 各条现在的位置，来自 placeMarks。没给就不分“找不到原文”。 */
  places?: ReadonlyMap<string, ResolvedAnchor> | undefined;
  me?: string | undefined;
  people?: readonly Person[] | undefined;
  current?: string | undefined;
  onCurrentChange?: ((id: string) => void) | undefined;
  /** 只有划线、没有话的也列出来。 */
  highlights?: boolean;
}

/** 全部批注，按正文先后排，可以只看没解决的。原文找不到的归在最后。 */
export function CommentPanel({ annotations, places, me, people, current, onCurrentChange, highlights = true, className, onReply, onEdit, onDelete, onResolve, onRetry, onShow, onTone, onRemove, ref, ...rest }: CommentPanelProps) {
  const words = useDocumentWords();
  const list = useRef<HTMLDivElement>(null);
  const [filter, setFilter] = useState<CommentFilter>("open");
  const { shown, open, resolved, total } = useMemo(() => {
    const all = annotations.filter((annotation) => highlights || (annotation.comments?.length ?? 0) > 0);
    const order = (annotation: Annotation) => places?.get(annotation.id)?.from ?? (places ? Infinity : 0);
    const sorted = [...all].sort((a, b) => { const by = order(a) - order(b); return Number.isNaN(by) ? 0 : by; });
    return {
      shown: sorted.filter((annotation) => filter === "all" || Boolean(annotation.resolved) === (filter === "resolved")),
      open: all.filter((annotation) => !annotation.resolved).length,
      resolved: all.filter((annotation) => annotation.resolved).length,
      total: all.length,
    };
  }, [annotations, places, highlights, filter]);
  useEffect(() => {
    if (current) list.current?.querySelector(`[data-thread="${CSS.escape(current)}"]`)?.scrollIntoView({ block: "nearest" });
  }, [current]);
  return (
    <section ref={ref} aria-label={words.comments} {...rest} className={cx("du-documents-comments", className)}>
      {total > 0 && (
        <Segments size="sm" label={words.comments} value={filter} onChange={setFilter}
          options={[{ value: "open", label: words.open, count: open }, { value: "resolved", label: words.resolved, count: resolved }, { value: "all", label: words.all }]} />
      )}
      {shown.length === 0 ? (
        <div className="du-documents-comments-empty">
          <strong>{filter === "resolved" ? words.noResolved : words.noComments}</strong>
          {filter !== "resolved" && <span>{words.noCommentsHint}</span>}
        </div>
      ) : (
        <div ref={list} className="du-documents-comments-list">
          {shown.map((annotation) => (
            <CommentThread key={annotation.id} data-thread={annotation.id} annotation={annotation} quote me={me} people={people} current={annotation.id === current} onCurrentChange={onCurrentChange} lost={places ? !places.has(annotation.id) : false}
              onReply={onReply} onEdit={onEdit} onDelete={onDelete} onResolve={onResolve} onRetry={onRetry} onShow={onShow} onTone={onTone} onRemove={onRemove} />
          ))}
        </div>
      )}
    </section>
  );
}
