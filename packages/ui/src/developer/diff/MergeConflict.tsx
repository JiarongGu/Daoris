/** 合并冲突：逐处选留哪一边、两边都留或自己写，随时看拼好的结果。 */
import { useMemo, useRef, useState, type KeyboardEvent } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { Button } from "../../foundation/Button.tsx";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { CodeView } from "../code/CodeView.tsx";
import { chosenLines, parseConflicts, resolveConflicts, type ConflictChoice, type ConflictPart, type ConflictSide } from "../core/conflict.ts";
import { highlightLines, type Token } from "../core/highlight.ts";
import { languageOf, normalLanguage } from "../core/language.ts";
import { splitLines, splitPath, type DeveloperSize } from "../core/text.ts";
import { typing, useControlled, useTask } from "../hooks/basics.ts";
import { LineText } from "../parts/LineText.tsx";
import { useWords } from "../words.ts";
import "../styles/base.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import "../styles/diff.css";

export type ConflictChoices = Readonly<Record<string, ConflictChoice | undefined>>;
type Conflict = Extract<ConflictPart, { kind: "conflict" }>;

export interface MergeConflictProps extends Pick<RootProps, "className" | "style"> {
  /** 带 `<<<<<<<` 标记的全文。 */
  value: string;
  path?: string;
  language?: string;
  size?: DeveloperSize;
  choices?: ConflictChoices;
  defaultChoices?: ConflictChoices;
  onChoicesChange?: (choices: ConflictChoices) => void;
  /** 全部选完后按「完成」。返回 Promise 时等它落定，没成会说出原因。 */
  onResolve?: (text: string) => unknown;
  /** 冲突以外的代码每处留几行，默认 4。 */
  context?: number;
}

export function MergeConflict({
  value, path, language: given, size = "md", choices: held, defaultChoices, onChoicesChange, onResolve, context = 4, className, style,
}: MergeConflictProps) {
  const words = useWords();
  const language = given ? normalLanguage(given) : languageOf(path);
  const parts = useMemo(() => parseConflicts(value), [value]);
  const conflicts = useMemo(() => parts.filter((part): part is Conflict => part.kind === "conflict"), [parts]);
  const [choices, setChoices] = useControlled<ConflictChoices>(held, defaultChoices ?? {}, onChoicesChange);
  const [view, setView] = useState<"conflicts" | "result">("conflicts");
  const [at, setAt] = useState(0);
  const root = useRef<HTMLDivElement>(null);
  const result = useMemo(() => resolveConflicts(parts, choices), [parts, choices]);
  const { busy, error, run } = useTask();

  const go = (index: number) => {
    const next = (index + conflicts.length) % conflicts.length;
    setAt(next);
    const node = root.current?.querySelector<HTMLElement>(`[data-conflict="${conflicts[next].id}"]`);
    node?.scrollIntoView({ block: "center" });
    node?.focus({ preventScroll: true });
  };
  const choose = (part: Conflict, choice: ConflictChoice | undefined) => {
    setChoices((before) => ({ ...before, [part.id]: choice }));
  };
  const press = (event: KeyboardEvent) => {
    if (isComposing(event) || typing(event.target) || event.ctrlKey || event.metaKey || event.altKey || !conflicts.length || view !== "conflicts") return;
    const part = conflicts[at];
    if (event.key === "n") go(at + 1);
    else if (event.key === "p") go(at - 1);
    else if (event.key === "1") choose(part, "ours");
    else if (event.key === "2") choose(part, "theirs");
    else if (event.key === "3") choose(part, "both");
    else if (event.key === "Backspace" || event.key === "0") choose(part, undefined);
    else return;
    event.preventDefault();
    event.stopPropagation();
  };

  if (!conflicts.length) return <div style={style} className={cx("du-developer-frame", className)}><Empty icon="success" title={words.noConflicts} /></div>;
  const chosen = conflicts.length - result.remaining;
  return (
    <section style={style} className={cx("du-developer-frame", "du-developer-conflicts", className)} data-size={size} aria-label={words.conflictsOf(path ?? "")} onKeyDown={press}>
      <header className="du-developer-toolbar">
        <div className="du-developer-title">
          <Icon name="merge" size="md" />
          {path && <span className="du-developer-path" title={path}><span>{splitPath(path).folder}</span><strong>{splitPath(path).name}</strong></span>}
          <span className="du-developer-meta" role="status">{result.remaining ? words.conflictsLeft(result.remaining, conflicts.length) : words.allChosen}</span>
        </div>
        <div className="du-developer-tools">
          <Segments size="sm" label={words.conflictView} value={view} onChange={setView} options={[{ value: "conflicts", label: words.conflicts }, { value: "result", label: words.result }]} />
          <MenuButton
            label={words.more}
            entries={[
              { id: "ours", label: words.allOurs, onSelect: () => setChoices(Object.fromEntries(conflicts.map((part) => [part.id, "ours" as const]))) },
              { id: "theirs", label: words.allTheirs, onSelect: () => setChoices(Object.fromEntries(conflicts.map((part) => [part.id, "theirs" as const]))) },
              { type: "separator" },
              { id: "reset", label: words.startOver, icon: "undo", disabled: !chosen, onSelect: () => setChoices({}) },
            ]}
          />
          {onResolve && (
            <Button size="sm" variant="solid" busy={busy} disabled={result.remaining > 0} onClick={() => void run(() => onResolve(result.text))}>{words.finish}</Button>
          )}
        </div>
      </header>
      {error && <div className="du-developer-notice" data-tone="danger" role="alert">{error}</div>}
      {view === "result" ? <CodeView className="du-developer-conflict-result" variant="bare" value={result.text} path={path} language={language} size={size} /> : (
        <div ref={root} className="du-developer-scroller du-developer-conflict-list">
          {parts.map((part, index) => part.kind === "text" ? (
            <Between key={part.id} lines={part.lines} line={part.line} context={context} first={index === 0} last={index === parts.length - 1} language={language} />
          ) : (
            <ConflictCard
              key={part.id} part={part} index={conflicts.indexOf(part)} count={conflicts.length} choice={choices[part.id]} current={conflicts[at] === part}
              language={language} onSelect={(choice) => choose(part, choice)} onFocus={() => setAt(conflicts.indexOf(part))}
            />
          ))}
        </div>
      )}
    </section>
  );
}

