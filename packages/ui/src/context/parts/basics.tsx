import { Children, useId, type CSSProperties, type ReactNode } from "react";
import { Avatar, type AvatarSize } from "../../foundation/avatar.tsx";
import { Button } from "../../foundation/button.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { Icon, renderIcon, type IconName, type IconSource } from "../../foundation/icon.tsx";
import { Badge } from "../../foundation/status.tsx";
import { cx, hueOf, type Tone } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { hits } from "../core/text.ts";
import { fullTime, relativeTime, toDate } from "../core/time.ts";
import type { Actor, LoadStatus, OriginKind, RootProps, Scope, ScopeKind, TimeInput } from "../core/types.ts";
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

export function Section({ title, description, actions, level = 2, children, className, id }: SectionProps) {
  const own = useId();
  const Heading = level === 2 ? "h2" : "h3";
  return (
    <section id={id} aria-labelledby={own} className={cx("du-context", "du-context-section", className)}>
      <header className="du-context-section-head">
        <div className="du-context-grow">
          <Heading id={own}>{title}</Heading>
          {description && <p>{description}</p>}
        </div>
        {actions && <div className="du-context-actions">{actions}</div>}
      </header>
      {children}
    </section>
  );
}

const noticeIcon: Record<Tone, IconName> = { neutral: "info", accent: "sparkle", success: "success", warning: "warning", danger: "failure", info: "info" };

export interface NoticeProps { tone?: Tone; title?: ReactNode; icon?: IconSource | false; children?: ReactNode; actions?: ReactNode; live?: boolean; className?: string }

export function Notice({ tone = "neutral", title, icon, children, actions, live, className }: NoticeProps) {
  return (
    <div className={cx("du-context-notice", className)} data-tone={tone} {...(live ? { role: tone === "danger" ? "alert" : "status" } : {})}>
      {icon !== false && renderIcon(icon ?? noticeIcon[tone], "md")}
      <div className="du-context-grow">
        {title && <div className="du-context-strong">{title}</div>}
        {children && <div className="du-context-notice-text">{children}</div>}
      </div>
      {actions && <div className="du-context-actions">{actions}</div>}
    </div>
  );
}

export function Skeleton({ rows = 4, tall }: { rows?: number; tall?: boolean }) {
  return (
    <div className="du-context-skeleton" aria-hidden="true">
      {Array.from({ length: rows }, (_, at) => <div key={at} data-tall={tall || undefined}><i /><span style={{ width: `${[62, 78, 48, 70][at % 4]}%` }} /><span style={{ width: `${[38, 26, 44, 30][at % 4]}%` }} /></div>)}
    </div>
  );
}

export interface LoadProps {
  status: LoadStatus;
  /** 已经有内容可看。有的话读取和失败都不清空它。 */
  filled: boolean;
  error?: string;
  onRetry?: () => void;
  tall?: boolean;
  children: ReactNode;
}

/** 读取、失败与内容三种画面的取舍。 */
export function Load({ status, filled, error, onRetry, tall, children }: LoadProps) {
  const { common: w } = useContextWords();
  const failed = status === "error" && (
    <Notice tone="danger" live title={w.failed} actions={onRetry && <Button size="sm" icon="refresh" onClick={onRetry}>{w.retry}</Button>}>{error}</Notice>
  );
  if (filled) return <>{failed}{children}</>;
  if (status === "loading") return <div role="status" aria-label={w.loading}><Skeleton tall={tall} /></div>;
  return <>{failed || children}</>;
}

/** 一段正在进行的进度；不给 value 是不知道还要多久。 */
export function Progress({ value, label }: { value?: number; label: string }) {
  const known = value !== undefined;
  return (
    <div role="progressbar" aria-label={label} {...(known ? { "aria-valuemin": 0, "aria-valuemax": 100, "aria-valuenow": Math.round(value * 100) } : {})} className="du-context-meter du-context-meter-thin" data-tone="accent" data-moving={!known || undefined}>
      <span style={known ? { width: `${Math.min(1, Math.max(0, value)) * 100}%` } : undefined} />
    </div>
  );
}

export const hueStyle = (hue: number): CSSProperties => ({ "--_hue": `var(--du-hue-${hue})`, "--_soft": `var(--du-hue-${hue}-soft)` }) as CSSProperties;

export function ActorMark({ actor, size = "sm" }: { actor: Actor; size?: AvatarSize }) {
  const agent = actor.kind === "agent";
  return <Avatar decorative name={actor.name} src={actor.avatarUrl} hue={actor.hue ?? hueOf(actor.id)} icon={agent ? "agent" : undefined} shape={agent ? "square" : "circle"} size={size} />;
}

export function ActorName({ actor, mark = true, role }: { actor: Actor; mark?: boolean; role?: boolean }) {
  return <span className="du-context-by">{mark && <ActorMark actor={actor} size="xs" />}<span>{actor.name}</span>{role && actor.role && <span className="du-context-faint">{actor.role}</span>}</span>;
}

/** 相对时间，悬停看准确时间，自己会走。 */
export function Moment({ at, prefix, className }: { at: TimeInput; prefix?: string; className?: string }) {
  const { locale, justNow } = useWords();
  const now = useNow(60_000);
  const date = toDate(at);
  if (Number.isNaN(date.getTime())) return null;
  return <time dateTime={date.toISOString()} title={fullTime(date, locale)} className={cx("du-context-time", className)}>{prefix}{relativeTime(date, now, locale, justNow)}</time>;
}

/** 把命中的字标出来。 */
export function Marked({ text, query = "" }: { text: string; query?: string }) {
  if (!query.trim()) return <>{text}</>;
  return <>{hits(text, query).map((part, at) => (part.hit ? <mark key={at} className="du-context-mark">{part.text}</mark> : part.text))}</>;
}

export const scopeIcon: Record<ScopeKind, IconName> = { everywhere: "globe", project: "folder", role: "person", task: "checklist", conversation: "chat", path: "fileCode" };
export const originIcon: Record<OriginKind, IconName> = {
  conversation: "chat", person: "person", agent: "agent", task: "checklist", file: "fileText", web: "globe", setting: "settings", decision: "flag", memory: "bookmark", import: "download", review: "shieldCheck",
};

export interface ScopeTagProps { scope: Scope; className?: string }

/** 这条内容管到哪里。 */
export function ScopeTag({ scope, className }: ScopeTagProps) {
  const { common: w } = useContextWords();
  return <Badge icon={scopeIcon[scope.kind]} className={className} title={scope.label ? w.scope[scope.kind] : undefined}>{scope.label ?? w.scope[scope.kind]}</Badge>;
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
