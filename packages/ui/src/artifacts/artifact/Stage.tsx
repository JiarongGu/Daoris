import type { RootProps } from "../../foundation/utils.ts";
import { Input } from "../../foundation/input.tsx";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { Button, CopyButton, cx, Icon, IconButton, isComposing, useDelayed } from "../core/foundation.ts";
import type { ArtifactKind, ArtifactStatus, GenerationProgress, RuntimeProblem } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import "./stage.css";
import "../core/controls.css";
import { ProgressBar } from "../../foundation/loading.tsx";
import { Empty } from "../../foundation/empty.tsx";
import "../revise/ask.css";

export interface StageProblem {
  title?: string;
  message: string;
  /** 完整的报错，折起来放，可以复制。 */
  description?: string;
}

export interface ArtifactStageProps extends RootProps {
  status?: ArtifactStatus | undefined;
  /** 决定骨架画成什么样。 */
  kind?: ArtifactKind | undefined;
  progress?: GenerationProgress | undefined;
  error?: StageProblem | undefined;
  /** 正在换版本或重新载入。内容留在原处，只压暗一点。 */
  loading?: boolean | undefined;
  /** 边写边显示的内容，例如正在流出的源代码。没有就画骨架。 */
  live?: ReactNode;
  onStop?: (() => unknown) | undefined;
  /** 重新生成。 */
  onRetry?: (() => unknown) | undefined;
  /** 接着没写完的写。 */
  onResume?: (() => unknown) | undefined;
  /** 把报错交给助手去修，note 是用户补充的话。 */
  onRepair?: ((note: string) => unknown) | undefined;
  /** 回到上一个能用的版本。 */
  onFallback?: (() => unknown) | undefined;
  fallbackLabel?: string | undefined;
  /** 被拦下时能做的事，例如去开权限。 */
  blockedActions?: ReactNode;
  children?: ReactNode;
}

/** 内容的舞台。正常时只显示内容；正在写、没做成、停下、被拦时各有说法和去路。 */
export function ArtifactStage({
  status = "ready", kind, progress, error, loading, live, onStop, onRetry, onResume, onRepair, onFallback, fallbackLabel, blockedActions, children, className, style, ref,
}: ArtifactStageProps) {
  const t = useArtifactWords();
  const act = useAct((work: () => unknown) => work());
  const dim = useDelayed(Boolean(loading));
  const has = children !== undefined && children !== null && children !== false;

  let body: ReactNode = children;
  if (status === "generating") body = live ?? (has ? children : <StageSkeleton kind={kind} />);
  else if (status === "failed") {
    body = (
      <Empty fill tone="danger" icon="alert" title={error?.title ?? t.stage.failed}
        actions={<>
          {onRetry && <Button variant={onRepair ? "outline" : "solid"} icon="refresh" busy={act.busy} onClick={() => void act.run(onRetry)}>{t.stage.retry}</Button>}
          {onFallback && <Button variant="ghost" icon="history" onClick={() => void act.run(onFallback)}>{fallbackLabel ?? t.stage.fallback}</Button>}
        </>} description={<><p>{act.error ?? error?.message ?? t.stage.failedText}</p>
        {error?.description && <ProblemDetail text={error.description} />}
        {onRepair && <RepairBox onRepair={onRepair} />}</>} />
    );
  } else if (status === "blocked") {
    body = <Empty fill icon="shield" title={error?.title ?? t.stage.blocked} actions={blockedActions} description={<p>{error?.message ?? t.stage.blockedText}</p>} />;
  } else if (status === "stopped" && !has) {
    body = (
      <Empty fill icon="circlePause" title={t.stage.stopped} actions={<>
        {onResume && <Button variant="solid" icon="play" busy={act.busy} onClick={() => void act.run(onResume)}>{t.stage.resume}</Button>}
        {onRetry && <Button icon="refresh" onClick={() => void act.run(onRetry)}>{t.stage.retry}</Button>}
      </>} description={<p>{act.error ?? t.stage.stoppedText}</p>} />
    );
  } else if (!has) {
    body = <Empty fill icon="eye" title={t.stage.empty} description={<p>{t.stage.emptyText}</p>} />;
  }

  return (
    <div style={style} ref={ref} className={cx("du-artifacts-stage", className)} data-status={status} aria-busy={status === "generating" || Boolean(loading)}>
      {(dim || status === "generating") && <ProgressBar size="sm" max={1} className="du-artifacts-stage-meter" label={progress?.label ?? t.stage.loading} value={status === "generating" ? progress?.value : undefined} />}
      <div className="du-artifacts-stage-body" data-dim={dim || undefined}>{body}</div>
      {status === "generating" && (
        <div role="status" className="du-artifacts-stage-chip">
          <Icon name="sparkle" size="sm" />
          <span className="du-artifacts-shimmer">{progress?.label ?? t.card.generating}</span>
          {progress?.description && <small>{progress.description}</small>}
          {onStop && <Button size="xs" variant="soft" icon="stop" busy={act.busy} onClick={() => void act.run(onStop)}>{t.card.stop}</Button>}
        </div>
      )}
      {status === "stopped" && has && (
        <div role="status" className="du-artifacts-stage-chip">
          <Icon name="circlePause" size="sm" /><span>{act.error ?? t.stage.partial}</span>
          {onResume && <Button size="xs" variant="soft" busy={act.busy} onClick={() => void act.run(onResume)}>{t.stage.resume}</Button>}
        </div>
      )}
    </div>
  );
}

