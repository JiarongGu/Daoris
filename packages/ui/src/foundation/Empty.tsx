import { useId, type HTMLAttributes, type ReactElement, type ReactNode } from "react";
import { Button, CopyButton } from "./Button.tsx";
import { Disclosure } from "./Disclosure.tsx";
import { Illustration, type IllustrationName } from "./Illustration.tsx";
import { renderIcon, type IconSource } from "./Icon.tsx";
import { Spinner } from "./Spinner.tsx";
import { cx, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./empty.css";

export interface EmptyProps extends Omit<HTMLAttributes<HTMLDivElement>, "title">, Pick<RootProps, "ref"> {
  /** 一句话说清现在的处境。 */
  title: ReactNode;
  /** 接下来可以怎么做。 */
  description?: ReactNode;
  /** 画的名字，或自己的图。 */
  art?: IllustrationName | ReactElement;
  /** 不要画，只要一个图标。 */
  icon?: IconSource | undefined;
  /** 坏了用 danger，读屏会马上念。 */
  tone?: "neutral" | "danger" | undefined;
  /** 还在等：图标换成转圈。 */
  busy?: boolean | undefined;
  /** 撑满所在的区域，居中。 */
  fill?: boolean | undefined;
  /** 主操作放第一个。 */
  actions?: ReactNode;
  /** page 占一整页；panel 放在侧栏或卡片里；line 只有一行。 */
  layout?: "page" | "panel" | "line";
}

export function Empty({ title, description, art, icon, tone = "neutral", busy, fill, actions, layout = "panel", className, children, ref, ...rest }: EmptyProps) {
  const id = useId();
  return (
    <div ref={ref} {...(tone === "danger" ? { role: "alert" } : busy ? { role: "status" } : { role: "group", "aria-labelledby": id })} aria-busy={busy} {...rest} data-tone={tone} data-fill={fill || undefined} className={cx("du-foundation-empty", `du-foundation-empty-${layout}`, className)}>
      {busy ? <Spinner size={layout === "line" ? "sm" : "lg"} /> : icon && (layout === "line" ? renderIcon(icon, "md") : <span className="du-foundation-empty-icon">{renderIcon(icon, "xl")}</span>)}
      {layout !== "line" && (typeof art === "string" ? <Illustration name={art} size={layout === "page" ? 128 : 92} /> : art)}
      <div className="du-foundation-empty-words">
        <p id={id} className="du-foundation-empty-title">{title}</p>
        {description && <div className="du-foundation-empty-description">{description}</div>}
      </div>
      {actions && <div className="du-foundation-empty-actions">{actions}</div>}
      {children}
    </div>
  );
}

export interface ErrorStateProps extends Omit<EmptyProps, "art"> {
  art?: EmptyProps["art"];
  /** 返回 Promise 时，按钮在完成前显示进行中。 */
  onRetry?: () => unknown;
  retryLabel?: string;
  /** 错误原文，默认收起，可以复制给别人看。 */
  detail?: string;
}

/** 没能拿到内容。先说发生了什么，再给能做的事，原文收在下面。 */
export function ErrorState({ art = "broken", onRetry, retryLabel, detail, actions, children, ...rest }: ErrorStateProps) {
  const words = useWords();
  return (
    <Empty role="alert" {...rest} art={art}
      actions={onRetry || actions ? <>{onRetry && <Button icon="refresh" action={onRetry}>{retryLabel ?? words.retry}</Button>}{actions}</> : undefined}>
      {detail && (
        <Disclosure title={words.details} className="du-foundation-empty-detail">
          <pre>{detail}</pre>
          <CopyButton value={detail} variant="outline" size="xs">{words.copy}</CopyButton>
        </Disclosure>
      )}
      {children}
    </Empty>
  );
}
