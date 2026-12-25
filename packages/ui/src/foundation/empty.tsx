import { useId, type HTMLAttributes, type ReactElement, type ReactNode } from "react";
import { Button, CopyButton } from "./button.tsx";
import { Disclosure } from "./disclosure.tsx";
import { Illustration, type IllustrationName } from "./illustration.tsx";
import { cx } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./empty.css";

export interface EmptyProps extends Omit<HTMLAttributes<HTMLDivElement>, "title"> {
  /** 一句话说清现在的处境。 */
  title: ReactNode;
  /** 接下来可以怎么做。 */
  description?: ReactNode;
  /** 画的名字，或自己的图。 */
  art?: IllustrationName | ReactElement;
  /** 主操作放第一个。 */
  actions?: ReactNode;
  /** page 占一整页；panel 放在侧栏或卡片里；line 只有一行。 */
  size?: "page" | "panel" | "line";
}

export function Empty({ title, description, art, actions, size = "panel", className, children, ...rest }: EmptyProps) {
  const id = useId();
  return (
    <div role="group" aria-labelledby={id} {...rest} className={cx("du-foundation-empty", `du-foundation-empty-${size}`, className)}>
      {size !== "line" && (typeof art === "string" ? <Illustration name={art} size={size === "page" ? 128 : 92} /> : art)}
      <div className="du-foundation-empty-words">
        <p id={id} className="du-foundation-empty-title">{title}</p>
        {description && <p className="du-foundation-empty-description">{description}</p>}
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
