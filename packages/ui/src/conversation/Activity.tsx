// What is going on: one line above the box, the plan and the steps behind it, and one line when the turn is over.
import { ChangeCount } from "../foundation/ChangeCount.tsx";
import type { RootProps } from "../foundation/utils.ts";
import { useId, useState, type ReactNode } from "react";
import { ProgressRing } from "../foundation/Loading.tsx";
import { Icon } from "../foundation/Icon.tsx";
import { Badge } from "../foundation/Status.tsx";
import { Button, IconButton } from "../foundation/Button.tsx";
import { elapsed, duration } from "./core/clock";
import { cx, useAction, useControlled, useSize } from "./core/hooks";
import { useFoldable } from "./core/Seek";
import { Problem } from "./parts/Bar";
import { Elapsed } from "./parts/Elapsed";
import { Fold } from "./parts/Fold";
import { StateMark } from "./parts/StateMark";
import { ParticipantMark } from "./parts/Person";
import { useWords } from "./ConversationProvider";
import { useReadingWords } from "./reading-words";
import type { ActivityData, ActivityStep, ConversationSize, Handled, PlanItem, RunState, StepData, TurnData } from "./types";
import "./base.css";
import "./activity.css";
import "./flow.css";
import "./reasoning.css";

export function PlanList({ plan, label, size, className, style, ref }: { plan: PlanItem[]; label?: string; size?: ConversationSize } & RootProps<HTMLOListElement>) {
  const words = useWords(), scale = useSize(size);
  return <ol style={style} ref={ref} className={cx("du-conversation du-conversation-plan", className)} data-size={scale} aria-label={label ?? words.activity.plan}>{plan.map(item => <li key={item.id} data-state={item.state} aria-current={item.state === "running" ? "step" : undefined}>
    <StateMark state={item.state} size="md" label /><span><span>{item.title}</span>{item.now && item.state === "running" && <small>{item.now}</small>}</span></li>)}</ol>;
}

const kept = 3;

function Step({ step, onOpen }: { step: ActivityStep; onOpen?: (step: ActivityStep) => void }) {
  const { title, description, state, who, startedAt, endedAt, children = [] } = step;
  const inner = <><span className="du-conversation-step-words"><span>{title}</span>{description && <small>{description}</small>}</span>{who && <span className="du-conversation-step-who"><ParticipantMark who={who} size="xs" />{who.name}</span>}<Elapsed from={startedAt} to={endedAt} live={state === "running"} /></>;
  return <li data-state={state} aria-current={state === "running" ? "step" : undefined}><span className="du-conversation-step-mark"><StateMark state={state} size="md" label /></span>
    {onOpen ? <button type="button" className="du-conversation-step" onClick={() => onOpen(step)}>{inner}</button> : <div className="du-conversation-step">{inner}</div>}
    {children.length > 0 && <Steps steps={children} onOpen={onOpen} />}</li>;
}

function Steps({ steps, onOpen, fold, label }: { steps: ActivityStep[]; onOpen?: (step: ActivityStep) => void; fold?: boolean; label?: string }) {
  const words = useWords(), [all, setAll] = useState(false), firstOpen = steps.findIndex(({ state }) => state !== "done"), quiet = firstOpen < 0 ? steps.length : firstOpen;
  // Steps that went well make room for the ones still going. One that failed is never among them.
  const hidden = fold && !all && quiet > kept + 1 ? quiet - kept : 0;
  return <ol className="du-conversation-steps" aria-label={label}>{hidden > 0 && <li data-state="done"><span className="du-conversation-step-mark"><StateMark state="done" size="md" /></span><button type="button" className="du-conversation-step" onClick={() => setAll(true)}><span className="du-conversation-step-words">{words.activity.earlier(hidden)}</span></button></li>}
    {steps.slice(hidden).map(step => <Step key={step.id} step={step} onOpen={onOpen} />)}</ol>;
}

export function ActivityTimeline({ steps, onOpen, fold = true, size, className, style, ref }: { steps: ActivityStep[]; onOpen?: (step: ActivityStep) => void; /** 把开头已经做完的步骤收成一行。 */ fold?: boolean; size?: ConversationSize } & RootProps) {
  const words = useWords(), scale = useSize(size);
  return <div style={style} ref={ref} className={cx("du-conversation", className)} data-size={scale}><Steps steps={steps} onOpen={onOpen} fold={fold} label={words.activity.steps} /></div>;
}

