import type { RootProps } from "../foundation/utils.ts";
import { useFileWords, type FileWords } from "./words.ts";
import { Input } from "../foundation/input.tsx";
import { useId, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import "./base.css";
import "./transfer.css";
import { checkName, formatBytes, formatFullTime, formatWhen, inferKind, toDate, uniqueName } from "./format.ts";
import { FileGlyph, FileName, FileThumb } from "./glyph.tsx";
import { composing, cx, useControlled, useNow } from "./hooks.ts";
import type { FileKind, FileTime } from "./types.ts";

export type ConflictAction = "replace" | "keep-both" | "skip" | "merge";

/** 撞名的一方。知道什么写什么。 */
export interface ConflictSide {
  size?: number;
  modifiedAt?: FileTime;
  /** 文件夹里有几项。 */
  count?: number;
  width?: number;
  height?: number;
  by?: string;
  where?: string;
  thumbnail?: string;
  cover?: ReactNode;
}

export interface FileConflict {
  id: string;
  name: string;
  kind?: FileKind;
  /** 正要放进来的。 */
  incoming: ConflictSide;
  /** 已经在那里的。 */
  existing: ConflictSide;
  /** 应用比对过，内容一样。 */
  identical?: boolean;
  /** 能选哪几种。不写时文件是替换、都留、跳过，文件夹是合并、都留、跳过。 */
  actions?: readonly ConflictAction[];
}

export interface ConflictDecision {
  action: ConflictAction;
  /** 都留时，新来的叫什么。 */
  name?: string;
}

export type ConflictDecisions = Readonly<Record<string, ConflictDecision>>;

export interface ConflictResolverProps extends RootProps<HTMLElement> {
  conflicts: readonly FileConflict[];
  /** 目标位置的名字。 */
  destination: string;
  /** 目标位置已有的全部名字，用来起不重复的新名字。 */
  taken?: readonly string[];
  decisions?: ConflictDecisions;
  defaultDecisions?: ConflictDecisions;
  onDecisionsChange?: (decisions: ConflictDecisions) => void;
  onConfirm: (decisions: ConflictDecisions) => void;
  onCancel?: () => void;
  busy?: boolean;
  now?: FileTime;
}

const words = (w: FileWords): Record<ConflictAction, { title: string; text: string; done: string }> => ({
  replace: { title: w.useNew, text: w.useNewNote, done: w.replace },
  "keep-both": { title: w.keepBoth, text: w.keepBothNote, done: w.keepAll },
  skip: { title: w.keepOld, text: w.keepOldNote, done: w.skip },
  merge: { title: w.mergeInto, text: w.mergeNote, done: w.merge },
});

const kindFor = (conflict: FileConflict) => conflict.kind ?? inferKind(conflict.name);
const actionsFor = (conflict: FileConflict): readonly ConflictAction[] => conflict.actions ?? (kindFor(conflict) === "folder" ? ["merge", "keep-both", "skip"] : ["replace", "keep-both", "skip"]);
const newer = (a: ConflictSide, b: ConflictSide) => (toDate(a.modifiedAt)?.getTime() ?? 0) > (toDate(b.modifiedAt)?.getTime() ?? 0);

/** 同名冲突：左边逐个过，右边把两份摆在一起比。全部定下来才能继续，不会替人默认选。 */
export function ConflictResolver(props: ConflictResolverProps) {
  const w = useFileWords();
  const { conflicts, destination, taken = [], onConfirm, onCancel, busy, className } = props;
  const [decisions, setDecisions] = useControlled<ConflictDecisions>(props.decisions, props.defaultDecisions ?? {}, props.onDecisionsChange);
  const [at, setAt] = useState(0);
  const now = useNow(props.now);
  const list = useRef<HTMLUListElement>(null);
  const choices = useRef<HTMLDivElement>(null);
  const id = useId();
  const index = Math.min(at, conflicts.length - 1);
  const conflict = conflicts[index];
  if (!conflict) return null;

  const decision = decisions[conflict.id];
  const open = conflicts.filter((one) => decisions[one.id] === undefined);
  /* 已经被别的“都留”占用的新名字也算有了。 */
  const usedNames = (except: string, among: ConflictDecisions) => [...taken, ...conflicts.map((one) => one.name), ...Object.entries(among).flatMap(([other, one]) => (other !== except && one.action === "keep-both" && one.name ? [one.name] : []))];
  const problemOf = (one: FileConflict) => {
    const made = decisions[one.id];
    return made?.action === "keep-both" ? checkName(w, made.name ?? "", usedNames(one.id, decisions)) : null;
  };
  const wrong = conflicts.filter((one) => problemOf(one) !== null);

  const decided = (one: FileConflict, action: ConflictAction, among: ConflictDecisions): ConflictDecision => (action === "keep-both" ? { action, name: uniqueName(one.name, usedNames(one.id, among)) } : { action });

  const choose = (action: ConflictAction, advance = false) => {
    const next = { ...decisions, [conflict.id]: decision?.action === action ? decision : decided(conflict, action, decisions) };
    setDecisions(next);
    if (!advance) return;
    const following = [...conflicts.slice(index + 1), ...conflicts.slice(0, index)].find((one) => next[one.id] === undefined);
    if (following) setAt(conflicts.indexOf(following));
  };

  /* 批量只动还没定的；都定过了，就全部按新规则重来。 */
  const targets = open.length > 0 ? open : conflicts;
  const applyAll = (rule: (one: FileConflict) => ConflictAction | null) => {
    let next: ConflictDecisions = decisions;
    for (const one of targets) {
      const action = rule(one);
      if (action !== null && actionsFor(one).includes(action)) next = { ...next, [one.id]: decided(one, action, next) };
    }
    setDecisions(next);
  };
  const identical = targets.filter((one) => one.identical).length;

  const tally = (["replace", "merge", "keep-both", "skip"] as const)
    .map((action) => [words(w)[action].done, conflicts.filter((one) => decisions[one.id]?.action === action).length] as const)
    .filter(([, count]) => count > 0)
    .map(([word, count]) => `${word} ${count}`)
    .join("，");

  const onKeyDown = (event: KeyboardEvent) => {
    if (composing(event) || (event.target as Element).closest("input")) return;
    const number = Number(event.key);
    const action = number >= 1 ? actionsFor(conflict)[number - 1] : undefined;
    if (action && !busy && !event.ctrlKey && !event.metaKey && !event.altKey) {
      event.preventDefault();
      choose(action, true);
    }
  };

  const go = (to: number) => {
    const next = Math.max(0, Math.min(conflicts.length - 1, to));
    setAt(next);
    const element = list.current?.querySelectorAll<HTMLElement>("[role=option]")[next];
    element?.focus({ preventScroll: true });
    element?.scrollIntoView({ block: "nearest" });
  };

  const kind = kindFor(conflict);
  const side = (which: "incoming" | "existing") => {
    const mine = conflict[which];
    const other = conflict[which === "incoming" ? "existing" : "incoming"];
    const kept = !decision ? undefined : decision.action === "keep-both" || decision.action === "merge" ? "yes" : (decision.action === "replace") === (which === "incoming") ? "yes" : "no";
    const later = newer(mine, other);
    const larger = (mine.size ?? 0) > (other.size ?? 0);
    return (
      <div className="du-files-clash-side" data-kept={kept}>
        <FileThumb entry={{ name: conflict.name, kind, thumbnail: mine.thumbnail, cover: mine.cover }} glyphSize={64} fit="contain" />
        <h3>
          {which === "incoming" ? w.incoming : w.existing}
          {later && !conflict.identical && <em>{w.newer}</em>}
        </h3>
        <dl>
          {mine.modifiedAt !== undefined && (
            <>
              <dt>{w.changed}</dt>
              <dd data-more={later || undefined} title={formatFullTime(w, mine.modifiedAt)}>
                {formatWhen(w, mine.modifiedAt, now)}
              </dd>
            </>
          )}
          {mine.size !== undefined && (
            <>
              <dt>{w.size}</dt>
              <dd data-more={larger || undefined} title={w.bytes(mine.size.toLocaleString("zh-Hans"))}>
                {formatBytes(mine.size)}
              </dd>
            </>
          )}
          {mine.count !== undefined && (
            <>
              <dt>{w.contents}</dt>
              <dd>{mine.count}{" "}{w.items}</dd>
            </>
          )}
          {mine.width !== undefined && mine.height !== undefined && (
            <>
              <dt>{w.dimensions}</dt>
              <dd>
                {mine.width} × {mine.height}
              </dd>
            </>
          )}
          {mine.by && (
            <>
              <dt>{w.changedBy}</dt>
              <dd>{mine.by}</dd>
            </>
          )}
          {mine.where && (
            <>
              <dt>{w.cameFrom}</dt>
              <dd title={mine.where}>{mine.where}</dd>
            </>
          )}
        </dl>
      </div>
    );
  };

  const options = actionsFor(conflict);
  const problem = problemOf(conflict);
  return (
    <section style={props.style} ref={props.ref} aria-labelledby={`${id}-title`} className={cx("du-files-root du-files-clash", className)} onKeyDown={onKeyDown}>
      <header className="du-files-clash-head">
        <h2 id={`${id}-title`}>{conflicts.length === 1 ? w.oneExists(destination) : w.manyExist(destination, conflicts.length)}</h2>
        <p>{open.length === 0 ? w.allDecided : conflicts.length === 1 ? w.pickOne : w.stillOpen(open.length)}</p>
      </header>
      {conflicts.length > 1 && (
        <div className="du-files-clash-rules" role="group" aria-label={w.together}>
          <span>{open.length > 0 && open.length < conflicts.length ? w.forOpen : w.forAll}</span>
          {identical > 0 && (
            <Button size="sm" disabled={busy} onClick={() => applyAll((one) => (one.identical ? "skip" : null))}>
              {w.skipSame(identical)}
            </Button>
          )}
          <Button size="sm" disabled={busy} onClick={() => applyAll((one) => (kindFor(one) === "folder" ? "merge" : newer(one.incoming, one.existing) ? "replace" : "skip"))}>
            {w.keepNewer}
          </Button>
          <Button size="sm" disabled={busy} onClick={() => applyAll(() => "keep-both")}>
            {w.keepBoth}
          </Button>
          <Button size="sm" disabled={busy} onClick={() => applyAll(() => "skip")}>
            {w.keepOld}
          </Button>
        </div>
      )}
      <div className="du-files-clash-body" data-single={conflicts.length === 1 || undefined}>
        {conflicts.length > 1 && (
          <ul
            ref={list}
            role="listbox"
            aria-label={w.sameNames}
            className="du-files-clash-list"
            onKeyDown={(event) => {
              const to = { ArrowDown: index + 1, ArrowUp: index - 1, Home: 0, End: conflicts.length - 1 }[event.key as "ArrowDown"];
              if (to !== undefined) {
                event.preventDefault();
                go(to);
              } else if (event.key === "ArrowRight" || event.key === "Enter") {
                event.preventDefault();
                choices.current?.querySelector<HTMLElement>("[role=radio][tabindex='0']")?.focus();
              }
            }}
          >
            {conflicts.map((one, position) => {
              const made = decisions[one.id];
              const bad = problemOf(one) !== null;
              return (
                <li key={one.id} role="option" aria-selected={position === index} tabIndex={position === index ? 0 : -1} className="du-files-clash-item" onClick={() => go(position)}>
                  <FileGlyph kind={kindFor(one)} size={20} />
                  <div>
                    <FileName name={one.name} />
                    <small data-set={made !== undefined || undefined}>{bad ? w.badNewName : made ? (made.action === "keep-both" ? w.bothNewIs(made.name) : words(w)[made.action].title) : one.identical ? w.sameOpen : w.open}</small>
                  </div>
                  {made && !bad ? <Icon name="check" size="sm" /> : <span className="du-files-dot" aria-hidden="true" />}
                </li>
              );
            })}
          </ul>
        )}
        <div className="du-files-clash-one">
          {conflicts.length > 1 && (
            <p className="du-files-clash-name">
              <FileName name={conflict.name} />
              <span className="du-files-num">
                {index + 1} / {conflicts.length}
              </span>
            </p>
          )}
          {conflict.identical && (
            <p className="du-files-clash-same">
              <Icon name="check" />
              {w.identical}
            </p>
          )}
          <div className="du-files-clash-pair">
            {side("existing")}
            {side("incoming")}
          </div>
          <div
            ref={choices}
            role="radiogroup"
            aria-label={w.whatWith(conflict.name)}
            className="du-files-clash-choices"
            onKeyDown={(event) => {
              const step = event.key === "ArrowDown" || event.key === "ArrowRight" ? 1 : event.key === "ArrowUp" || event.key === "ArrowLeft" ? -1 : 0;
              if (step === 0 || (event.target as Element).closest("input")) return;
              event.preventDefault();
              const from = decision ? options.indexOf(decision.action) : step > 0 ? -1 : 0;
              const to = (from + step + options.length) % options.length;
              const action = options[to];
              if (action) choose(action);
              choices.current?.querySelectorAll<HTMLElement>("[role=radio]")[to]?.focus();
            }}
          >
            {options.map((action, position) => (
              <button
                key={action}
                type="button"
                role="radio"
                aria-checked={decision?.action === action}
                tabIndex={decision ? (decision.action === action ? 0 : -1) : position === 0 ? 0 : -1}
                disabled={busy}
                className="du-files-clash-choice"
                onClick={() => choose(action)}
              >
                <span className="du-files-clash-radio" aria-hidden="true" />
                <div>
                  <strong>{words(w)[action].title}</strong>
                  <p>{words(w)[action].text}</p>
                </div>
                <kbd aria-hidden="true">{position + 1}</kbd>
              </button>
            ))}
            {decision?.action === "keep-both" && (
              <div className="du-files-clash-rename">
                <Input
                  aria-label={w.newIsCalled}
                  aria-invalid={problem !== null}
                  aria-describedby={problem ? `${id}-problem` : undefined}
                  value={decision.name ?? ""}
                  spellCheck={false}
                  disabled={busy}
                  onChange={(next) => setDecisions({ ...decisions, [conflict.id]: { action: "keep-both", name: next } })}
                />
                {problem && (
                  <p id={`${id}-problem`} role="alert">
                    {problem}
                  </p>
                )}
              </div>
            )}
          </div>
        </div>
      </div>
      <footer className="du-files-clash-foot">
        <p role="status">{wrong.length > 0 ? w.badNameFor(wrong[0]?.name) : tally || w.someOpen}</p>
        {onCancel && (
          <Button onClick={onCancel} disabled={busy}>
            {w.leaveOut}
          </Button>
        )}
        <Button variant="solid" busy={busy} disabled={open.length > 0 || wrong.length > 0} onClick={() => onConfirm(decisions)}>
          {busy ? w.working : w.goOn}
        </Button>
      </footer>
    </section>
  );
}
