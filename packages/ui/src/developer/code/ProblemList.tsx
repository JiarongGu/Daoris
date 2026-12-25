/** 问题列表：按文件归拢，能筛、能用键盘走，回车打开所在的行。 */
import { useId, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { Button } from "../../foundation/button.tsx";
import { cx } from "../../foundation/utils.ts";
import { clamp } from "../core/text.ts";
import { useWords } from "../words.ts";
import { PathLabel } from "./CodeBlock.tsx";
import type { CodeDiagnostic } from "./CodeView.tsx";
import "../styles/base.css";
import { Empty } from "../../foundation/empty.tsx";
import "../styles/code.css";

export interface Problem extends CodeDiagnostic { path: string }

const ORDER = { error: 0, warning: 1, info: 2 } as const;
const ICONS: Record<Problem["severity"], IconName> = { error: "failure", warning: "alert", info: "info" };
const KINDS = ["error", "warning", "info"] as const;

type Row = { kind: "file"; key: string; path: string; count: number } | { kind: "problem"; key: string; problem: Problem };

export interface ProblemListProps {
  problems: readonly Problem[];
  onOpen?: (problem: Problem) => void;
  /** 正在检查时给；旧的结果仍可看。 */
  busy?: boolean;
  /** 每一条右侧自己的操作，例如「交给成员去修」。 */
  renderActions?: (problem: Problem) => ReactNode;
  label?: string;
  className?: string;
}

export function ProblemList({ problems, onOpen, busy, renderActions, label, className }: ProblemListProps) {
  const words = useWords();
  const id = useId();
  const root = useRef<HTMLDivElement>(null);
  const [hidden, setHidden] = useState<ReadonlySet<string>>(() => new Set());
  const [closed, setClosed] = useState<ReadonlySet<string>>(() => new Set());
  const [filter, setFilter] = useState("");
  const [at, setAt] = useState(0);

  const counts = useMemo(() => {
    const result = { error: 0, warning: 0, info: 0 };
    for (const problem of problems) result[problem.severity]++;
    return result;
  }, [problems]);

  const rows = useMemo(() => {
    const text = filter.trim().toLowerCase();
    const files = new Map<string, Problem[]>();
    for (const problem of problems) {
      if (hidden.has(problem.severity)) continue;
      if (text && !`${problem.path} ${problem.message} ${problem.source ?? ""} ${problem.code ?? ""}`.toLowerCase().includes(text)) continue;
      const list = files.get(problem.path);
      if (list) list.push(problem);
      else files.set(problem.path, [problem]);
    }
    const worst = (list: readonly Problem[]) => Math.min(...list.map((problem) => ORDER[problem.severity]));
    const result: Row[] = [];
    for (const [path, list] of [...files].sort((a, b) => worst(a[1]) - worst(b[1]) || a[0].localeCompare(b[0]))) {
      result.push({ kind: "file", key: path, path, count: list.length });
      if (closed.has(path)) continue;
      list.sort((a, b) => ORDER[a.severity] - ORDER[b.severity] || a.line - b.line || (a.column ?? 0) - (b.column ?? 0));
      list.forEach((problem, index) => result.push({ kind: "problem", key: `${path}:${problem.id ?? index}`, problem }));
    }
    return result;
  }, [problems, hidden, closed, filter]);

  const here = clamp(at, 0, Math.max(0, rows.length - 1));
  const go = (next: number) => {
    const to = clamp(next, 0, rows.length - 1);
    setAt(to);
    root.current?.querySelector(`[data-row="${to}"]`)?.scrollIntoView({ block: "nearest" });
  };
  const toggle = (path: string) => setClosed((before) => {
    const next = new Set(before);
    if (!next.delete(path)) next.add(path);
    return next;
  });
  const press = (event: KeyboardEvent) => {
    if (event.target !== event.currentTarget || !rows.length) return;
    const row = rows[here];
    if (event.key === "ArrowDown") go(here + 1);
    else if (event.key === "ArrowUp") go(here - 1);
    else if (event.key === "Home") go(0);
    else if (event.key === "End") go(rows.length - 1);
    else if (event.key === "ArrowLeft") {
      if (row.kind === "file") { if (!closed.has(row.path)) toggle(row.path); }
      else go(rows.findLastIndex((item, index) => index < here && item.kind === "file"));
    } else if (event.key === "ArrowRight") { if (row.kind === "file" && closed.has(row.path)) toggle(row.path); }
    else if (event.key === "Enter" || event.key === " ") { if (row.kind === "file") toggle(row.path); else onOpen?.(row.problem); }
    else return;
    event.preventDefault();
  };

  return (
    <section className={cx("du-developer-problems", className)} aria-label={label ?? words.problems}>
      <header className="du-developer-toolbar">
        <div className="du-developer-filters" role="group" aria-label={words.showOnly}>
          {KINDS.map((kind) => (
            <button
              key={kind} type="button" className="du-developer-chip" data-tone={kind} aria-pressed={!hidden.has(kind)} disabled={!counts[kind]}
              onClick={() => setHidden((before) => { const next = new Set(before); if (!next.delete(kind)) next.add(kind); return next; })}
            ><Icon name={ICONS[kind]} size="sm" />{words.severity[kind]}<b>{counts[kind]}</b></button>
          ))}
        </div>
        <label className="du-developer-filter-field">
          <Icon name="filter" size="sm" />
          <input value={filter} placeholder={words.filterProblems} aria-label={words.filterProblems} onChange={(event) => setFilter(event.target.value)}
            onKeyDown={(event) => { if (event.key === "Escape" && filter) { event.stopPropagation(); setFilter(""); } }} />
        </label>
        {busy && <span className="du-developer-writing" role="status">{words.checking}</span>}
      </header>
      {!problems.length ? <Empty icon={busy ? undefined : "success"} busy={busy} title={busy ? words.checking : words.noProblems} />
        : !rows.length ? (
          <Empty icon="filter" title={words.nothingLeft} actions={<Button size="xs" onClick={() => { setFilter(""); setHidden(new Set()); }}>{words.clearFilter}</Button>} />
        ) : (
          <div
            ref={root} className="du-developer-problem-rows" role="tree" tabIndex={0} aria-label={label ?? words.problems}
            aria-activedescendant={`${id}-${here}`} onKeyDown={press}
          >
            {rows.map((row, index) => row.kind === "file" ? (
              <div
                key={row.key} id={`${id}-${index}`} role="treeitem" aria-level={1} aria-expanded={!closed.has(row.path)} aria-selected={index === here}
                data-row={index} className="du-developer-problem-file" onClick={() => { setAt(index); toggle(row.path); }}
              >
                <Icon name={closed.has(row.path) ? "chevronRight" : "chevronDown"} size="sm" /><PathLabel path={row.path} /><b>{row.count}</b>
              </div>
            ) : (
              <div
                key={row.key} id={`${id}-${index}`} role="treeitem" aria-level={2} aria-selected={index === here} data-row={index}
                className="du-developer-problem" data-tone={row.problem.severity} data-press={onOpen ? true : undefined}
                onClick={() => { setAt(index); onOpen?.(row.problem); }}
              >
                <Icon name={ICONS[row.problem.severity]} size="sm" />
                <span className="du-developer-problem-text">
                  <span className="du-foundation-hidden">{words.severity[row.problem.severity]}</span>{row.problem.message}
                  {(row.problem.source || row.problem.code) && <small>{[row.problem.source, row.problem.code].filter(Boolean).join(" ")}</small>}
                </span>
                <span className="du-developer-problem-place">{words.at(row.problem.line, row.problem.column)}</span>
                {renderActions && <span className="du-developer-problem-actions" onClick={(event) => event.stopPropagation()}>{renderActions(row.problem)}</span>}
              </div>
            ))}
          </div>
        )}
    </section>
  );
}
