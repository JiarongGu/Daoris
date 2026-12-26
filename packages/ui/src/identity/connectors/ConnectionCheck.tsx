import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { CheckStep, Moment } from "../core/types.ts";
import { useAccessWords } from "../settings.tsx";
import { Button, Icon, Spinner, Timestamp, type IconName } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/connectors.css";

const marks: Record<CheckStep["state"], { icon: IconName; tone: string }> = {
  waiting: { icon: "circleDashed", tone: "neutral" }, running: { icon: "circle", tone: "accent" }, passed: { icon: "success", tone: "success" },
  warned: { icon: "warning", tone: "warning" }, failed: { icon: "failure", tone: "danger" }, skipped: { icon: "minus", tone: "neutral" },
};

export interface ConnectionCheckProps extends RootProps {
  steps: readonly CheckStep[];
  busy?: boolean;
  checkedAt?: Moment;
  onRun?: () => void;
  onFix?: (step: string, fix: string) => void;
}

/** 一步一步试连接：地址通不通、登录认不认、能不能列出工具。停在哪一步，就在哪一步说怎么修。 */
export function ConnectionCheck({ steps, busy, checkedAt, onRun, onFix, className, style, ref }: ConnectionCheckProps) {
  const w = useAccessWords().check, bad = steps.filter((step) => step.state === "failed").length, warned = steps.some((step) => step.state === "warned"), done = !busy && steps.length > 0 && steps.every((step) => step.state !== "waiting" && step.state !== "running");
  return (
    <div style={style} ref={ref} className={cx("du-identity-check", className)}>
      <header role="status">
        <span>{busy ? w.running : bad ? w.failed(bad) : done ? (warned ? w.warned : w.passed) : w.idle}{done && checkedAt !== undefined && <small><Timestamp at={checkedAt} /></small>}</span>
        {onRun && <Button size="sm" icon="refresh" busy={busy} onClick={onRun}>{done ? w.again : w.run}</Button>}
      </header>
      {steps.length > 0 && (
        <ol>
          {steps.map((step) => (
            <li key={step.id} data-tone={marks[step.state].tone}>
              {step.state === "running" ? <Spinner size="md" /> : <Icon name={marks[step.state].icon} size="md" label={w.states[step.state]} />}
              <div><span>{step.title}</span>{step.description && <small>{step.description}</small>}</div>
              {step.took !== undefined && <span className="du-identity-time">{step.took < 1000 ? `${Math.round(step.took)} ms` : `${(step.took / 1000).toFixed(1)} s`}</span>}
              {step.fix && onFix && <Button size="xs" onClick={() => onFix(step.id, step.fix!.id)}>{step.fix.label}</Button>}
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}