/** 等内容时的骨架，按种类画出大概的样子。 */
export function StageSkeleton({ kind = "document", className, style, ref }: { kind?: ArtifactKind | undefined } & RootProps) {
  const shape = kind === "code" || kind === "data" ? "code" : kind === "slides" || kind === "image" || kind === "video" || kind === "diagram" ? "frame" : kind === "page" || kind === "app" ? "page" : kind === "sheet" ? "grid" : "text";
  const count = { code: 14, frame: 1, page: 7, grid: 40, text: 10 }[shape];
  return <div style={style} ref={ref} aria-hidden="true" className={cx("du-artifacts-skeleton", className)} data-shape={shape}>{Array.from({ length: count }, (_, at) => <span key={at} />)}</div>;
}

function ProblemDetail({ text }: { text: string }) {
  const t = useArtifactWords();
  return (
    <details className="du-artifacts-problem">
      <summary><Icon name="chevronRight" size="sm" />{t.stage.detail}</summary>
      <div><pre tabIndex={0}>{text}</pre><CopyButton value={text} size="xs" label={t.stage.copyDetail} /></div>
    </details>
  );
}

/** “让助手修好它”：可以直接交，也可以先补一句。 */
export function RepairBox({ onRepair, label, compact, className, style, ref }: { onRepair: (note: string) => unknown; label?: string | undefined; compact?: boolean | undefined } & RootProps) {
  const t = useArtifactWords();
  const [note, setNote] = useState("");
  const act = useAct(onRepair);
  const send = async () => { if (await act.run(note.trim())) setNote(""); };
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-repair", className)} data-compact={compact || undefined}>
      <Input value={note} aria-label={t.stage.repairNote} placeholder={t.stage.repairNote} onChange={setNote}
        onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); void send(); } }} />
      <Button variant="solid" size={compact ? "sm" : "md"} icon="sparkle" busy={act.busy} onClick={() => void send()}>{label ?? t.stage.repair}</Button>
      {act.error && <p role="alert">{act.error}</p>}
    </div>
  );
}

export interface RuntimeProblemsProps extends RootProps<HTMLElement> {
  problems: readonly RuntimeProblem[];
  onRepair?: ((problems: readonly RuntimeProblem[], note: string) => unknown) | undefined;
  /** 点出处时跳到源代码。 */
  onOpenSource?: ((problem: RuntimeProblem) => void) | undefined;
  onClear?: (() => void) | undefined;
  defaultOpen?: boolean | undefined;
}

/** 预览里跑出来的问题。收着时只占一行，不挡内容；有新问题时数字会动一下。 */
export function RuntimeProblems({ problems, onRepair, onOpenSource, onClear, defaultOpen = false, className, style, ref }: RuntimeProblemsProps) {
  const t = useArtifactWords();
  const [open, setOpen] = useState(defaultOpen);
  const total = problems.reduce((sum, problem) => sum + (problem.count ?? 1), 0);
  const last = useRef(total);
  const [bump, setBump] = useState(0);
  useEffect(() => { if (total > last.current) setBump((old) => old + 1); last.current = total; }, [total]);
  if (problems.length === 0) return null;
  return (
    <section style={style} ref={ref} className={cx("du-artifacts-runtime", className)} aria-label={t.stage.runtime(total)} data-open={open || undefined}>
      <header>
        <button type="button" aria-expanded={open} onClick={() => setOpen(!open)}>
          <Icon name="warning" size="md" /><span key={bump} role="status">{t.stage.runtime(total)}</span><Icon name={open ? "chevronDown" : "chevronUp"} size="sm" />
        </button>
        {onClear && <IconButton icon="close" label={t.stage.clearProblems} size="xs" onClick={onClear} />}
      </header>
      {open && (
        <div className="du-artifacts-runtime-body">
          <ol>
            {problems.map((problem) => (
              <li key={problem.id}>
                <p>{problem.message}{(problem.count ?? 1) > 1 && <small>× {problem.count}</small>}</p>
                {problem.source && (onOpenSource ? <button type="button" onClick={() => onOpenSource(problem)}>{problem.source}</button> : <code>{problem.source}</code>)}
                {problem.stack && <ProblemDetail text={problem.stack} />}
              </li>
            ))}
          </ol>
          {onRepair && <RepairBox compact label={problems.length > 1 ? t.stage.repairAll : t.stage.repair} onRepair={(note) => onRepair(problems, note)} />}
        </div>
      )}
    </section>
  );
}