function Lines({ lines, language, from, empty }: { lines: readonly string[]; language: string; from?: number; empty: string }) {
  const tokens = useMemo<(readonly Token[])[]>(() => highlightLines(lines, language), [lines, language]);
  if (!lines.length) return <p className="du-developer-conflict-empty">{empty}</p>;
  return (
    <div className="du-developer-conflict-lines">
      {lines.map((line, index) => (
        <div key={index}>
          {from !== undefined && <span className="du-developer-number" aria-hidden="true">{from + index}</span>}
          <LineText text={line} tokens={tokens[index]} />
        </div>
      ))}
    </div>
  );
}

function Between({ lines, line, context, first, last, language }: {
  lines: readonly string[]; line: number; context: number; first: boolean; last: boolean; language: string;
}) {
  const words = useWords();
  const [open, setOpen] = useState(false);
  const head = first ? 0 : context;
  const tail = last ? 0 : context;
  const hidden = lines.length - head - tail;
  const top = useMemo(() => lines.slice(0, head), [lines, head]);
  const bottom = useMemo(() => lines.slice(lines.length - tail), [lines, tail]);
  if (open || hidden < 3) return <Lines lines={lines} from={line} language={language} empty="" />;
  return (
    <>
      {head > 0 && <Lines lines={top} from={line} language={language} empty="" />}
      <button type="button" className="du-developer-conflict-gap" onClick={() => setOpen(true)}>{words.hiddenLines(hidden)}</button>
      {tail > 0 && <Lines lines={bottom} from={line + lines.length - tail} language={language} empty="" />}
    </>
  );
}

