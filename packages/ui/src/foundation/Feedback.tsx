import { useState, type HTMLAttributes, type ReactNode } from "react";
import { Collapse } from "./Disclosure.tsx";
import { Button, IconButton } from "./Button.tsx";
import { Icon, renderIcon, type IconName, type IconSource } from "./Icon.tsx";
import { cx, type Tone, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./feedback.css";

export const toneIcon: Record<Tone, IconName> = {
  neutral: "info", accent: "sparkle", success: "success", warning: "warning", danger: "alert", info: "info",
};

export interface CalloutProps extends Omit<HTMLAttributes<HTMLDivElement>, "title">, Pick<RootProps, "ref"> {
  tone?: Tone;
  /** sm 只有一条，贴在出事的地方旁边，按钮排在末尾；md 是正文当中的一段，按钮在下面。 */
  size?: "sm" | "md";
  title?: ReactNode;
  /** 换掉默认图标；false 不要图标。 */
  icon?: IconSource | false;
  /** 再试一次。返回 Promise 时按钮显示进行中。 */
  onRetry?: (() => unknown) | undefined;
  /** 别的可以做的事。 */
  actions?: ReactNode;
  /** 给了就能关掉。 */
  onDismiss?: (() => void) | undefined;
  /** 默认收起的细节，例如错误原文。 */
  details?: ReactNode;
  detailsLabel?: string;
  /** 出现时让读屏念出来。页面打开时就在的不要开。 */
  live?: boolean;
}

/** 放在内容当中的一段提醒。 */
export function Callout({ tone = "neutral", size = "md", title, icon, onRetry, actions: more, onDismiss, details, detailsLabel, live, className, children, ref, ...rest }: CalloutProps) {
  const words = useWords();
  const [open, setOpen] = useState(false);
  const actions = onRetry || more ? <>{onRetry && <Button size="sm" icon="refresh" action={onRetry}>{words.retry}</Button>}{more}</> : undefined;
  return (
    <div ref={ref} {...(live ? { role: tone === "danger" ? "alert" : "status" } : { role: "note" })} {...rest} data-size={size} className={cx("du-foundation-callout", `du-foundation-status-${tone}`, className)}>
      {icon !== false && <span className="du-foundation-callout-icon">{renderIcon(icon ?? toneIcon[tone], size === "sm" ? "md" : "lg")}</span>}
      <div className="du-foundation-callout-body">
        {title && <div className="du-foundation-callout-title">{title}</div>}
        {children && <div className="du-foundation-callout-words">{children}</div>}
        {details && (
          <>
            <button type="button" className="du-foundation-callout-more" aria-expanded={open} onClick={() => setOpen(!open)}>
              {detailsLabel ?? words.details}<Icon name={open ? "chevronUp" : "chevronDown"} size="sm" />
            </button>
            <Collapse open={open} lazy><div className="du-foundation-callout-details">{details}</div></Collapse>
          </>
        )}
        {actions && size === "md" && <div className="du-foundation-callout-actions">{actions}</div>}
      </div>
      {actions && size === "sm" && <div className="du-foundation-callout-actions">{actions}</div>}
      {onDismiss && <IconButton icon="close" label={words.close} size="xs" className="du-foundation-callout-close" onClick={onDismiss} />}
    </div>
  );
}

export interface BannerProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  tone?: Tone;
  icon?: IconSource | false;
  actions?: ReactNode;
  onDismiss?: (() => void) | undefined;
}

/** 横在窗口顶上的一条，说的是整个应用的处境，例如断网、有新版本。 */
export function Banner({ tone = "info", icon, actions, onDismiss, className, children, ref, ...rest }: BannerProps) {
  const words = useWords();
  return (
    <div ref={ref} role={tone === "danger" ? "alert" : "status"} {...rest} className={cx("du-foundation-banner", `du-foundation-status-${tone}`, className)}>
      {icon !== false && renderIcon(icon ?? toneIcon[tone], "md")}
      <div className="du-foundation-banner-words">{children}</div>
      {actions && <div className="du-foundation-banner-actions">{actions}</div>}
      {onDismiss && <IconButton icon="close" label={words.close} size="xs" onClick={onDismiss} />}
    </div>
  );
}

export interface InlineMessageProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  tone?: Tone;
  icon?: IconSource | false;
  live?: boolean;
}

/** 控件旁边的一句结果，例如“已保存”。 */
export function InlineMessage({ tone = "neutral", icon, live = true, className, children, ref, ...rest }: InlineMessageProps) {
  return (
    <span ref={ref} {...(live ? { role: tone === "danger" ? "alert" : "status" } : {})} {...rest} className={cx("du-foundation-message", `du-foundation-status-${tone}`, className)}>
      {icon !== false && renderIcon(icon ?? toneIcon[tone], "md")}
      <span>{children}</span>
    </span>
  );
}
