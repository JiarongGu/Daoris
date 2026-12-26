import { useEffect, useRef, useState } from "react";
import { Empty } from "../../foundation/Empty.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { Button } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import type { Awaitable, Origin, Scope } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Meta, scopeIcon, Section } from "../parts/Basics.tsx";
import { TextDiff } from "../../documents/review/TextDiff.tsx";
import { memoryIcon } from "./Library.tsx";
import type { Memory } from "./types.ts";
import "../parts/parts.css";
import "../knowledge/knowledge.css";
import { ChoiceMenu } from "../../navigation/overlay/MenuButton.tsx";
import { Area } from "../../foundation/Input.tsx";
import { ProgressBar } from "../../foundation/Loading.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import "./memory.css";

export interface MemorySuggestion {
  memory: Memory;
  /** 记住它就会取代这一条。 */
  replaces?: Memory;
  /** 与它说法不一致的一条。 */
  conflict?: Memory;
}

export type SuggestionAnswer = { kind: "accept"; text: string; scope: Scope } | { kind: "reject" };

export interface MemoryReviewProps extends RootProps {
  /** 还没答复的。答复后由宿主移走，下一条自然顶上来。 */
  suggestions: readonly MemorySuggestion[];
  /** 可以放到的范围。 */
  scopes?: readonly Scope[];
  onAnswer: (suggestion: MemorySuggestion, answer: SuggestionAnswer) => Awaitable;
  onAcceptAll?: (suggestions: MemorySuggestion[]) => Awaitable;
  /** 撤销上一条答复。 */
  onUndo?: () => Awaitable;
  onOpenOrigin?: (origin: Origin) => void;
}

const keyOf = (scope: Scope) => `${scope.kind}:${scope.id ?? ""}`;

