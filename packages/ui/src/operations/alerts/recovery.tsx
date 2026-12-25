// 出错之后。先说还剩下什么，再说自己在做什么，最后给人几条路；原始报错收在最下面。
import { CheckInput } from "../../foundation/check.tsx";
import { useId, useState } from "react";
import { useWords } from "../settings.tsx";
import type { FailureData, Handled } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Countdown, Problem, When, Who } from "../parts/bits.tsx";
import { Button, Collapse, CopyButton, cx, Icon, Badge } from "../parts/shared.ts";
import "../base.css";
import "./alerts.css";

export interface RecoveryPanelProps {
  failure: FailureData;
  onRecover?: (option: string) => Handled;
  /** 倒数到点，或者人等不及。 */
  onRetryNow?: () => Handled;
  /** 不要自己再试。 */
  onHold?: () => Handled;
  /** 倒数到了。真正去试的是宿主。 */
  onDue?: () => void;
}

export function RecoveryPanel({ failure, onRecover, onRetryNow, onHold, onDue }: RecoveryPanelProps) {
  const words = useWords(), w = words.recovery, act = useAct(), name = useId();
  const { options = [], attempts = [], kept = [], lost = [], raw } = failure;
  const [picked, setPicked] = useState(options.find((one) => one.recommended && !one.disabled)?.id), [open, setOpen] = useState(false), [all, setAll] = useState(false);
  const option = options.find((one) => one.id === picked), auto = failure.retryAt !== undefined, shown = all ? attempts : attempts.slice(-3);
  return (
    <section className="du-operations du-operations-recovery" data-tone={auto ? "warning" : "danger"} role="alert" aria-label={failure.title}>
      <header>
        <span className="du-operations-recovery-mark"><Icon name={auto ? "refresh" : "alert"} size="lg" /></span>
        <div>
          <h3>{failure.title}</h3>
          <p>{failure.text}</p>
          <small className="du-operations-line du-operations-quiet">{failure.who && <Who who={failure.who} maker />}{failure.at !== undefined && <When at={failure.at} />}</small>
        </div>
      </header>
      {(kept.length > 0 || lost.length > 0) && (
        <ul className="du-operations-recovery-kept">
          {kept.map((one) => <li key={one} data-tone="success"><Icon name="check" size="sm" label={w.kept} />{one}</li>)}
          {lost.map((one) => <li key={one} data-tone="danger"><Icon name="minus" size="sm" label={w.lost} />{one}</li>)}
        </ul>
      )}
      {auto && (
        <div className="du-operations-recovery-auto">
          <span role="status"><Countdown to={failure.retryAt!} prefix={w.retriesIn} {...(onDue ? { onDone: onDue } : {})} />{failure.retries && <span className="du-operations-quiet"> · {w.tries(failure.retries.done, failure.retries.total)}</span>}</span>
          <div className="du-operations-acts">
            {onHold && <Button size="sm" variant="ghost" busy={act.busy === "hold"} disabled={act.busy === "now"} onClick={() => act.run("hold", onHold)}>{w.hold}</Button>}
            {onRetryNow && <Button size="sm" icon="refresh" busy={act.busy === "now"} disabled={act.busy === "hold"} onClick={() => act.run("now", onRetryNow)}>{w.now}</Button>}
          </div>
        </div>
      )}
      {attempts.length > 0 && (
        <div>
          <h4 className="du-operations-label">{w.tried}</h4>
          <ol className="du-operations-recovery-tried">
            {attempts.length > shown.length && <li><button type="button" onClick={() => setAll(true)}>{w.earlier(attempts.length - shown.length)}</button></li>}
            {shown.map((one) => <li key={one.id} data-result={one.result}><Icon name={one.result === "worked" ? "check" : one.result === "running" ? "circleDot" : "close"} size="sm" label={w.results[one.result]} /><span>{one.text}{one.detail && <small>{one.detail}</small>}</span><small><When at={one.at} /></small></li>)}
          </ol>
        </div>
      )}
      {options.length > 0 && onRecover && (
        <div className="du-operations-options" role="radiogroup" aria-label={w.ways}>
          {options.map((one) => (
            <label key={one.id} className="du-operations-option">
              <CheckInput type="radio" name={name} checked={one.id === picked} disabled={!!one.disabled || !!act.busy} onChange={() => setPicked(one.id)} />
              {one.icon && <span className="du-operations-option-icon">{one.icon}</span>}
              <span className="du-operations-option-words"><span>{one.title}{one.recommended && <Badge tone="accent">{words.recommended}</Badge>}{one.danger && <Badge tone="danger">{w.loses}</Badge>}</span>{(one.disabled ?? one.detail) && <span>{one.disabled ?? one.detail}</span>}</span>
            </label>
          ))}
        </div>
      )}
      <Problem onClose={act.clear}>{act.problem}</Problem>
      {(raw || options.length > 0 && onRecover) && <div>
        <footer>
          {raw && <Button size="sm" variant="ghost" icon="chevronRight" aria-expanded={open} className={cx("du-operations-recovery-raw", open && "is-open")} onClick={() => setOpen(!open)}>{w.raw}</Button>}
          <span />
          {options.length > 0 && onRecover && <Button variant="solid" tone={option?.danger ? "danger" : "accent"} busy={act.busy === "go"} disabled={!!act.busy && act.busy !== "go"} disabledReason={option ? undefined : w.needChoice} onClick={() => option && act.run("go", () => onRecover(option.id))}>{w.go}</Button>}
        </footer>
        {raw && <Collapse open={open} lazy><div className="du-operations-recovery-text"><pre tabIndex={0}>{raw}</pre><CopyButton size="xs" value={raw} /></div></Collapse>}
      </div>}
    </section>
  );
}
