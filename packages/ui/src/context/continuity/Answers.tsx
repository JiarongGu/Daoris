import { useId, useState, type CSSProperties } from "react";
import { Empty } from "../../foundation/Empty.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { Button } from "../../foundation/Button.tsx";
import { useRoving } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { matches } from "../core/text.ts";
import { toTime } from "../core/time.ts";
import type { Actor, Awaitable, Origin } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Meta, originIcon, ScopeTag, Section } from "../parts/Basics.tsx";
import type { Claim, ConflictAnswer, PastAnswer, StandingAnswer } from "./types.ts";
import "../parts/parts.css";
import "./continuity.css";
import { Checkbox } from "../../forms/choice/Choice.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { Area, Input } from "../../foundation/Input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import "../projects/projects.css";

export interface StatementConflictProps extends RootProps {
  /** 两种或更多说法。 */
  claims: readonly Claim[];
  /** 建议以哪个为准，以及理由。建议不会自动选上。 */
  suggestion?: { id: string; reason: string };
  /** 用过不同说法的工作数。 */
  affected?: number;
  onSettle: (answer: ConflictAnswer) => Awaitable;
  onLater?: () => void;
  onOpenOrigin?: (origin: Origin, claim: Claim) => void;
}

const letter = (at: number) => String.fromCharCode(65 + at);

/** 几种说法不一致时请人定一个。可以选一个、写清各自的场合，或者重新写；数字键直接选。 */
export function StatementConflict({ claims, suggestion, affected, onSettle, onLater, onOpenOrigin, className,  }: StatementConflictProps) {
  const { conflicts: w } = useContextWords();
  const [choice, setChoice] = useState<string>();
  const [when, setWhen] = useState<Record<string, string>>({});
  const [text, setText] = useState("");
  const [reason, setReason] = useState("");
  const task = useTask();
  const group = useId();
  const values = [...claims.map((claim) => claim.id), "@both", "@write"];
  const roving = useRoving({ selector: "[role='radio']", orientation: "both", onMove: (node) => setChoice(node.dataset.value) });
  const latest = [...claims].sort((a, b) => toTime(b.at) - toTime(a.at))[0];
  const picked = claims.find((claim) => claim.id === choice);
  const ready = picked || (choice === "@both" && claims.every((claim) => when[claim.id]?.trim())) || (choice === "@write" && text.trim());
  const settle = () => {
    if (!ready || !choice) return;
    const why = reason.trim();
    void task.run(() => onSettle(picked ? { kind: "pick", id: picked.id, reason: why } : choice === "@both" ? { kind: "both", when, reason: why } : { kind: "write", text: text.trim(), reason: why }));
  };
  const tab = (value: string) => (choice === value || (!choice && value === values[0]) ? 0 : -1);
  return (
    <Section className={className} title={w.title} description={w.hint}>
      <div className="du-context-stack" onKeyDown={(event) => {
        if (isComposing(event)) return;
        if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) { event.preventDefault(); settle(); return; }
        if (event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement || event.ctrlKey || event.metaKey || event.altKey) return;
        const value = /^[1-9]$/u.test(event.key) ? values[Number(event.key) - 1] : undefined;
        if (value) { event.preventDefault(); setChoice(value); event.currentTarget.querySelector<HTMLElement>(`[data-value="${CSS.escape(value)}"]`)?.focus(); }
      }}>
        <div role="radiogroup" aria-label={w.choose} className="du-context-claims" style={{ "--_n": Math.min(claims.length, 3) } as CSSProperties} onKeyDown={roving}>
          {claims.map((claim, at) => (
            <div key={claim.id} className="du-context-claim du-context-hit" data-on={choice === claim.id || undefined}>
              <div className="du-context-row du-context-wrap">
                <button type="button" role="radio" aria-checked={choice === claim.id} aria-describedby={`${group}-${at}`} aria-label={`${letter(at)}，${w.pick}`} data-value={claim.id} tabIndex={tab(claim.id)} className="du-context-cover du-context-claim-letter" onClick={() => setChoice(claim.id)}>{letter(at)}</button>
                {claims.length > 1 && claim === latest && claim.at !== undefined && <Badge>{w.newer}</Badge>}
                {claim.stated && <Badge tone="success" icon="person">{w.stated}</Badge>}
                {suggestion?.id === claim.id && <Badge tone="accent" icon="sparkle">{w.suggest}</Badge>}
              </div>
              <p id={`${group}-${at}`} className="du-context-claim-text">{claim.text}</p>
              {claim.origin?.quote && <blockquote className="du-context-quote">{claim.origin.quote}</blockquote>}
              <Meta>
                {claim.by && <ActorName actor={claim.by} />}{claim.at !== undefined && <Timestamp at={claim.at} />}{claim.scope && <ScopeTag scope={claim.scope} />}{claim.used !== undefined && <span>{w.used(claim.used)}</span>}
                {claim.origin && (onOpenOrigin && !claim.origin.missing ? <button type="button" className="du-context-link du-context-over" onClick={() => onOpenOrigin(claim.origin!, claim)}><Icon name={originIcon[claim.origin.kind]} size="sm" />{claim.origin.title}</button> : <span>{claim.origin.title}</span>)}
              </Meta>
            </div>
          ))}
          <div className="du-context-claim-others">
            {([["@both", w.both, w.bothHint], ["@write", w.write, undefined]] as const).map(([value, label, hint]) => (
              <button key={value} type="button" role="radio" aria-checked={choice === value} data-value={value} tabIndex={tab(value)} className="du-context-option" onClick={() => setChoice(value)}><span className="du-context-radio" aria-hidden="true" /><span className="du-context-grow"><span>{label}</span>{hint && <span className="du-context-note">{hint}</span>}</span></button>
            ))}
          </div>
        </div>
        {suggestion && !choice && <Callout size="sm" tone="accent" title={`${w.suggest} ${letter(claims.findIndex((claim) => claim.id === suggestion.id))}`}>{suggestion.reason}</Callout>}
        {choice === "@both" && claims.map((claim, at) => <Field key={claim.id} label={w.when(letter(at))} help={claim.text}>{(field) => <Input {...field} autoFocus={at === 0} value={when[claim.id] ?? ""} placeholder={w.whenPlaceholder} onChange={(next) => setWhen({ ...when, [claim.id]: next })} />}</Field>)}
        {choice === "@write" && <Field label={w.writeLabel}>{(field) => <Area {...field} autoFocus value={text} onChange={setText} />}</Field>}
        {choice && <Field label={w.why} optional>{(field) => <Area {...field} minRows={1} maxRows={5} value={reason} onChange={setReason} />}</Field>}
        {picked && <Callout size="sm" tone="success" title={w.result}>{picked.text}</Callout>}
        {affected ? <p className="du-context-note">{w.affected(affected)}</p> : null}
        {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
        <div className="du-context-actions du-context-end">
          {onLater && <Button variant="ghost" onClick={onLater} disabled={task.pending}>{w.later}</Button>}
          <Button variant="solid" disabled={!ready} busy={task.pending} onClick={settle}>{w.settle}</Button>
        </div>
      </div>
    </Section>
  );
}

