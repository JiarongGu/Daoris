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

export interface ConflictResolverProps {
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
  className?: string;
}

const words: Record<ConflictAction, { title: string; text: string; done: string }> = {
  replace: { title: "用新来的替换", text: "原来的会进回收处，之后还能找回", done: "替换" },
  "keep-both": { title: "两份都留", text: "新来的换个名字放进去", done: "都留" },
  skip: { title: "留原来的", text: "新来的这份不放进去", done: "跳过" },
  merge: { title: "合并到一起", text: "里面再有同名的，会接着问", done: "合并" },
};

const kindFor = (conflict: FileConflict) => conflict.kind ?? inferKind(conflict.name);
const actionsFor = (conflict: FileConflict): readonly ConflictAction[] => conflict.actions ?? (kindFor(conflict) === "folder" ? ["merge", "keep-both", "skip"] : ["replace", "keep-both", "skip"]);
const newer = (a: ConflictSide, b: ConflictSide) => (toDate(a.modifiedAt)?.getTime() ?? 0) > (toDate(b.modifiedAt)?.getTime() ?? 0);

/** 同名冲突：左边逐个过，右边把两份摆在一起比。全部定下来才能继续，不会替人默认选。 */
export function ConflictResolver(props: ConflictResolverProps) {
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
    return made?.action === "keep-both" ? checkName(made.name ?? "", usedNames(one.id, decisions)) : null;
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
    .map((action) => [words[action].done, conflicts.filter((one) => decisions[one.id]?.action === action).length] as const)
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
          {which === "incoming" ? "新来的" : "原来的"}
          {later && !conflict.identical && <em>较新</em>}
        </h3>
        <dl>
          {mine.modifiedAt !== undefined && (
            <>
              <dt>修改</dt>
              <dd data-more={later || undefined} title={formatFullTime(mine.modifiedAt)}>
                {formatWhen(mine.modifiedAt, now)}
              </dd>
            </>
          )}
          {mine.size !== undefined && (
            <>
              <dt>大小</dt>
              <dd data-more={larger || undefined} title={`${mine.size.toLocaleString("zh-Hans")} 字节`}>
                {formatBytes(mine.size)}
              </dd>
            </>
          )}
          {mine.count !== undefined && (
            <>
              <dt>内容</dt>
              <dd>{mine.count} 项</dd>
            </>
          )}
          {mine.width !== undefined && mine.height !== undefined && (
            <>
              <dt>尺寸</dt>
              <dd>
                {mine.width} × {mine.height}
              </dd>
            </>
          )}
          {mine.by && (
            <>
              <dt>谁改的</dt>
              <dd>{mine.by}</dd>
            </>
          )}
          {mine.where && (
            <>
              <dt>来自</dt>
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
    <section aria-labelledby={`${id}-title`} className={cx("du-files-root du-files-clash", className)} onKeyDown={onKeyDown}>
      <header className="du-files-clash-head">
        <h2 id={`${id}-title`}>{conflicts.length === 1 ? `“${destination}”里已经有同名的了` : `“${destination}”里有 ${conflicts.length} 个同名的`}</h2>
        <p>{open.length === 0 ? "都定好了，可以继续。" : conflicts.length === 1 ? "选一种处理办法。" : `还有 ${open.length} 个没定。按 1、2、3 选，会自动跳到下一个。`}</p>
      </header>
      {conflicts.length > 1 && (
        <div className="du-files-clash-rules" role="group" aria-label="一起处理">
          <span>{open.length > 0 && open.length < conflicts.length ? "没定的都：" : "全部："}</span>
          {identical > 0 && (
            <Button size="sm" disabled={busy} onClick={() => applyAll((one) => (one.identical ? "skip" : null))}>
              内容一样的跳过（{identical}）
            </Button>
          )}
          <Button size="sm" disabled={busy} onClick={() => applyAll((one) => (kindFor(one) === "folder" ? "merge" : newer(one.incoming, one.existing) ? "replace" : "skip"))}>
            留较新的
          </Button>
          <Button size="sm" disabled={busy} onClick={() => applyAll(() => "keep-both")}>
            两份都留
          </Button>
          <Button size="sm" disabled={busy} onClick={() => applyAll(() => "skip")}>
            留原来的
          </Button>
        </div>
      )}
      <div className="du-files-clash-body" data-single={conflicts.length === 1 || undefined}>
        {conflicts.length > 1 && (
          <ul
            ref={list}
            role="listbox"
            aria-label="同名的文件"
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
                    <small data-set={made !== undefined || undefined}>{bad ? "新名字不能用" : made ? (made.action === "keep-both" ? `都留，新的叫 ${made.name}` : words[made.action].title) : one.identical ? "内容一样，还没定" : "还没定"}</small>
                  </div>
                  {made && !bad ? <Icon name="check" size={14} /> : <span className="du-files-dot" aria-hidden="true" />}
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
              两份内容一模一样，留原来的就行。
            </p>
          )}
          <div className="du-files-clash-pair">
            {side("existing")}
            {side("incoming")}
          </div>
          <div
            ref={choices}
            role="radiogroup"
            aria-label={`怎么处理“${conflict.name}”`}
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
                  <strong>{words[action].title}</strong>
                  <p>{words[action].text}</p>
                </div>
                <kbd aria-hidden="true">{position + 1}</kbd>
              </button>
            ))}
            {decision?.action === "keep-both" && (
              <div className="du-files-clash-rename">
                <input
                  className="du-files-input"
                  aria-label="新来的这份叫什么"
                  aria-invalid={problem !== null}
                  aria-describedby={problem ? `${id}-problem` : undefined}
                  value={decision.name ?? ""}
                  spellCheck={false}
                  disabled={busy}
                  onChange={(event) => setDecisions({ ...decisions, [conflict.id]: { action: "keep-both", name: event.target.value } })}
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
        <p role="status">{wrong.length > 0 ? `“${wrong[0]?.name}”的新名字不能用` : tally || "还没有定下来的"}</p>
        {onCancel && (
          <Button onClick={onCancel} disabled={busy}>
            都不放了
          </Button>
        )}
        <Button variant="solid" busy={busy} disabled={open.length > 0 || wrong.length > 0} onClick={() => onConfirm(decisions)}>
          {busy ? "正在处理" : "继续"}
        </Button>
      </footer>
    </section>
  );
}
