import type { HTMLAttributes, ReactNode } from "react";
import { Button } from "../../foundation/Button.tsx";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { useDelayed } from "../../foundation/hooks.ts";
import { Skeleton } from "../../foundation/Loading.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useDocumentWords } from "../words.tsx";
import "./states.css";

const bars: readonly (readonly [width: string, height: number, gap: number])[] = [
  ["62%", 30, 14], ["34%", 13, 34],
  ["97%", 14, 14], ["100%", 14, 14], ["93%", 14, 14], ["54%", 14, 38],
  ["40%", 21, 18], ["99%", 14, 14], ["95%", 14, 14], ["71%", 14, 24], ["100%", 150, 26],
  ["96%", 14, 14], ["88%", 14, 14],
];

/** 文章到来之前的样子。很快就好的不闪一下。 */
export function DocumentSkeleton({ delay = 160, className, ref, ...rest }: HTMLAttributes<HTMLDivElement> & { delay?: number } & Pick<RootProps, "ref">) {
  const words = useDocumentWords();
  const shown = useDelayed(true, delay);
  return (
    <div ref={ref} role="status" aria-label={words.loadingDocument} {...rest} className={cx("du-documents-skeleton", className)}>
      {shown && bars.map(([width, height, gap], at) => <Skeleton key={at} shape={height > 60 ? "block" : "text"} width={width} height={height} style={{ marginBottom: gap }} />)}
    </div>
  );
}

export type DocumentStateKind = "empty" | "failed" | "missing" | "denied" | "unsupported";

export interface DocumentStateProps extends Omit<HTMLAttributes<HTMLDivElement>, "title">, Pick<RootProps, "ref"> {
  kind: DocumentStateKind;
  /** 换掉默认的话。说清楚是哪一篇、为什么。 */
  title?: ReactNode;
  description?: ReactNode;
  /** 失败的原文，收在“原因”里，能选中复制。 */
  detail?: string | undefined;
  onRetry?: (() => unknown) | undefined;
  actions?: ReactNode;
}

const stateIcons: Record<DocumentStateKind, IconName> = { empty: "fileText", failed: "alert", missing: "search", denied: "lock", unsupported: "file" };

/** 没有文章可看时说明是哪一种情况，以及能做什么。 */
export function DocumentState({ kind, title, description: text, detail: description, onRetry, actions, className, ref, ...rest }: DocumentStateProps) {
  const words = useDocumentWords();
  const common = useWords();
  const said: Record<DocumentStateKind, [string, string]> = {
    empty: [words.emptyTitle, words.empty],
    failed: [words.failedTitle, words.failedText],
    missing: [words.missingTitle, words.missingText],
    denied: [words.deniedTitle, words.deniedText],
    unsupported: [words.unsupportedTitle, words.unsupportedText],
  };
  return (
    <div ref={ref} role={kind === "failed" ? "alert" : "status"} {...rest} className={cx("du-documents-state", className)} data-kind={kind}>
      <Icon name={stateIcons[kind]} size="xl" />
      <strong>{title ?? said[kind][0]}</strong>
      <p>{text ?? said[kind][1]}</p>
      {description && <code>{description}</code>}
      {(onRetry || actions) && <div>{onRetry && <Button size="sm" icon="refresh" action={() => onRetry()}>{common.retry}</Button>}{actions}</div>}
    </div>
  );
}

export interface DocumentNoticeProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  icon?: IconName;
  tone?: "info" | "warning";
  actions?: ReactNode;
}

/** 正文上方的一行：有新版本、正在离线看、只能读。不挡正文，也不替读者换内容。 */
export function DocumentNotice({ icon = "info", tone = "info", actions, className, children, ref, ...rest }: DocumentNoticeProps) {
  return (
    <div ref={ref} role="status" {...rest} className={cx("du-documents-notice", className)} data-tone={tone}>
      <Icon name={icon} size="md" /><span>{children}</span>{actions && <div>{actions}</div>}
    </div>
  );
}