export interface ActivityBarProps extends RootProps<HTMLElement> {
  activity: ActivityData;
  onStop?: () => Handled;
  onRetry?: () => Handled;
  /** 带人去看正在等他决定的那件事。 */
  onAnswer?: () => void;
  onOpenStep?: (step: ActivityStep) => void;
  /** 带人去看对话里正在做的那一处。 */
  onShow?: () => void;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  size?: ConversationSize;
}

const shown: Record<ActivityData["state"], RunState> = { running: "running", stopping: "running", reconnecting: "waiting", waiting: "waiting", "needs-you": "needs-you", done: "done", failed: "failed", stopped: "stopped" };

export function ActivityBar({ activity, onStop, onRetry, onAnswer, onOpenStep, onShow, open: held, defaultOpen = false, onOpenChange, size, className, style, ref }: ActivityBarProps) {
  const words = useWords(), reading = useReadingWords(), scale = useSize(size), say = words.activity, id = useId(), [open, setOpen] = useControlled(held, defaultOpen, onOpenChange), stop = useAction(onStop), retry = useAction(onRetry);
  const { who, state, now, startedAt, endedAt, plan = [], steps = [], queued = 0, error } = activity, live = state === "running" || state === "waiting" || state === "stopping" || state === "reconnecting" || state === "needs-you", ended = !live;
  const more = plan.length > 0 || steps.length > 0, done = plan.filter(({ state }) => state === "done").length, stopping = state === "stopping" || stop.busy, said = stopping ? words.stopping : state === "reconnecting" ? say.reconnecting : now;
  const line = <><StateMark state={stopping ? "running" : shown[state]} size="md" />{who && <b>{who.name}</b>}
    <span key={said} className="du-conversation-activity-now" title={said}><span className={cx(state === "running" && !stopping && "du-conversation-shimmer")}>{said}</span></span>
    {plan.length > 0 && <span className="du-conversation-activity-plan"><ProgressRing label={words.activity.progress(done, plan.length)} value={done} max={plan.length} size={16} />{words.of(done, plan.length)}</span>}
    {ended ? <Elapsed from={startedAt} to={endedAt} prefix={say.took} /> : <Elapsed from={startedAt} live />}</>;
  return <section style={style} ref={ref} className={cx("du-conversation du-conversation-activity", className)} data-state={state} data-size={scale} data-open={open && more || undefined} aria-label={words.tools.working}>
    <div className="du-conversation-activity-head">
      {more ? <button type="button" className="du-conversation-activity-line" aria-expanded={open} aria-controls={id} title={say.details} onClick={() => setOpen(!open)}>{line}<span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button> : <div className="du-conversation-activity-line">{line}</div>}
      {live && onShow && state !== "needs-you" && <IconButton size="sm" icon="target" label={reading.show} onClick={onShow} />}
      {queued > 0 && <Badge icon="chat">{say.queued(queued)}</Badge>}
      {state === "needs-you" && onAnswer && <Button size="sm" onClick={onAnswer}>{words.states["needs-you"]}</Button>}
      {state === "failed" && onRetry && <Button size="sm" busy={retry.busy} onClick={() => void retry.run()}>{words.retry}</Button>}
      {live && onStop && <Button size="sm" variant="ghost" icon="stop" busy={stopping} onClick={() => void stop.run()} hint={say.stopHint}>{words.stop}</Button>}
    </div>
    <Problem>{error ?? stop.error ?? retry.error}</Problem>
    {more && <Fold open={open} id={id}><div className="du-conversation-activity-detail" data-two={plan.length > 0 && steps.length > 0 || undefined}>
      {plan.length > 0 && <section><h5>{say.plan}<small>{say.progress(done, plan.length)}</small></h5><PlanList plan={plan} size={scale} /></section>}
      {steps.length > 0 && <section><h5>{say.steps}</h5><ActivityTimeline steps={steps} onOpen={onOpenStep} size={scale} /></section>}
    </div></Fold>}
  </section>;
}

/** 几条事实，名字在上，内容在下。同一个名字可以出现几次。 */
function FactList({ facts }: { facts: NonNullable<TurnData["facts"]> }) {
  const words = useWords();
  return <dl data-part="facts" aria-label={words.turn.facts}>{facts.map((fact, n) => <div key={n}><dt>{fact.label}</dt><dd>{fact.value}</dd></div>)}</dl>;
}

