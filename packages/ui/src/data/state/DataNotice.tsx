import type { RootProps } from "../../foundation/utils.ts";
import type { ReactElement, ReactNode } from "react";
import { Button } from "../../foundation/Button.tsx";
import { Empty, type EmptyProps } from "../../foundation/Empty.tsx";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { useDataWords } from "../core/words.tsx";
import "../styles/base.css";

export type NoticeKind = "empty" | "filtered" | "error" | "denied" | "offline";

export interface DataNoticeProps extends RootProps {
  kind: NoticeKind;
  title?: ReactNode;
  /** 传空字符串就只留标题。 */
  description?: ReactNode;
  art?: EmptyProps["art"];
  /** 错误给重试，筛选无果给清除；没有就不显示按钮。返回 Promise 时按钮自己显示进行中。 */
  onAction?: (() => unknown) | undefined;
  actionLabel?: string;
  /** 占位小，用在小图表和卡片里。 */
  small?: boolean;
  children?: ReactNode;
}

const arts: Record<NoticeKind, NonNullable<EmptyProps["art"]>> = { empty: "inbox", filtered: "search", error: "broken", denied: "inbox", offline: "offline" };
const icons: Record<NoticeKind, IconName> = { empty: "inbox", filtered: "filter", error: "alert", denied: "lock", offline: "cloud" };

/** 没有内容可看的五种情形，各自说清是什么、下一步能做什么。 */
export function DataNotice({ kind, title, description, art, onAction, actionLabel, small, children, className, style, ref }: DataNoticeProps) {
  const w = useDataWords();
  const said = {
    empty: [w.empty, w.emptyNote, w.refresh], filtered: [w.noMatch, w.noMatchNote, w.clearFilters], error: [w.failed, w.failedNote, w.retry],
    denied: [w.denied, w.deniedNote, w.refresh], offline: [w.offline, w.offlineNote, w.retry],
  }[kind];
  const mark: ReactElement = <span className="du-data-notice-icon" data-kind={kind}><Icon name={icons[kind]} size="md" /></span>;
  return <Empty ref={ref} style={style} role={kind === "error" ? "alert" : "status"} className={className} art={art ?? (small || kind === "denied" ? mark : arts[kind])} title={title ?? said[0]} description={description ?? said[1]}
    actions={onAction && <Button size="sm" icon={kind === "error" || kind === "offline" ? "refresh" : undefined} action={onAction}>{actionLabel ?? said[2]}</Button>}>{children}</Empty>;
}
