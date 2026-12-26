import { useMemo, useState } from "react";
import { Badge } from "../../foundation/status.tsx";
import { Button } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { diffSize, diffText } from "../core/diff.ts";
import { useTask } from "../core/hooks.ts";
import type { Awaitable, Origin, Revision } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Meta, originIcon } from "./basics.tsx";
import "./parts.css";
import { Segments } from "../../foundation/segments.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import "./history.css";

export interface TextDiffProps extends RootProps {
  before: string;
  after: string;
}

/** 两段文字的逐词对比，汉字按字、西文按词。改动写成 ins 与 del，读屏也分得出。 */
export function TextDiff({ before, after, className, style, ref }: TextDiffProps) {
  const parts = useMemo(() => diffText(before, after), [before, after]);
  return (
    <div style={style} ref={ref} className={cx("du-context", "du-context-diff", className)}>
      {parts.map((part, at) => part.kind === "same" ? <span key={at}>{part.text}</span> : part.kind === "added" ? <ins key={at}>{part.text}</ins> : <del key={at}>{part.text}</del>)}
    </div>
  );
}

export interface RevisionHistoryProps extends RootProps {
  /** 新的在前。第一条是现在的样子。 */
  revisions: readonly Revision[];
  /** 恢复到某一版。不给就只能看。 */
  onRestore?: (revision: Revision) => Awaitable;
  onOpenOrigin?: (origin: Origin) => void;
}

/** 一条内容从最初到现在的每一版：谁、什么时候、为什么改，改了哪几个字，用过它的有多少。 */
export function RevisionHistory({ revisions, onRestore, onOpenOrigin, className, style }: RevisionHistoryProps) {
  const { history: w, common } = useContextWords();
  const [whole, setWhole] = useState(false);
  const task = useTask();
  if (revisions.length === 0) return <p style={style} className="du-context du-context-note">{w.empty}</p>;
  return (
    <div style={style} className={cx("du-context", "du-context-stack", className)}>
      <div className="du-context-row du-context-between du-context-wrap">
        <span className="du-context-note">{w.count(revisions.length)}</span>
        {revisions.length > 1 && <Segments label={w.view} value={whole ? "whole" : "changes"} onChange={(value) => setWhole(value === "whole")} options={[{ value: "changes", label: w.changes }, { value: "whole", label: w.whole }]} />}
      </div>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <ol className="du-context-course">
        {revisions.map((revision, at) => {
          // 撤回的那一版没有文字，和再往前一版比才有意义
          const previous = revisions.slice(at + 1).find((each) => each.action !== "withdrawn");
          const size = previous && revision.action !== "withdrawn" ? diffSize(diffText(previous.text, revision.text)) : undefined;
          return (
            <li key={revision.id}>
              <span className="du-context-course-dot" data-now={at === 0 || undefined} />
              <div className="du-context-revision">
                <div className="du-context-row du-context-wrap">
                  <span className="du-context-strong">{common.revision[revision.action]}</span>
                  {at === 0 && <Badge tone="accent">{w.current}</Badge>}
                  <Meta>
                    {revision.by && <ActorName actor={revision.by} />}
                    <Timestamp at={revision.at} />
                    {size && size.added > 0 && <span>{w.added(size.added)}</span>}
                    {size && size.removed > 0 && <span>{w.removed(size.removed)}</span>}
                    {revision.used !== undefined && revision.used > 0 && <span>{w.used(revision.used)}</span>}
                  </Meta>
                </div>
                <div className="du-context-revision-text">
                  {revision.action === "withdrawn" ? <span className="du-context-faint">{w.withdrawnText}</span>
                    : whole || !previous ? <div className="du-context-text">{revision.text}</div>
                      : <TextDiff before={previous.text} after={revision.text} />}
                </div>
                {revision.reason && <p className="du-context-note">{w.reason}：{revision.reason}</p>}
                <div className="du-context-actions">
                  {revision.origin && onOpenOrigin && !revision.origin.missing && <Button size="xs" variant="ghost" icon={originIcon[revision.origin.kind]} onClick={() => onOpenOrigin(revision.origin!)}>{revision.origin.title}</Button>}
                  {at > 0 && onRestore && revision.action !== "withdrawn" && <Button size="xs" variant="ghost" icon="undo" action={() => task.run(() => onRestore(revision))}>{w.restore}</Button>}
                </div>
              </div>
            </li>
          );
        })}
      </ol>
    </div>
  );
}

export interface ProvenanceTrailProps extends RootProps {
  /** 从最早到最近：原话、提炼、确认、使用。 */
  steps: readonly Origin[];
  onOpen?: (origin: Origin) => void;
}

/** 一条内容是怎么来的，从原话开始一步一步。每一步都能回到原处；原处没了也照实说。 */
export function ProvenanceTrail({ steps, onOpen, className, style }: ProvenanceTrailProps) {
  const { provenance: w, common } = useContextWords();
  if (steps.length === 0) return <p style={style} className="du-context du-context-note">{w.empty}</p>;
  return (
    <ol style={style} aria-label={w.title} className={cx("du-context", "du-context-course", "du-context-trail", className)}>
      {steps.map((step) => (
        <li key={step.id}>
          <span className="du-context-course-dot"><Icon name={originIcon[step.kind]} size="md" /></span>
          <div className="du-context-trail-step">
            <div className="du-context-row du-context-wrap">
              {step.href && !step.missing
                ? <a href={step.href} target="_blank" rel="noreferrer">{step.title}</a>
                : <span className="du-context-strong">{step.title}</span>}
              <Meta>
                <span>{step.note ?? common.origin[step.kind]}</span>
                {step.by && <ActorName actor={step.by} mark={false} />}
                {step.locator && <span>{step.locator}</span>}
                {step.at !== undefined && <Timestamp at={step.at} />}
              </Meta>
            </div>
            {step.quote && <blockquote className="du-context-quote">{step.quote}</blockquote>}
            {step.missing ? <span className="du-context-faint">{w.missing}</span>
              : onOpen && !step.href && <div><Button size="xs" variant="ghost" end="arrowRight" onClick={() => onOpen(step)}>{w.open}</Button></div>}
          </div>
        </li>
      ))}
    </ol>
  );
}