export interface RepeatQuestionProps extends RootProps<HTMLElement> {
  question: string;
  by?: Actor;
  /** 以前的回答，新的在前。 */
  answers: readonly PastAnswer[];
  /** 智能体为什么还是来问，例如“这次的场地不同”。 */
  why?: string;
  /** always 为真时以后不再问。 */
  onReuse: (answer: PastAnswer, always: boolean) => Awaitable;
  onAnswer: (text: string, always: boolean) => Awaitable;
  onOpenOrigin?: (origin: Origin) => void;
}

/** 同一个问题又来了：先摆出上次的回答，一下就能沿用，也可以让它以后别再问。 */
export function RepeatQuestion({ question, by, answers, why, onReuse, onAnswer, onOpenOrigin, className, style, ref }: RepeatQuestionProps) {
  const { repeats: w, common } = useContextWords();
  const [writing, setWriting] = useState(false);
  const [text, setText] = useState("");
  const [always, setAlways] = useState(false);
  const task = useTask();
  const last = answers[0];
  const differs = new Set(answers.map((answer) => answer.text.trim())).size > 1;
  const answer = () => { if (text.trim()) void task.run(() => onAnswer(text.trim(), always)); };
  return (
    <section style={style} ref={ref} role="group" aria-label={question} className={cx("du-context", "du-context-panel", "du-context-pad", "du-context-stack", className)}>
      <Meta><span>{w.title}</span><span>{w.asked(answers.length)}</span>{by && <span>{w.askedBy}<ActorName actor={by} /></span>}</Meta>
      <h3 className="du-context-question">{question}</h3>
      {why && <p className="du-context-note">{w.why}：{why}</p>}
      {last && !writing && (
        <div className="du-context-past">
          <div className="du-context-row du-context-between"><span className="du-context-label">{w.last}</span><Timestamp at={last.at} className="du-context-faint du-context-small" /></div>
          <p>{last.text}</p>
          {last.origin && onOpenOrigin && <div><button type="button" className="du-context-link du-context-small" onClick={() => onOpenOrigin(last.origin!)}>{last.origin.title}</button></div>}
        </div>
      )}
      {differs && !writing && <Callout size="sm" tone="warning" title={w.differs}>{answers.slice(1).filter((each) => each.text.trim() !== last?.text.trim()).map((each) => <span key={each.id} className="du-context-block">{each.text}<span className="du-context-faint">　<Timestamp at={each.at} /></span></span>)}</Callout>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {writing ? (
        <form className="du-context-stack" onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); answer(); }} onKeyDown={(event) => { if (isComposing(event)) return; if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) { event.preventDefault(); answer(); } if (event.key === "Escape") { event.stopPropagation(); setWriting(false); } }}>
          <Field label={w.answer}>{(field) => <Area {...field} autoFocus value={text} onChange={setText} />}</Field>
          <div className="du-context-row du-context-wrap"><Checkbox size="sm" label={w.rememberNew} checked={always} onChange={setAlways} /><span className="du-context-grow" /><Button size="sm" variant="ghost" onClick={() => setWriting(false)}>{common.cancel}</Button><Button size="sm" type="submit" variant="solid" disabled={!text.trim()} busy={task.pending}>{w.send}</Button></div>
        </form>
      ) : (
        <div className="du-context-actions du-context-end">
          <Button size="sm" variant="ghost" onClick={() => setWriting(true)}>{w.different}</Button>
          {last && <Button size="sm" action={() => task.run(() => onReuse(last, false))}>{w.reuse}</Button>}
          {last && <Button size="sm" variant="solid" action={() => task.run(() => onReuse(last, true))}>{w.always}</Button>}
        </div>
      )}
    </section>
  );
}

