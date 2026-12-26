import { Badge } from "../../foundation/status.tsx";
import { Input } from "../../foundation/input.tsx";
import { useId, useMemo, useState, type HTMLAttributes, type KeyboardEvent, type ReactNode } from "react";
import { Button, ConfirmButton, IconButton } from "../../foundation/button.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { Byline } from "../annotate/comments.tsx";
import { CommentComposer } from "../annotate/composer.tsx";
import type { RevisionView } from "../article/article.tsx";
import type { ResolvedAnchor, TextAnchor } from "../core/anchor.ts";
import type { Revision } from "../core/people.ts";
import { compareText, kindOfRevision } from "../core/revise.ts";
import { useDocumentWords } from "../words.tsx";
import { Segments } from "../../foundation/segments.tsx";
import "./revisions.css";

/** 一处改动前后的字，删的划掉，加的标出。 */
export function TextDiff({ before, after, className, style, ref }: { before: string; after: string } & RootProps<HTMLSpanElement>) {
  const changes = useMemo(() => compareText(before, after), [before, after]);
  return (
    <span style={style} ref={ref} className={cx("du-documents-diff", className)}>
      {changes.map((change, at) => (change.type === "same" ? <span key={at}>{change.text}</span> : change.type === "added" ? <ins key={at}>{change.text}</ins> : <del key={at}>{change.text}</del>))}
    </span>
  );
}

export interface RevisionHandlers {
  /** 接受。返回 Promise 时按钮显示进行中。 */
  onAccept?: ((id: string) => unknown) | undefined;
  onReject?: ((id: string) => unknown) | undefined;
  /** 撤回刚才的决定。 */
  onUndo?: ((id: string) => unknown) | undefined;
}

export interface RevisionCardProps extends RevisionHandlers, Omit<HTMLAttributes<HTMLElement>, "id">, Pick<RootProps<HTMLElement>, "ref"> {
  revision: Revision;
  current?: boolean | undefined;
  onCurrentChange?: ((id: string) => void) | undefined;
  /** 原文已经找不到，只能看，不能接受。 */
  lost?: boolean | undefined;
}

export function RevisionCard({ revision, current, onCurrentChange, lost, onAccept, onReject, onUndo, className, onKeyDown, ref, ...rest }: RevisionCardProps) {
  const words = useDocumentWords();
  const name = useId();
  const { id, anchor, insert, reason, author, at, state = "open" } = revision;
  const kind = kindOfRevision(revision);
  return (
    <section ref={ref} aria-labelledby={name} tabIndex={0} {...rest} className={cx("du-documents-revision", className)} data-kind={kind} data-state={state} data-active={current || undefined}
      onClick={() => { if (!current) onCurrentChange?.(id); }}
      onKeyDown={(event: KeyboardEvent<HTMLElement>) => {
        onKeyDown?.(event);
        if (event.target !== event.currentTarget || event.defaultPrevented) return;
        if (event.key === "Enter" || event.key === " ") { event.preventDefault(); onCurrentChange?.(id); }
      }}>
      <header>
        <Byline person={author} at={at} />
        <Badge id={name} size="sm">{words.revisionKind[kind]}</Badge>
      </header>
      <p className="du-documents-revision-text"><TextDiff before={anchor.quote} after={insert} /></p>
      {reason && <p className="du-documents-revision-reason">{reason}</p>}
      {lost && <p className="du-documents-revision-lost">{words.lostAnchor}</p>}
      {state === "open" ? (onAccept || onReject) && (
        <div className="du-documents-revision-acts" onClick={(event) => event.stopPropagation()}>
          {onReject && <Button size="xs" variant="ghost" icon="close" action={() => onReject(id)}>{words.reject}</Button>}
          {onAccept && <Button size="xs" variant="soft" icon="check" disabledReason={lost ? words.lostAnchor : undefined} action={() => onAccept(id)}>{words.accept}</Button>}
        </div>
      ) : (
        <div className="du-documents-revision-acts" onClick={(event) => event.stopPropagation()}>
          <span className="du-documents-revision-verdict" role="status">{state === "accepted" ? words.accepted : words.rejected}</span>
          {onUndo && <Button size="xs" variant="ghost" icon="undo" action={() => onUndo(id)}>{words.undo}</Button>}
        </div>
      )}
    </section>
  );
}

