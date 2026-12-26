// 各处都用的小部件：处境、名字、倒数、报错、谁定的，还有列表里的一行。
import type { RootProps } from "../../foundation/utils.ts";
import { SectionHead } from "../../foundation/Layout.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { useEffect, useId, useRef, useState, type ComponentPropsWithRef, type ReactNode } from "react";
import { concealHandle } from "../core/secret.ts";
import { linkLook } from "../core/state.ts";
import { countdown, toTime } from "../core/time.ts";
import type { IconSource, LinkState, Managed, Moment, Problem } from "../core/types.ts";
import { useAccessClock, useAccessSettings, useAccessWords } from "../Settings.tsx";
import type { Reporting } from "./act.ts";
import { Avatar, Badge, Hint, Icon, Spinner, cx, useLatest, type AvatarSize } from "./shared.ts";
import "../styles/base.css";

export interface LinkStatusProps extends RootProps<HTMLSpanElement> {
  state: LinkState;
  /** 换掉默认的说法。 */
  label?: string;
  size?: "sm" | "md";
}

/** 连接的处境。每种都有自己的形状，不靠颜色也分得清。 */
export function LinkStatus({ state, label, size = "md", className, style, ref }: LinkStatusProps) {
  const words = useAccessWords(), { icon, tone, moving } = linkLook[state];
  return <Badge ref={ref} className={className} style={style} tone={tone} size={size} icon={moving ? <Spinner size={size === "sm" ? "xs" : "xs"} /> : icon}>{label ?? words.states[state]}</Badge>;
}

/** 邮箱、手机号之类。开了遮挡只露头尾，按一下看这一个。 */
export function Handle({ children, className, style }: { children: string } & Pick<RootProps, "className" | "style">) {
  const { conceal, words } = useAccessSettings(), [shown, show] = useState(false);
  if (!conceal) return <span style={style} className={cx("du-identity-handle", className)}>{children}</span>;
  return (
    <button style={style} type="button" className={cx("du-identity-handle du-identity-handle-hidden", className)} aria-pressed={shown} aria-label={shown ? children : words.common.reveal} onClick={() => show(!shown)}>
      {shown ? children : concealHandle(children)}<Icon name={shown ? "eyeOff" : "eye"} size="xs" />
    </button>
  );
}

/** 厂家、连接器、组织的方形记号。旁边总有名字，读屏不重复念。 */
export function Emblem({ name, icon, hue, picture, size = "md" }: { name: string; icon?: IconSource; hue?: number; picture?: string; size?: AvatarSize }) {
  return <Avatar name={name} src={picture} icon={icon} hue={hue} size={size} shape="square" decorative />;
}

/** 这一项由别人定。停在上面能看到说明。 */
export function ManagedMark({ managed }: { managed: Managed }) {
  const words = useAccessWords(), said = words.common.managedBy(managed.by);
  const mark = <span className="du-identity-managed" tabIndex={managed.note ? 0 : undefined}><Icon name="lock" size="xs" />{said}</span>;
  return managed.note ? <Hint content={managed.note}>{mark}</Hint> : mark;
}

export interface TimeLeftProps extends RootProps<HTMLSpanElement> {
  to: Moment;
  /** 把剩下的时间写成一句话。 */
  say?: (left: string) => string;
  /** 到了那一刻叫一次。 */
  onEnd?: () => void;
}

/** 倒数。读屏不逐秒念。 */
export function TimeLeft({ to, say, onEnd, className, style, ref }: TimeLeftProps) {
  const at = toTime(to), now = useAccessClock("second"), over = at !== undefined && at <= now;
  const told = useRef<number>(undefined), tell = useLatest(onEnd);
  useEffect(() => { if (over && told.current !== at) { told.current = at; tell(); } }, [over, at, tell]);
  if (at === undefined) return null;
  const left = countdown(at - now);
  return <span style={style} ref={ref} role="timer" aria-live="off" className={cx("du-identity-time", className)}>{say ? say(left) : left}</span>;
}

/** 刚才那件事没办成。写在按下的地方旁边，可以关掉。 */
export function Trouble({ of, at }: { of: Pick<Reporting<object>, "error" | "clear">; at: string }) {
  const problem = of.error(at);
  if (!problem) return null;
  return <Callout size="sm" tone="danger" live onDismiss={() => of.clear(at)}>{problem}</Callout>;
}

/** 两句接在一起时，中文标点后面不再空一格。 */
export const gap = (before: string) => (/[\u3001-\u303f\uff01-\uff65\u201d]$/u.test(before) ? "" : " ");

/** 能等、能补的用提醒色，真断了的才用红。 */
export const problemTone = (state: LinkState) => (linkLook[state].tone === "danger" ? "danger" as const : "warning" as const);

/** 宿主说的问题：先说发生了什么，再说怎么办，原文收着。 */
export function ProblemText({ error, tone = "danger", className, style, ref }: { error: Problem; tone?: "danger" | "warning" } & RootProps) {
  const words = useAccessWords();
  return (
    <div style={style} ref={ref} className={cx("du-identity-problem", className)} data-tone={tone}>
      <span><strong>{error.title}</strong>{error.description && gap(error.title) + error.description}</span>
      {error.raw && <details><summary>{words.common.raw}</summary><pre>{error.raw}</pre></details>}
    </div>
  );
}

export interface PanelProps extends Omit<ComponentPropsWithRef<"section">, "title"> {
  title?: ReactNode;
  description?: ReactNode;
  /** 标题右边的操作。 */
  actions?: ReactNode;
  level?: 2 | 3 | 4;
}

/** 有标题的一块。这个目录里成块的东西都是它，窄了自己换行。 */
export function Panel({ title, description, actions, level = 3, className, children, ...rest }: PanelProps) {
  const id = useId();
  return (
    <section {...(title ? { "aria-labelledby": id } : {})} {...rest} className={cx("du-identity du-identity-panel", className)}>
      {(title || actions) && (
        <SectionHead level={level} id={id} title={title} description={description} actions={actions} />
      )}
      {children}
    </section>
  );
}

export interface ItemProps extends Omit<ComponentPropsWithRef<"li">, "title"> {
  /** 最前面，例如拖动的把手。 */
  start?: ReactNode;
  mark?: ReactNode;
  title: ReactNode;
  tags?: ReactNode;
  /** 名字下面一行，用间隔号隔开。空的略过。 */
  description?: readonly ReactNode[];
  /** 再下面：问题、说明、展开的内容。 */
  below?: ReactNode;
  /** 右边：处境与操作。窄了移到下面。 */
  side?: ReactNode;
  quiet?: boolean;
}

/** 列表里的一行。 */
export function Item({ start, mark, title, tags, description, below, side, quiet, className, ...rest }: ItemProps) {
  const parts = (description ?? []).filter((part) => part !== undefined && part !== null && part !== false && part !== "");
  return (
    <li {...rest} data-quiet={quiet || undefined} className={cx("du-identity-item", className)}>
      {start}
      {mark && <span className="du-identity-item-mark">{mark}</span>}
      <div className="du-identity-item-main">
        <div className="du-identity-item-title">{title}{tags}</div>
        {parts.length > 0 && <div className="du-identity-item-detail">{parts.map((part, at) => <span key={at}>{part}</span>)}</div>}
        {below}
      </div>
      {side && <div className="du-identity-item-side">{side}</div>}
    </li>
  );
}
