import { Fragment, useId, useMemo, type KeyboardEvent } from "react";
import { cx, useRoving } from "../base.ts";
import { hunksOf, mergeRevision, pairParagraphs, revisionParts, type RevisionPart } from "../core/revise.ts";
import type { CompareView } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./selection.css";

export interface VersionCompareProps {
  original: string;
  text: string;
  view?: CompareView;
  /** 保留原文的那几处，编号从 1 数起，与 revisionParts 一致。 */
  kept?: ReadonlySet<number>;
  /** 给了才能逐处取舍。 */
  onKeptChange?: (kept: ReadonlySet<number>) => void;
  /** 还在写：不比较，末尾有光标。 */
  running?: boolean;
  className?: string;
}

const nothing: ReadonlySet<number> = new Set();

/** 原文与结果的比较：逐处标出并可以取舍，并排对照，或者只看结果。 */
export function VersionCompare({ original, text, view = "changes", kept = nothing, onKeptChange, running, className }: VersionCompareProps) {
  const words = useCompanionWords();
  // 边写边比会一直跳，写完再比。
  const parts = useMemo<RevisionPart[]>(() => (running || view === "side" && kept.size === 0 ? [{ kind: "same", text }] : revisionParts(original, text)), [running, view, kept.size === 0, original, text]);
  if (running || view === "result") {
    return <p className={cx("du-companion-compare", className)} data-running={running || undefined} aria-busy={running || undefined}>{running ? text : mergeRevision(parts, kept)}</p>;
  }
  if (view === "side") {
    return (
      <div role="table" aria-label={words.rewrite.views.side} className={cx("du-companion-compare du-companion-pairs", className)}>
        <div role="row" className="du-companion-pairs-head">
          <span role="columnheader" className="du-companion-rewrite-label">{words.rewrite.original}</span><span role="columnheader" className="du-companion-rewrite-label">{words.rewrite.result}</span>
        </div>
        {pairParagraphs(original, mergeRevision(parts, kept)).map(([before, after], at) => <div role="row" key={at}><p role="cell">{before}</p><p role="cell">{after}</p></div>)}
      </div>
    );
  }
  return <Changes parts={parts} kept={kept} onKeptChange={onKeptChange} className={className} />;
}

function Changes({ parts, kept, onKeptChange, className }: { parts: RevisionPart[]; kept: ReadonlySet<number>; onKeptChange: VersionCompareProps["onKeptChange"]; className: string | undefined }) {
  const words = useCompanionWords();
  const hint = useId();
  const move = useRoving({ selector: "[data-hunk]", orientation: "both", loop: false });
  const toggle = (id: number) => {
    const next = new Set(kept);
    if (!next.delete(id)) next.add(id);
    onKeptChange?.(next);
  };
  const keys = (event: KeyboardEvent, id: number) => {
    if (event.key !== " " && event.key !== "Enter") return;
    event.preventDefault();
    if (!event.repeat) toggle(id);
  };
  if (hunksOf(parts).length === 0) return <p className={cx("du-companion-compare", className)}>{parts.map((part) => (part.kind === "same" ? part.text : ""))}<span className="du-companion-rewrite-label">{"\n"}{words.rewrite.same}</span></p>;
  return (
    <div role="group" aria-label={words.rewrite.views.changes} aria-describedby={onKeptChange ? hint : undefined} className={cx("du-companion-compare", className)} onKeyDown={move}>
      {parts.map((part, at) => {
        if (part.kind === "same") return <Fragment key={at}>{part.text}</Fragment>;
        const { id, before, after } = part.hunk;
        const marks = <>{before && <del>{before}</del>}{after && <ins>{after}</ins>}</>;
        if (!onKeptChange) return <span key={at} className="du-companion-hunk" data-still="">{marks}</span>;
        const on = !kept.has(id);
        // 真正的 button 不能跟着文字折行，所以用 span 自己接键盘。
        return (
          <span key={at} role="button" tabIndex={id === 1 ? 0 : -1} data-hunk="" aria-pressed={on} aria-label={words.rewrite.hunk(id, before, after, on)} className="du-companion-hunk"
            onClick={() => toggle(id)} onKeyDown={(event) => keys(event, id)}
            onFocus={(event) => {
              event.currentTarget.parentElement?.querySelectorAll<HTMLElement>("[data-hunk]").forEach((hunk) => { hunk.tabIndex = hunk === event.currentTarget ? 0 : -1; });
            }}>{marks}</span>
        );
      })}
      {onKeptChange && <span id={hint} hidden>{words.rewrite.hunkKeys}</span>}
    </div>
  );
}