/** 逐条看智能体新学到的。每条一步答完，键盘 A、E、R 就够；答错了 Z 撤回。 */
export function MemoryReview({ suggestions, scopes = [], onAnswer, onAcceptAll, onUndo, onOpenOrigin, className,  }: MemoryReviewProps) {
  const { review: w, memory: m, common } = useContextWords();
  const [skipped, setSkipped] = useState<readonly string[]>([]);
  const [draft, setDraft] = useState<{ id: string; text?: string; scope?: string }>({ id: "" });
  const [tally, setTally] = useState({ accepted: 0, rejected: 0 });
  const [last, setLast] = useState<"accepted" | "rejected">();
  const box = useRef<HTMLDivElement>(null);
  const task = useTask();
  const queue = [...suggestions].sort((a, b) => skipped.indexOf(a.memory.id) - skipped.indexOf(b.memory.id));
  const now = queue[0];
  const own = now && draft.id === now.memory.id ? draft : undefined;
  const editing = own?.text !== undefined;
  const text = own?.text ?? now?.memory.text ?? "";
  const options = now ? [now.memory.scope, ...scopes.filter((scope) => keyOf(scope) !== keyOf(now.memory.scope))] : [];
  const scope = options.find((each) => keyOf(each) === own?.scope) ?? now?.memory.scope;
  const total = tally.accepted + tally.rejected + suggestions.length;

  // 换到下一条后焦点留在这里，可以一路按下去
  const current = now?.memory.id;
  const before = useRef(current);
  useEffect(() => {
    if (before.current !== current && before.current !== undefined && (document.activeElement === document.body || box.current?.contains(document.activeElement))) box.current?.focus({ preventScroll: true });
    before.current = current;
  }, [current]);

  const answer = (kind: "accept" | "reject") => {
    if (!now || !scope || (kind === "accept" && !text.trim())) return;
    void task.run(() => onAnswer(now, kind === "accept" ? { kind, text: text.trim(), scope } : { kind })).then((done) => {
      if (!done) return;
      const as = kind === "accept" ? "accepted" : "rejected";
      setTally((old) => ({ ...old, [as]: old[as] + 1 }));
      setLast(as);
    });
  };
  const undo = () => {
    if (!onUndo || !last) return;
    void task.run(onUndo).then((done) => { if (done) { setTally((old) => ({ ...old, [last]: old[last] - 1 })); setLast(undefined); } });
  };
  return (
    <Section className={className} title={w.title} description={w.hint} actions={(
      <>
        {onUndo && last && <Button size="sm" variant="ghost" icon="undo" onClick={undo}>{w.undo}</Button>}
        {onAcceptAll && suggestions.length > 1 && <Button size="sm" variant="ghost" icon="checkAll" action={() => task.run(() => onAcceptAll(queue)).then((done) => { if (done) { setTally((old) => ({ ...old, accepted: old.accepted + queue.length })); setLast(undefined); } })}>{w.acceptAll}</Button>}
      </>
    )}>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {!now || !scope ? (total > 0 ? <Empty art={<Icon name="success" size="xl" />} title={w.done} description={w.doneHint(tally.accepted, tally.rejected)} /> : <Empty art={<Icon name="bulb" size="xl" />} title={w.empty} description={w.emptyHint} />) : (
        <div ref={box} tabIndex={-1} role="group" aria-label={now.memory.text} className="du-context-panel du-context-review"
          onKeyDown={(event) => {
            if (isComposing(event)) return;
            if (editing) {
              if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) { event.preventDefault(); answer("accept"); }
              if (event.key === "Escape") { event.stopPropagation(); setDraft({ id: now.memory.id, scope: own?.scope }); box.current?.focus(); }
              return;
            }
            if (event.ctrlKey || event.metaKey || event.altKey) return;
            const act = { a: () => answer("accept"), r: () => answer("reject"), e: () => setDraft({ id: now.memory.id, scope: own?.scope, text: now.memory.text }), z: undo }[event.key.toLowerCase()];
            if (act) { event.preventDefault(); act(); }
          }}>
          <div className="du-context-review-top"><ProgressBar size="sm" max={1} label={w.title} value={(total - suggestions.length) / total} /><span className="du-context-count">{w.progress(total - suggestions.length, total)}</span></div>
          <div key={now.memory.id} className="du-context-review-card">
            <div className="du-context-row du-context-wrap"><Badge icon={memoryIcon[now.memory.kind]}>{m.kinds[now.memory.kind]}</Badge>{now.memory.trust && <span className="du-context-note">{m.trust[now.memory.trust]}</span>}</div>
            {editing ? <Area autoFocus aria-label={w.edit} value={text} minRows={2} onChange={(next) => setDraft({ id: now.memory.id, scope: own?.scope, text: next })} />
              : now.replaces ? <div className="du-context-review-text"><TextDiff before={now.replaces.text} after={now.memory.text} /></div>
                : <p className="du-context-review-text">{now.memory.text}</p>}
            {now.replaces && <Meta><span>{w.similarTo}</span>{now.replaces.by && <ActorName actor={now.replaces.by} />}{now.replaces.updatedAt !== undefined && <Timestamp at={now.replaces.updatedAt} />}</Meta>}
            {now.conflict && <Callout size="sm" tone="warning" title={w.conflictWith}>{now.conflict.text}</Callout>}
            {now.memory.reason && <p className="du-context-note">{w.because}{now.memory.reason}</p>}
            {now.memory.origin && (
              <figure>
                {now.memory.origin.quote && <blockquote className="du-context-quote">{now.memory.origin.quote}</blockquote>}
                <Meta>{onOpenOrigin ? <button type="button" className="du-context-link" onClick={() => onOpenOrigin(now.memory.origin!)}>{now.memory.origin.title}</button> : <span>{now.memory.origin.title}</span>}{now.memory.by && <ActorName actor={now.memory.by} />}{now.memory.origin.at !== undefined && <Timestamp at={now.memory.origin.at} />}</Meta>
              </figure>
            )}
          </div>
          <footer className="du-context-review-foot">
            {options.length > 1
              ? <ChoiceMenu label={common.scope[scope.kind]} variant="ghost" value={keyOf(scope)} onChange={(next) => setDraft({ ...own, id: now.memory.id, scope: next })} options={options.map((each) => ({ value: keyOf(each), label: each.label ?? common.scope[each.kind], description: each.label && common.scope[each.kind], icon: scopeIcon[each.kind] }))} />
              : <Badge icon={scopeIcon[scope.kind]}>{scope.label ?? common.scope[scope.kind]}</Badge>}
            <span className="du-context-grow" />
            {suggestions.length > 1 && !editing && <Button variant="ghost" onClick={() => setSkipped([...skipped.filter((each) => each !== now.memory.id), now.memory.id])}>{w.later}</Button>}
            {!editing && <Button variant="ghost" icon="edit" onClick={() => setDraft({ id: now.memory.id, scope: own?.scope, text: now.memory.text })}>{w.edit}</Button>}
            {editing && <Button variant="ghost" onClick={() => setDraft({ id: now.memory.id, scope: own?.scope })}>{common.cancel}</Button>}
            {!editing && <Button onClick={() => answer("reject")} disabled={task.pending}>{w.reject}</Button>}
            <Button variant="solid" icon="check" busy={task.pending} disabled={!text.trim()} onClick={() => answer("accept")}>{w.accept}</Button>
          </footer>
        </div>
      )}
      {now && <p className="du-context-field-hint du-context-keys">{w.keys}</p>}
    </Section>
  );
}

export interface MemoryNoticeProps extends RootProps {
  kind: "saved" | "updated" | "withdrawn";
  text: string;
  scope?: Scope;
  onView?: () => void;
  onUndo?: () => Awaitable;
}

/** 对话里的一行：刚记住了什么。不打断人，当场就能撤销。 */
export function MemoryNotice({ kind, text, scope, onView, onUndo, className, style, ref }: MemoryNoticeProps) {
  const { review: w, common } = useContextWords();
  const task = useTask();
  return (
    <div style={style} ref={ref} role="status" className={cx("du-context", "du-context-noted", className)}>
      <Icon name={kind === "withdrawn" ? "ban" : "bookmark"} size="sm" />
      <span className="du-context-strong">{w.noted[kind]}</span>
      <span className="du-context-grow du-context-clip" title={text}>{task.error ?? text}</span>
      {scope && <span className="du-context-faint">{scope.label ?? common.scope[scope.kind]}</span>}
      {onView && <Button size="xs" variant="ghost" onClick={onView}>{w.view}</Button>}
      {onUndo && <Button size="xs" variant="ghost" action={() => task.run(onUndo)}>{common.undo}</Button>}
    </div>
  );
}
