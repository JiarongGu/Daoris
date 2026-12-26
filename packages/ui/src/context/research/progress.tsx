import { useState } from "react";
import { Badge } from "../../foundation/status.tsx";
import { Button } from "../../foundation/button.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { duration, toTime } from "../core/time.ts";
import type { Awaitable, TimeInput } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { Fold, Meta } from "../parts/basics.tsx";
import { SourceMark } from "./sources.tsx";
import type { ResearchPhase, ResearchSource, ResearchStep, StepState } from "./types.ts";
import "../parts/parts.css";
import { Input } from "../../foundation/input.tsx";
import { ProgressBar } from "../../foundation/loading.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import "./research.css";

const stepIcon: Record<Exclude<StepState, "working">, IconName> = { waiting: "circleDashed", done: "success", skipped: "minus", failed: "failure" };

export interface ResearchProgressProps extends RootProps<HTMLElement> {
  question: string;
  phase: ResearchPhase;
  steps: readonly ResearchStep[];
  sources?: readonly ResearchSource[];
  startedAt?: TimeInput;
  finishedAt?: TimeInput;
  /** 这一刻在做什么，例如正在读的那篇的标题。 */
  now?: string;
  error?: string;
  onPause?: () => Awaitable;
  /** 暂停或中断后接着来。 */
  onResume?: () => Awaitable;
  onStop?: () => Awaitable;
  /** 不再查，用现有的写报告。 */
  onFinish?: () => Awaitable;
  onSteer?: (text: string) => Awaitable;
  onOpenSource?: (source: ResearchSource) => void;
}

/** 正在进行的研究：做到哪一步、查了什么、读了谁。随时能暂停、换方向、提前收尾；断了能接着来。 */
export function ResearchProgress({ question, phase, steps, sources = [], startedAt, finishedAt, now, error, onPause, onResume, onStop, onFinish, onSteer, onOpenSource, className, style, ref }: ResearchProgressProps) {
  const { progress: w } = useContextWords();
  const running = ["planning", "searching", "reading", "checking", "writing"].includes(phase);
  const time = useNow(running ? 1000 : 0);
  const [text, setText] = useState("");
  const [sent, setSent] = useState(false);
  const task = useTask();
  const steer = useTask();
  const over = steps.filter((step) => step.state === "done" || step.state === "skipped").length;
  const read = sources.filter((source) => source.state === "read").length;
  const known = new Map(sources.map((source) => [source.id, source]));
  const elapsed = startedAt === undefined ? undefined : (finishedAt === undefined ? time : toTime(finishedAt)) - toTime(startedAt);
  const send = () => { if (text.trim() && onSteer) void steer.run(() => onSteer(text.trim())).then((done) => { if (done) { setText(""); setSent(true); } }); };
  return (
    <section style={style} ref={ref} aria-label={question} className={cx("du-context", "du-context-panel", "du-context-run", className)} data-phase={phase}>
      <header>
        <div className="du-context-row du-context-wrap">
          <span className="du-context-run-phase" role="status">{running ? <Spinner size="md" /> : <Icon name={phase === "done" ? "success" : phase === "failed" ? "failure" : "pause"} size="md" />}{w.phases[phase]}</span>
          <Meta>{sources.length > 0 && <span>{w.found(sources.length)}</span>}{read > 0 && <span>{w.read(read)}</span>}{elapsed !== undefined && <span className="du-context-num">{duration(elapsed)}</span>}</Meta>
          <span className="du-context-grow" />
          <div className="du-context-actions">
            {running && onFinish && phase !== "writing" && <Button size="sm" variant="ghost" hint={w.finishHint} action={() => task.run(onFinish)}>{w.finish}</Button>}
            {running && onPause && <Button size="sm" icon="pause" action={() => task.run(onPause)}>{w.pause}</Button>}
            {(phase === "paused" || phase === "interrupted" || phase === "failed") && onResume && <Button size="sm" variant="solid" icon="play" action={() => task.run(onResume)}>{w.resume}</Button>}
            {(running || phase === "paused") && onStop && <Button size="sm" icon="stop" action={() => task.run(onStop)}>{w.stop}</Button>}
          </div>
        </div>
        <h3>{question}</h3>
        {phase !== "done" && <ProgressBar size="sm" max={1} label={w.phases[phase]} value={steps.length ? over / steps.length : undefined} />}
        {running && <p className="du-context-note du-context-clip">{now ?? w.leave}</p>}
      </header>
      {phase === "interrupted" && <Callout size="sm" tone="warning" title={w.phases.interrupted}>{error ? `${error} ` : ""}{w.resumeHint}</Callout>}
      {phase === "failed" && error && <Callout size="sm" tone="danger" live>{error}</Callout>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <ol aria-label={w.steps} className="du-context-steps">
        {steps.map((step) => {
          const own = (step.sources ?? []).flatMap((each) => known.get(each) ?? []);
          return (
            <li key={step.id} data-state={step.state} aria-current={step.state === "working" ? "step" : undefined}>
              <span className="du-context-step-mark">{step.state === "working" ? (running ? <Spinner size="md" label={w.states.working} /> : <Icon name="circlePause" size="md" />) : <Icon name={stepIcon[step.state]} size="md" label={w.states[step.state]} />}</span>
              <div className="du-context-grow">
                <p className="du-context-step-title">{step.title}</p>
                {step.note && <p className="du-context-note">{step.note}</p>}
                {(own.length > 0 || (step.queries?.length ?? 0) > 0) && (
                  <Fold open={step.state === "working" || undefined} summary={<span className="du-context-row">{own.slice(0, 5).map((source) => <SourceMark key={source.id} source={source} size="xs" />)}<span>{own.length > 0 ? w.found(own.length) : w.queries}</span></span>}>
                    <div className="du-context-stack du-context-stack-tight">
                      {step.queries && step.queries.length > 0 && <div className="du-context-actions">{step.queries.map((query) => <Badge key={query} icon="search">{query}</Badge>)}</div>}
                      {own.length > 0 && <ul className="du-context-step-sources">{own.map((source) => <li key={source.id}><SourceMark source={source} size="xs" />{onOpenSource ? <button type="button" className="du-context-clip" onClick={() => onOpenSource(source)}>{source.title}</button> : <span className="du-context-clip">{source.title}</span>}{source.site && <span className="du-context-faint du-context-clip">{source.site}</span>}{source.state === "reading" && <Spinner size="xs" />}</li>)}</ul>}
                    </div>
                  </Fold>
                )}
              </div>
            </li>
          );
        })}
      </ol>
      {onSteer && (running || phase === "paused") && (
        <form className="du-context-steer" onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); send(); }}>
          <Input aria-label={w.steer} value={text} placeholder={w.steerPlaceholder} readOnly={steer.pending} onChange={(next) => { setText(next); setSent(false); }} onKeyDown={(event) => { if (event.key === "Enter" && isComposing(event)) event.stopPropagation(); }} />
          <Button type="submit" disabled={!text.trim()} busy={steer.pending}>{w.send}</Button>
          {(sent || steer.error) && <p role="status" className={steer.error ? "du-context-field-error" : "du-context-field-hint"}>{steer.error ?? w.queued}</p>}
        </form>
      )}
    </section>
  );
}
