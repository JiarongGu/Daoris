import type { RootProps } from "../../foundation/utils.ts";
import { Area as TextBox } from "../../foundation/input.tsx";
import { CheckInput } from "../../foundation/check.tsx";
import { useRef, useState, type CSSProperties, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { Button, cx, Icon, IconButton, isComposing } from "../core/foundation.ts";
import { Floating } from "../core/overlay.tsx";
import { Byline } from "../core/parts.tsx";
import type { Annotation, Area, ContentTarget } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import "./annotations.css";
import { Segments } from "../../foundation/segments.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { Empty } from "../../foundation/empty.tsx";
import "../share/share.css";

export interface AnnotationLayerProps extends RootProps {
  annotations: readonly Annotation[];
  /** 每条批注此刻的位置，0 到 1。跟踪网页元素时由 PreviewFrame 报来；不给就用 target.area。 */
  areas?: Readonly<Record<string, Area | undefined>> | undefined;
  current?: string | null | undefined;
  onCurrentChange: (id: string | null) => void;
  /** 正在写的新批注指着哪里。 */
  draft?: ContentTarget | undefined;
  draftArea?: Area | undefined;
  onSubmitDraft?: ((target: ContentTarget, text: string) => unknown) | undefined;
  onCancelDraft?: (() => void) | undefined;
  onReply?: ((annotation: Annotation, text: string) => unknown) | undefined;
  onResolve?: ((annotation: Annotation, resolved: boolean) => unknown) | undefined;
  onDelete?: ((annotation: Annotation) => unknown) | undefined;
  /** 把这一条交给助手去改。 */
  onSend?: ((annotations: readonly Annotation[]) => unknown) | undefined;
  /** 已解决的也显示。 */
  showResolved?: boolean | undefined;
}

const inside = (area: Area | undefined): area is Area => Boolean(area && area.x < 1 && area.y < 1 && area.x + area.width > 0 && area.y + area.height > 0);
const boxStyle = (area: Area): CSSProperties => ({ left: `${area.x * 100}%`, top: `${area.y * 100}%`, width: `${area.width * 100}%`, height: `${area.height * 100}%` });
/* 图钉放在区域右上角，但不出画面。 */
const pinStyle = (area: Area): CSSProperties => ({ left: `clamp(14px, ${(area.x + area.width) * 100}%, calc(100% - 14px))`, top: `clamp(14px, ${area.y * 100}%, calc(100% - 14px))` });

/** 盖在内容上的批注：编号图钉、所指的区域、点开的讨论。放进一个 position: relative 的容器里。 */
export function AnnotationLayer({ annotations, areas, current, onCurrentChange, draft, draftArea, onSubmitDraft, onCancelDraft, onReply, onResolve, onDelete, onSend, showResolved, className, style, ref }: AnnotationLayerProps) {
  const t = useArtifactWords();
  const pins = useRef(new Map<string, HTMLElement>());
  const draftPin = useRef<HTMLSpanElement>(null);
  const place = draftArea ?? draft?.area;
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-notes", className)} role="group" aria-label={t.note.title}>
      {annotations.map((annotation, index) => {
        const area = areas?.[annotation.id] ?? (areas && annotation.target.kind === "element" ? undefined : annotation.target.area);
        const active = annotation.id === current;
        const resolved = annotation.status === "resolved";
        if (!inside(area) || (resolved && !showResolved && !active)) return null;
        return (
          <div key={annotation.id} data-status={annotation.status ?? "open"}>
            {active && <span aria-hidden="true" className="du-artifacts-notes-area" style={boxStyle(area)} />}
            <button ref={(node) => { if (node) pins.current.set(annotation.id, node); return () => { pins.current.delete(annotation.id); }; }} type="button" className="du-artifacts-pin" style={pinStyle(area)} data-on={active || undefined}
              aria-label={t.note.pin(index + 1, annotation.text)} aria-expanded={active} onClick={() => onCurrentChange(active ? null : annotation.id)}>
              {resolved ? <Icon name="check" size="sm" /> : index + 1}
            </button>
            {active && (
              <Floating anchor={() => pins.current.get(annotation.id)} side="right" align="start" gap={10} label={t.note.thread} className="du-artifacts-thread" onClose={() => onCurrentChange(null)}>
                <AnnotationThread annotation={annotation} onReply={onReply} onResolve={onResolve} onDelete={onDelete} onSend={onSend} />
              </Floating>
            )}
          </div>
        );
      })}
      {draft && inside(place) && (
        <div data-status="open">
          <span aria-hidden="true" className="du-artifacts-notes-area" style={boxStyle(place)} />
          <span ref={draftPin} aria-hidden="true" className="du-artifacts-pin" data-on style={pinStyle(place)}><Icon name="plus" size="sm" /></span>
          <Floating key={draft.id} anchor={() => draftPin.current} side="right" align="start" gap={10} focus="first" label={t.note.add} className="du-artifacts-thread" onClose={(reason) => { if (reason === "escape") onCancelDraft?.(); }}>
            <NoteBox label={t.note.add} placeholder={t.note.placeholder(draft.label)} submit={t.note.submit} onSubmit={(text) => onSubmitDraft?.(draft, text)} onCancel={onCancelDraft} />
          </Floating>
        </div>
      )}
    </div>
  );
}