export interface RevisionBarProps extends Omit<HTMLAttributes<HTMLDivElement>, "onSelect">, Pick<RootProps, "ref"> {
  revisions: readonly Revision[];
  /** 用来排先后、跳过找不到原文的。 */
  places?: ReadonlyMap<string, ResolvedAnchor> | undefined;
  current?: string | undefined;
  /** 走到上一处、下一处。 */
  onSelect: (id: string) => void;
  view?: RevisionView | undefined;
  onViewChange?: ((view: RevisionView) => void) | undefined;
  onAcceptAll?: (() => unknown) | undefined;
  onRejectAll?: (() => unknown) | undefined;
  /** 右端再放点什么，例如“完成校阅”。 */
  children?: ReactNode;
}

/** 按正文先后排好的待定建议。 */
export function pendingRevisions(revisions: readonly Revision[], places?: ReadonlyMap<string, ResolvedAnchor>): Revision[] {
  const open = revisions.filter((revision) => (revision.state ?? "open") === "open" && (!places || places.has(revision.id)));
  return places ? open.sort((a, b) => (places.get(a.id)?.from ?? 0) - (places.get(b.id)?.from ?? 0)) : open;
}

/** 校阅时的横条：还剩几条、前后走动、换显示方式、一并处理。 */
export function RevisionBar({ revisions, places, current, onSelect, view, onViewChange, onAcceptAll, onRejectAll, children, className, ref, ...rest }: RevisionBarProps) {
  const words = useDocumentWords();
  const open = useMemo(() => pendingRevisions(revisions, places), [revisions, places]);
  const at = open.findIndex((revision) => revision.id === current);
  const total = open.length;
  const move = (by: number) => {
    const next = open[at < 0 ? (by > 0 ? 0 : total - 1) : (at + by + total) % total];
    if (next) onSelect(next.id);
  };
  return (
    <div ref={ref} role="toolbar" aria-label={words.revisions} {...rest} className={cx("du-documents-revision-bar", className)}>
      <span className="du-documents-revision-count" role="status">{total === 0 ? words.noRevisions : at < 0 ? words.revisionsLeft(total) : words.revisionPosition(at + 1, total)}</span>
      <span className="du-documents-revision-walk">
        <IconButton size="sm" icon="chevronUp" label={words.previousChange} shortcut="alt+up" disabled={total === 0} onClick={() => move(-1)} />
        <IconButton size="sm" icon="chevronDown" label={words.nextChange} shortcut="alt+down" disabled={total === 0} onClick={() => move(1)} />
      </span>
      {view && onViewChange && (
        <Segments size="sm" label={words.revisionView} value={view} onChange={onViewChange}
          options={[{ value: "original", label: words.viewOriginal }, { value: "marks", label: words.viewMarks }, { value: "final", label: words.viewFinal }]} />
      )}
      <span className="du-documents-revision-all">
        {onRejectAll && <ConfirmButton size="sm" variant="ghost" disabled={total === 0} onConfirm={onRejectAll}>{words.rejectAll}</ConfirmButton>}
        {onAcceptAll && <ConfirmButton size="sm" variant="outline" disabled={total === 0} onConfirm={onAcceptAll}>{words.acceptAll}</ConfirmButton>}
        {children}
      </span>
    </div>
  );
}

export interface SuggestionComposerProps extends RootProps<HTMLElement> {
  /** 要改的那一段。 */
  anchor: TextAnchor;
  onSubmit: (suggestion: { insert: string; reason?: string }) => unknown;
  onCancel: () => void;
}

/** 提一条修改建议。先放上原文，在上面直接改，底下马上看到差别。 */
export function SuggestionComposer({ anchor, onSubmit, onCancel, className, style, ref }: SuggestionComposerProps) {
  const words = useDocumentWords();
  const [text, setText] = useState(anchor.quote);
  const [reason, setReason] = useState("");
  const same = text.trim() === anchor.quote.trim();
  return (
    <section style={style} ref={ref} aria-label={words.suggest} className={cx("du-documents-suggestion", className)}>
      <CommentComposer value={text} onChange={setText} placeholder={words.suggestPlaceholder} submitLabel={words.submitSuggestion} autoFocus allowEmpty blocked={same} onCancel={onCancel}
        onSubmit={(insert) => onSubmit({ insert, ...(reason.trim() ? { reason: reason.trim() } : {}) })}>
        {!same && <p className="du-documents-revision-text"><TextDiff before={anchor.quote} after={text} /></p>}
        <Input size="sm" value={reason} placeholder={words.suggestReason} aria-label={words.suggestReason} onChange={setReason} />
      </CommentComposer>
    </section>
  );
}
