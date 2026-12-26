// 出错之后。先说还剩下什么，再说自己在做什么，最后给人几条路；原始报错收在最下面。
import type { RootProps } from "../../foundation/utils.ts";
import { RadioGroup } from "../../forms/choice/Choice.tsx";
import { useId, useState } from "react";
import { useWords } from "../Settings.tsx";
import type { FailureData, Handled } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { CountdownText, Problem, When, Who } from "../parts/Bits.tsx";
import { Button, Collapse, CopyButton, cx, Icon, Badge } from "../parts/shared.ts";
import "../base.css";
import "./alerts.css";

export interface RecoveryPanelProps extends RootProps<HTMLElement> {
  failure: FailureData;
  onRecover?: (option: string) => Handled;
  /** 人等不及，现在就试。 */
  onRetryNow?: () => Handled;
  /** 不要自己再试。 */
  onHold?: () => Handled;
}

export function RecoveryPanel({ failure, onRecover, onRetryNow, onHold, className, style, ref }: RecoveryPanelProps) {
  const words = useWords(), w = words.recovery, act = useAct(), name = useId();
  const { options = [], attempts = [], kept = [], lost = [], raw } = failure;
  const [picked, setPicked] = useState(options.find((one) => one.recommended && !one.disabled)?.id), [open, setOpen] = useState(false), [all, setAll] = useState(false);
  const option = options.find((one) => one.id === picked), auto = failure.retryAt !== undefined, shown = all ? attempts : attempts.slice(-3);
  return (
    <section style={style} ref={ref} className={cx("du-operations du-operations-recovery", className)} data-tone={auto ? "warning" : "danger"} role="alert" aria-label={failure.title}>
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
          <span role="status"><CountdownText to={failure.retryAt!} prefix={w.retriesIn} />{failure.retries && <span className="du-operations-quiet"> · {w.tries(failure.retries.done, failure.retries.total)}</span>}</span>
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
            {shown.map((one) => <li key={one.id} data-result={one.result}><Icon name={one.result === "worked" ? "check" : one.result === "running" ? "circleDot" : "close"} size="sm" label={w.results[one.result]} /><span>{one.text}{one.description && <small>{one.description}</small>}</span><small><When at={one.at} /></small></li>)}
          </ol>
        </div>
      )}
      {options.length > 0 && onRecover && (
        <RadioGroup layout="cards" size="sm" columns={1} aria-label={w.ways} value={picked ?? null} disabled={!!act.busy} onChange={setPicked} options={options.map((one) => ({
          value: one.id, icon: one.icon, disabledReason: one.disabled, description: one.description, note: one.recommended ? words.recommended : undefined, label: one.danger ? <>{one.title}<Badge size="sm" tone="danger">{w.loses}</Badge></> : one.title,
        }))} />
      )}
      <Problem onClose={act.clear}>{act.error}</Problem>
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