/** 对话里单独一行的事。 */
export function StepLine({ title, state, error, facts = [], size, className, style, ref }: StepData & { size?: ConversationSize } & RootProps) {
  const scale = useSize(size), id = useId(), [open, toggle] = useFoldable("facts", ({ part }) => part === "facts");
  const line = <>{state && <StateMark state={state} size="sm" />}<span data-part="title">{title}</span></>;
  return <div style={style} ref={ref} className={cx("du-conversation", className)} data-size={scale}>
    <div className="du-conversation-flow-step">{facts.length > 0 ? <button type="button" aria-expanded={open} aria-controls={id} onClick={toggle}>{line}<span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button> : <span>{line}</span>}</div>
    {error && <div data-part="problem"><Problem>{error}</Problem></div>}
    {facts.length > 0 && <Fold open={open} id={id}><div className="du-conversation-turn-detail"><FactList facts={facts} /></div></Fold>}
  </div>;
}

export interface TurnSummaryProps extends RootProps { turn: TurnData; /** 画在这一行开头的内容，例如对回答能做的事。做完的一轮有了它，就不再写“完成”。 */ start?: ReactNode; /** 画在这一行末尾的内容，例如去后来的回答。 */ tail?: ReactNode; /** 上一轮也是这个模型跑的。名字收进提示和记录里，行上只在换了的时候写。 */ again?: boolean; onOpenChange?: (path: string) => void; onRetry?: () => Handled; defaultOpen?: boolean; size?: ConversationSize }

/** 一轮结束时的一行：怎么结束的、用了多久、实际运行的模型和改动的文件。 */
export function TurnSummary({ turn, start, tail, again, onOpenChange, onRetry, defaultOpen = false, size, className, style, ref }: TurnSummaryProps) {
  const words = useWords(), scale = useSize(size), id = useId(), [open, toggle] = useFoldable("facts", ({ part }) => part === "changes" || part === "facts", undefined, defaultOpen), retry = useAction(onRetry), { state, startedAt, endedAt, ran, wanted, changes = [], facts = [], error } = turn;
  const quiet = state === "done" && !!start, length = elapsed(startedAt, endedAt, 0), took = endedAt === undefined || quiet && (length ?? 0) < 1000 ? undefined : length, more = changes.length > 0 || facts.length > 0;
  const added = changes.reduce((sum, change) => sum + change.added, 0), removed = changes.reduce((sum, change) => sum + change.removed, 0);
  // Under an answer that is there to read, that the turn is over needs no words. What it took does, and what it ran on.
  const named = ran && !(again && !wanted && quiet && took !== undefined), bare = took === undefined && !named && !changes.length, title = ran && !named ? words.turn.ranOn(ran) : undefined;
  const line = <>{quiet ? <span className={bare && more ? undefined : "du-foundation-hidden"}>{bare && more ? words.turn.facts : words.turn.done}</span> : <><StateMark state={state} />{words.turn[state]}</>}{took !== undefined && <span className="du-conversation-time">{duration(took, words)}</span>}{named && <span title={words.turn.ran}>{ran}</span>}{named && wanted && <span className="du-conversation-turn-wanted">{words.turn.wanted(wanted)}</span>}
    {changes.length > 0 && <span className="du-conversation-turn-changed">{changes.length === 1 ? <span className="du-conversation-path" title={changes[0]!.path}>{changes[0]!.path.split(/[\\/]/).at(-1)}</span> : words.turn.changed(changes.length)}<ChangeCount added={added} removed={removed} /></span>}</>;
  return <div style={style} ref={ref} className={cx("du-conversation du-conversation-turn", className)} data-state={state} data-size={scale}>
    <div className="du-conversation-turn-head">{start}{more ? <button type="button" className="du-conversation-turn-line" title={title} aria-expanded={open} aria-controls={id} onClick={toggle}>{line}<span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button> : <p className="du-conversation-turn-line" title={title}>{line}</p>}
      {onRetry && state !== "done" && <Button size="xs" variant="ghost" busy={retry.busy} onClick={() => void retry.run()}>{words.retry}</Button>}{tail}</div>
    {error ? <div data-part="problem"><Problem>{error}</Problem></div> : <Problem>{retry.error}</Problem>}
    {more && <Fold open={open} id={id}><div className="du-conversation-turn-detail">
      {changes.length > 0 && <ul data-part="changes" aria-label={words.turn.changes}>{changes.map(change => { const inner = <><Icon name="fileEdit" size="md" /><span className="du-conversation-path">{change.path}</span><ChangeCount {...change} /></>; return <li key={change.path}>{onOpenChange ? <button type="button" onClick={() => onOpenChange(change.path)}>{inner}</button> : <span>{inner}</span>}</li>; })}</ul>}
      {facts.length > 0 && <FactList facts={facts} />}
    </div></Fold>}
  </div>;
}