function ConflictCard({ part, index, count, choice, current, language, onSelect, onFocus }: {
  part: Conflict; index: number; count: number; choice: ConflictChoice | undefined; current: boolean; language: string;
  onSelect: (choice: ConflictChoice | undefined) => void; onFocus: () => void;
}) {
  const words = useWords();
  const [writing, setWriting] = useState<string | null>(null);
  const [base, setBase] = useState(false);
  const kept = choice === undefined ? null : chosenLines(part, choice);
  const name = typeof choice === "object" ? "own" : choice;
  const has = (side: "ours" | "theirs") => name === side || name === "both" || name === "both-reversed";
  const block = (side: "ours" | "theirs", data: ConflictSide, title: string) => (
    <div className="du-developer-conflict-side" data-side={side} data-kept={choice === undefined ? undefined : has(side)}>
      <header>
        <strong>{title}</strong>{data.label && <code title={data.label}>{data.label}</code>}
        <Button size="xs" icon={name === side ? "check" : undefined} aria-pressed={name === side} onClick={() => onSelect(name === side ? undefined : side)}>
          {side === "ours" ? words.keepOurs : words.keepTheirs}
        </Button>
      </header>
      <Lines lines={data.lines} language={language} empty={words.sideRemoved} />
    </div>
  );
  return (
    <article
      className="du-developer-conflict" data-conflict={part.id} data-current={current || undefined} data-chosen={choice !== undefined || undefined}
      tabIndex={-1} aria-label={words.conflictAt(index + 1, count)} onFocus={onFocus} onPointerDown={onFocus}
    >
      <header className="du-developer-conflict-head">
        <strong>{words.conflictAt(index + 1, count)}</strong>
        <span>{words.lineAt(part.line)}</span>
        <span className="du-developer-tools">
          {part.base && <Button size="xs" variant="ghost" aria-pressed={base} onClick={() => setBase(!base)}>{words.showBase}</Button>}
          <Button size="xs" variant="ghost" aria-pressed={name === "both"} onClick={() => onSelect(name === "both" ? "both-reversed" : name === "both-reversed" ? undefined : "both")}>
            {name === "both-reversed" ? words.bothReversed : words.keepBoth}
          </Button>
          <Button size="xs" variant="ghost" icon="edit" onClick={() => setWriting((kept ?? [...part.ours.lines, ...part.theirs.lines]).join("\n"))}>{words.writeOwn}</Button>
        </span>
      </header>
      {writing === null ? (
        <>
          <div className="du-developer-conflict-sides">
            {block("ours", part.ours, words.ours)}
            {block("theirs", part.theirs, words.theirs)}
          </div>
          {base && part.base && <div className="du-developer-conflict-side" data-side="base"><header><strong>{words.base}</strong></header><Lines lines={part.base.lines} language={language} empty={words.sideRemoved} /></div>}
          {kept && (
            <div className="du-developer-conflict-kept">
              <header>
                <Icon name="check" size="sm" /><strong>{name === "own" ? words.ownVersion : words.willKeep}</strong>
                <Button size="xs" variant="ghost" icon="undo" onClick={() => onSelect(undefined)}>{words.takeBack}</Button>
              </header>
              {(name === "own" || name === "both" || name === "both-reversed") && <Lines lines={kept} language={language} empty={words.nothingKept} />}
            </div>
          )}
        </>
      ) : (
        <form
          className="du-developer-conflict-own" onSubmit={(event) => { event.preventDefault(); onSelect({ lines: writing === "" ? [] : splitLines(writing) }); setWriting(null); }}
          onKeyDown={(event) => {
            if (isComposing(event)) return;
            event.stopPropagation();
            if (event.key === "Escape") { event.preventDefault(); setWriting(null); }
            else if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) { event.preventDefault(); event.currentTarget.requestSubmit(); }
          }}
        >
          <textarea autoFocus spellCheck={false} value={writing} rows={Math.min(16, Math.max(4, writing.split("\n").length + 1))} aria-label={words.writeOwn} onChange={(event) => setWriting(event.target.value)} />
          <footer>
            <Button size="xs" variant="ghost" onClick={() => setWriting(null)}>{words.cancel}</Button>
            <Button size="xs" variant="solid" type="submit" shortcut="mod+enter">{words.useThis}</Button>
          </footer>
        </form>
      )}
    </article>
  );
}
