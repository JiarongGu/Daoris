import { Person } from "../../foundation/person.tsx";
import { SkeletonRows } from "../../foundation/loading.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Section as Block } from "../../foundation/layout.tsx";
import { Children, type CSSProperties, type ReactNode } from "react";
import { Avatar, type AvatarSize } from "../../foundation/avatar.tsx";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { Badge } from "../../foundation/status.tsx";
import { cx, hueOf, type RootProps } from "../../foundation/utils.ts";
import type { Actor, OriginKind, Scope, ScopeKind } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import "./parts.css";

export interface SectionProps extends RootProps {
  title: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
  /** 标题级别，默认 2。 */
  level?: 2 | 3;
  children?: ReactNode;
}

/** 一段，里面按自己的宽度排。 */
export const Section = ({ className, ...rest }: SectionProps) => <Block gap={3} {...rest} className={cx("du-context", "du-context-section", className)} />;

export interface LoadProps {
  loading?: boolean | undefined;
  /** 已经有内容可看。有的话读取和失败都不清空它。 */
  filled: boolean;
  /** 没读到的原因。说不出原因就给空字符串。 */
  error?: string | undefined;
  onRetry?: () => void;
  children: ReactNode;
}

/** 读取、失败与内容三种画面的取舍。 */
export function Load({ loading, filled, error, onRetry, children }: LoadProps) {
  const { common: w } = useContextWords();
  const failed = error !== undefined && (
    <Callout size="sm" tone="danger" live title={w.failed} onRetry={onRetry}>{error}</Callout>
  );
  if (filled) return <>{failed}{children}</>;
  if (loading) return <SkeletonRows label={w.loading} />;
  return <>{failed || children}</>;
}

export const hueStyle = (hue: number): CSSProperties => ({ "--_hue": `var(--du-hue-${hue})`, "--_soft": `var(--du-hue-${hue}-soft)` }) as CSSProperties;

export const ActorMark = ({ actor, size = "sm" }: { actor: Actor; size?: AvatarSize }) =>
  <Avatar decorative kind={actor.kind === "agent" ? "agent" : "person"} name={actor.name} src={actor.avatarUrl} hue={actor.hue ?? hueOf(actor.id)} size={size} />;

export const ActorName = ({ actor, mark = true, role }: { actor: Actor; mark?: boolean; role?: boolean }) =>
  <Person name={actor.name} avatar={mark && <ActorMark actor={actor} size="xs" />} details={role ? [actor.role] : undefined} />;

export const scopeIcon: Record<ScopeKind, IconName> = { everywhere: "globe", project: "folder", role: "person", task: "checklist", conversation: "chat", path: "fileCode" };
export const originIcon: Record<OriginKind, IconName> = {
  conversation: "chat", person: "person", agent: "agent", task: "checklist", file: "fileText", web: "globe", setting: "settings", decision: "flag", memory: "bookmark", import: "download", review: "shieldCheck",
};

export interface ScopeTagProps extends RootProps<HTMLSpanElement> { scope: Scope; }

/** 这条内容管到哪里。 */
export function ScopeTag({ scope, className, style, ref }: ScopeTagProps) {
  const { common: w } = useContextWords();
  return <Badge ref={ref} style={style} icon={scopeIcon[scope.kind]} className={className} title={scope.label ? w.scope[scope.kind] : undefined}>{scope.label ?? w.scope[scope.kind]}</Badge>;
}

/** 一行零碎信息，中间用点隔开。空的自动略过。 */
export function Meta({ children, className, id, hidden }: { children: ReactNode; className?: string; id?: string; /** 只给看，不念。 */ hidden?: boolean }) {
  return <div id={id} aria-hidden={hidden || undefined} className={cx("du-context-meta", className)}>{Children.toArray(children).map((child, at) => <span key={at}>{child}</span>)}</div>;
}

/** 折叠的一段，原生 details，浏览器查找也能打开。 */
export function Fold({ summary, children, open, className }: { summary: ReactNode; children: ReactNode; open?: boolean; className?: string }) {
  return (
    <details className={cx("du-context-fold", className)} open={open}>
      <summary><Icon name="chevronRight" size="sm" />{summary}</summary>
      <div>{children}</div>
    </details>
  );
}
