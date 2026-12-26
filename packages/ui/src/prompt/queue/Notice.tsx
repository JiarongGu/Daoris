/* 贴在输入框上沿的一条：额度快用完、连接断了、这里有新版本。 */
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import { useNow } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { untilText } from "../core/format.ts";
import type { UsageWindow } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { Switch } from "../../forms/choice/Choice.tsx";
import "../styles/queue.css";

export interface ComposerNoticeProps extends RootProps {
  tone?: "neutral" | "accent" | "warning" | "danger";
  icon?: IconName;
  children: ReactNode;
  description?: ReactNode;
  /** 右边的按钮。 */
  actions?: ReactNode;
  onDismiss?: (() => void) | undefined;
}

export function ComposerNotice({ tone = "neutral", icon, children, description, actions, onDismiss, className, style, ref }: ComposerNoticeProps) {
  const words = usePromptWords();
  return (
    <div style={style} ref={ref} className={cx("du-prompt-notice", className)} data-tone={tone} role={tone === "danger" ? "alert" : "status"}>
      <Icon name={icon ?? (tone === "danger" ? "alert" : tone === "warning" ? "warning" : "info")} size="md" />
      <div className="du-prompt-notice-text"><span>{children}</span>{description && <small>{description}</small>}</div>
      {actions && <div className="du-prompt-notice-acts">{actions}</div>}
      {onDismiss && <button type="button" className="du-prompt-notice-close" aria-label={words.limit.dismiss} title={words.limit.dismiss} onClick={onDismiss}><Icon name="close" size="sm" /></button>}
    </div>
  );
}

export interface ComposerLimitNoticeProps extends RootProps {
  window: UsageWindow;
  /** 从用到多少开始提醒，默认 0.8。 */
  from?: number;
  /** 换账号、换模型，由应用给按钮。 */
  actions?: ReactNode;
  /** 重置后自动继续。 */
  resumes?: boolean;
  onResumesChange?: (resumes: boolean) => void;
  onDismiss?: () => void;
}

/** 额度的提醒。没有报告用量的不提醒；到了限额就不能关掉。 */
export function ComposerLimitNotice({ window, from = 0.8, actions, resumes, onResumesChange, onDismiss, className, style, ref }: ComposerLimitNoticeProps) {
  const words = usePromptWords();
  const now = useNow(15_000);
  if (window.used === undefined || window.used < from) return null;
  const reached = window.used >= 1;
  const when = window.resets === undefined ? "" : untilText(window.resets, now, words);
  return (
    <ComposerNotice className={className} style={style} ref={ref} tone={reached ? "danger" : "warning"} icon={reached ? "ban" : "chart"} actions={actions} onDismiss={reached ? undefined : onDismiss}
      description={<>
        {when && (reached && resumes ? words.limit.waiting(when) : words.resets(when))}
        {!reached && <MeterTrack label={window.label} share={window.used} tone="warning" />}
        {reached && onResumesChange && window.resets !== undefined && <Switch size="sm" label={words.limit.wait} checked={!!resumes} onChange={onResumesChange} />}
      </>}>
      {reached ? words.limit.reached(window.label) : words.limit.near(window.label, window.value ?? words.percent(window.used))}
    </ComposerNotice>
  );
}