function NoteBox({ label, placeholder, submit, onSubmit, onCancel, autoFocus = true }: { label: string; placeholder: string; submit: string; onSubmit: (text: string) => unknown; onCancel?: (() => void) | undefined; autoFocus?: boolean }) {
  const t = useArtifactWords();
  const [text, setText] = useState("");
  const act = useAct(onSubmit);
  const send = async () => { if (text.trim() && await act.run(text.trim())) setText(""); };
  return (
    <div className="du-foundation-field du-artifacts-notebox" data-stack>
      <TextBox bare size="sm" value={text} aria-label={label} placeholder={placeholder} {...(autoFocus ? { "data-autofocus": true } : {})} readOnly={act.busy} onChange={setText}
        onKeyDown={(event) => { if (event.key === "Enter" && !event.shiftKey && !isComposing(event)) { event.preventDefault(); void send(); } }} />
      {act.error && <p role="alert">{act.error}</p>}
      <div>
        {onCancel && <Button size="xs" variant="ghost" onClick={onCancel}>{t.common.cancel}</Button>}
        <Button size="xs" variant="solid" busy={act.busy} disabled={!text.trim()} onClick={() => void send()}>{submit}</Button>
      </div>
    </div>
  );
}

export interface AnnotationThreadProps extends RootProps<HTMLElement> {
  annotation: Annotation;
  onReply?: ((annotation: Annotation, text: string) => unknown) | undefined;
  onResolve?: ((annotation: Annotation, resolved: boolean) => unknown) | undefined;
  onDelete?: ((annotation: Annotation) => unknown) | undefined;
  onSend?: ((annotations: readonly Annotation[]) => unknown) | undefined;
}

/** 一条批注和它的回复。 */
export function AnnotationThread({ annotation, onReply, onResolve, onDelete, onSend, className, style, ref }: AnnotationThreadProps) {
  const t = useArtifactWords();
  const act = useAct((work: () => unknown) => work());
  const resolved = annotation.status === "resolved";
  return (
    <article style={style} ref={ref} className={cx("du-artifacts-note", className)}>
      <header>
        <Byline actor={annotation.by} />
        {annotation.at !== undefined && <Timestamp at={annotation.at} />}
        <span>
          {onResolve && <IconButton icon={resolved ? "undo" : "check"} label={resolved ? t.note.reopen : t.note.resolve} size="xs" busy={act.busy} onClick={() => void act.run(() => onResolve(annotation, !resolved))} />}
          {onDelete && <IconButton icon="trash" label={t.note.remove} size="xs" onClick={() => void act.run(() => onDelete(annotation))} />}
        </span>
      </header>
      <p>{annotation.text}</p>
      {annotation.replies?.map((reply) => (
        <div key={reply.id} className="du-artifacts-note-reply">
          <header><Byline actor={reply.by} />{reply.at !== undefined && <Timestamp at={reply.at} />}</header>
          <p>{reply.text}</p>
        </div>
      ))}
      {act.error && <p role="alert" className="du-artifacts-note-problem">{act.error}</p>}
      {annotation.status === "sent" && <p className="du-artifacts-note-sent"><Icon name="sparkle" size="sm" />{t.note.sent}</p>}
      {onSend && (annotation.status ?? "open") === "open" && <Button size="sm" variant="soft" tone="accent" icon="sparkle" block busy={act.busy} onClick={() => void act.run(() => onSend([annotation]))}>{t.note.sendOne}</Button>}
      {onReply && !resolved && <NoteBox autoFocus={false} label={t.note.reply} placeholder={t.note.reply} submit={t.note.replySubmit} onSubmit={(text) => onReply(annotation, text)} />}
    </article>
  );
}