export interface StandingAnswersProps extends RootProps {
  answers: readonly StandingAnswer[];
  onEdit?: (answer: StandingAnswer, text: string) => Awaitable;
  /** 以后还是来问。 */
  onStop?: (answer: StandingAnswer) => Awaitable;
}

/** 已经不用再问的事。看得见它替你答了多少次，随时可以收回来。 */
export function StandingAnswers({ answers, onEdit, onStop, className,  }: StandingAnswersProps) {
  const { repeats: w, common } = useContextWords();
  const [query, setQuery] = useState("");
  const [editing, setEditing] = useState<{ id: string; text: string }>();
  const task = useTask();
  const shown = answers.filter((each) => matches(query, each.question, each.answer));
  const save = (each: StandingAnswer) => {
    const text = editing?.text.trim();
    if (!text || text === each.answer) { setEditing(undefined); return; }
    void task.run(() => onEdit?.(each, text)).then((done) => { if (done) setEditing(undefined); });
  };
  return (
    <Section className={className} title={w.standing} description={w.standingHint}>
      {answers.length > 6 && <SearchField label={w.search} value={query} onChange={setQuery} />}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {answers.length === 0 ? <Empty art={<Icon name="help" size="xl" />} title={w.none} description={w.noneHint} /> : shown.length === 0 ? <Empty art={<Icon name="search" size="xl" />} title={common.nothingFound(query)} /> : (
        <ul className="du-context-lines">
          {shown.map((each) => (
            <li key={each.id} className="du-context-standing">
              <div className="du-context-grow du-context-stack du-context-stack-tight">
                <p className="du-context-note"><Highlight query={query}>{each.question}</Highlight></p>
                {editing?.id === each.id
                  ? <Input autoFocus aria-label={w.edit} value={editing.text} onChange={(next) => setEditing({ id: each.id, text: next })} onKeyDown={(event) => { if (isComposing(event)) return; if (event.key === "Enter") save(each); if (event.key === "Escape") { event.stopPropagation(); setEditing(undefined); } }} />
                  : <p className="du-context-strong"><Highlight query={query}>{each.answer}</Highlight></p>}
                <Meta>{each.used !== undefined && <span>{w.saved(each.used)}</span>}{each.usedAt !== undefined && <Timestamp at={each.usedAt} />}{each.scope && <ScopeTag scope={each.scope} />}</Meta>
              </div>
              <div className="du-context-actions">
                {editing?.id === each.id ? <Button size="xs" variant="solid" busy={task.pending} onClick={() => save(each)}>{common.save}</Button> : onEdit && <Button size="xs" variant="ghost" onClick={() => setEditing({ id: each.id, text: each.answer })}>{w.edit}</Button>}
                {onStop && <Button size="xs" variant="ghost" action={() => task.run(() => onStop(each))}>{w.stop}</Button>}
              </div>
            </li>
          ))}
        </ul>
      )}
    </Section>
  );
}