export interface AnnotationListProps {
  annotations: readonly Annotation[];
  current?: string | null | undefined;
  onCurrentChange: (id: string) => void;
  onResolve?: ((annotation: Annotation, resolved: boolean) => unknown) | undefined;
  onDelete?: ((annotation: Annotation) => unknown) | undefined;
  /** 勾选几条，一起交给助手。 */
  onSend?: ((annotations: readonly Annotation[]) => unknown) | undefined;
  empty?: ReactNode;
  className?: string | undefined;
}

/** 侧栏里的批注清单。可以挑几条合成一次修改请求，不必一条条来。 */
export function AnnotationList({ annotations, current, onCurrentChange, onResolve, onDelete, onSend, empty, className }: AnnotationListProps) {
  const t = useArtifactWords();
  const [show, setShow] = useState<"open" | "done">("open");
  const [skipped, setSkipped] = useState<ReadonlySet<string>>(new Set());
  const act = useAct((work: () => unknown) => work());
  const done = annotations.filter((annotation) => annotation.status === "resolved");
  const rest = annotations.filter((annotation) => annotation.status !== "resolved");
  const ready = rest.filter((annotation) => (annotation.status ?? "open") === "open");
  const chosen = ready.filter((annotation) => !skipped.has(annotation.id));
  const list = show === "open" ? rest : done;
  const flip = (id: string) => setSkipped((old) => { const next = new Set(old); if (!next.delete(id)) next.add(id); return next; });
  if (annotations.length === 0) return <>{empty ?? <Empty icon="chat" title={t.note.none} description={<p>{t.note.noneText}</p>} />}</>;
  return (
    <div className={cx("du-artifacts-notelist", className)}>
      {done.length > 0 && <Segments size="sm" block label={t.note.title} value={show} onChange={setShow} options={[{ value: "open", label: t.note.open, count: rest.length }, { value: "done", label: t.note.resolved, count: done.length }]} />}
      {list.length === 0 && <p className="du-artifacts-quiet">{show === "open" ? t.note.allDone : t.note.none}</p>}
      <ol>
        {list.map((annotation) => {
          const number = annotations.indexOf(annotation) + 1;
          const status = annotation.status ?? "open";
          return (
            <li key={annotation.id} data-on={annotation.id === current || undefined} data-status={status}>
              {onSend && status === "open"
                ? <label className="du-artifacts-notelist-check"><CheckInput checked={!skipped.has(annotation.id)} aria-label={t.note.include(number)} onChange={() => flip(annotation.id)} /></label>
                : <span className="du-artifacts-notelist-check">{status === "sent" ? <Icon name="sparkle" size="sm" /> : status === "resolved" ? <Icon name="check" size="sm" /> : status === "lost" ? <Icon name="help" size="sm" /> : null}</span>}
              <div>
                <button type="button" onClick={() => onCurrentChange(annotation.id)}><b>{number}</b>{annotation.target.label}</button>
                <p>{annotation.text}</p>
                {status === "lost" && <small>{t.note.lost}</small>}
                <footer>
                  <Byline actor={annotation.by} size="xs" />
                  {annotation.at !== undefined && <Timestamp at={annotation.at} />}
                  {annotation.replies?.length ? <span>{t.note.replies(annotation.replies.length)}</span> : null}
                  <span>
                    {onResolve && <IconButton icon={status === "resolved" ? "undo" : "check"} label={status === "resolved" ? t.note.reopen : t.note.resolve} size="xs" onClick={() => void act.run(() => onResolve(annotation, status !== "resolved"))} />}
                    {onDelete && <IconButton icon="trash" label={t.note.remove} size="xs" onClick={() => void act.run(() => onDelete(annotation))} />}
                  </span>
                </footer>
              </div>
            </li>
          );
        })}
      </ol>
      {act.error && <p role="alert" className="du-artifacts-note-problem">{act.error}</p>}
      {onSend && show === "open" && ready.length > 0 && (
        <Button variant="solid" icon="sparkle" block busy={act.busy} disabled={chosen.length === 0} onClick={() => void act.run(() => onSend(chosen))}>{t.note.sendAll(chosen.length)}</Button>
      )}
    </div>
  );
}
