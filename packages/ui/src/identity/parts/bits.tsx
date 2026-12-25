// 各处都用的小部件：处境、名字、倒数、报错、谁定的，还有列表里的一行。
import { useEffect, useId, useRef, useState, type ComponentPropsWithRef, type ReactNode } from "react";
import { concealHandle } from "../core/secret.ts";
import { linkLook } from "../core/state.ts";
import { countdown, toTime } from "../core/time.ts";
import type { IconSource, LinkState, Managed, Moment, Problem } from "../core/types.ts";
import { useAccessClock, useAccessSettings, useAccessWords } from "../settings.tsx";
import type { Reporting } from "./act.ts";
import { Avatar, Badge, Hint, Icon, IconButton, InlineMessage, Spinner, cx, useLatest, type AvatarSize } from "./shared.ts";
import "../styles/base.css";

export interface LinkStatusProps {
  state: LinkState;
  /** 换掉默认的说法。 */
  label?: string;
  size?: "sm" | "md";
}

/** 连接的处境。每种都有自己的形状，不靠颜色也分得清。 */
export function LinkStatus({ state, label, size = "md" }: LinkStatusProps) {
  const words = useAccessWords(), { icon, tone, moving } = linkLook[state];
  return <Badge tone={tone} size={size} icon={moving ? <Spinner size={size === "sm" ? "xs" : "xs"} /> : icon}>{label ?? words.states[state]}</Badge>;
}

/** 邮箱、手机号之类。开了遮挡只露头尾，按一下看这一个。 */
export function Handle({ children }: { children: string }) {
  const { conceal, words } = useAccessSettings(), [shown, show] = useState(false);
  if (!conceal) return <span className="du-identity-handle">{children}</span>;
  return (
    <button type="button" className="du-identity-handle du-identity-handle-hidden" aria-pressed={shown} aria-label={shown ? children : words.common.reveal} onClick={() => show(!shown)}>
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

export interface TimeLeftProps {
  to: Moment;
  /** 把剩下的时间写成一句话。 */
  say?: (left: string) => string;
  /** 到了那一刻叫一次。 */
  onEnd?: () => void;
}

/** 倒数。读屏不逐秒念。 */
export function TimeLeft({ to, say, onEnd }: TimeLeftProps) {
  const at = toTime(to), now = useAccessClock("second"), over = at !== undefined && at <= now;
  const told = useRef<number>(undefined), tell = useLatest(onEnd);
  useEffect(() => { if (over && told.current !== at) { told.current = at; tell(); } }, [over, at, tell]);
  if (at === undefined) return null;
  const left = countdown(at - now);
  return <span role="timer" aria-live="off" className="du-identity-time">{say ? say(left) : left}</span>;
}

/** 刚才那件事没办成。写在按下的地方旁边，可以关掉。 */
export function Trouble<E>({ of, at }: { of: Reporting<E>; at: string }) {
  const words = useAccessWords(), problem = of.problem(at);
  if (!problem) return null;
  return (
    <span className="du-identity-trouble">
      <InlineMessage tone="danger">{problem}</InlineMessage>
      <IconButton icon="close" size="xs" label={words.common.dismiss} hint={false} onClick={() => of.clear(at)} />
    </span>
  );
}

/** 两句接在一起时，中文标点后面不再空一格。 */
export const gap = (before: string) => (/[\u3001-\u303f\uff01-\uff65\u201d]$/u.test(before) ? "" : " ");

/** 能等、能补的用提醒色，真断了的才用红。 */
export const problemTone = (state: LinkState) => (linkLook[state].tone === "danger" ? "danger" as const : "warning" as const);

/** 宿主说的问题：先说发生了什么，再说怎么办，原文收着。 */
export function ProblemText({ problem, tone = "danger" }: { problem: Problem; tone?: "danger" | "warning" }) {
  const words = useAccessWords();
  return (
    <div className="du-identity-problem" data-tone={tone}>
      <span><strong>{problem.title}</strong>{problem.detail && gap(problem.title) + problem.detail}</span>
      {problem.raw && <details><summary>{words.common.raw}</summary><pre>{problem.raw}</pre></details>}
    </div>
  );
}

export interface PanelProps extends Omit<ComponentPropsWithRef<"section">, "title"> {
  title?: ReactNode;
  detail?: ReactNode;
  /** 标题右边的操作。 */
  aside?: ReactNode;
  level?: 2 | 3 | 4;
}

/** 有标题的一块。这个目录里成块的东西都是它，窄了自己换行。 */
export function Panel({ title, detail, aside, level = 3, className, children, ...rest }: PanelProps) {
  const id = useId(), Title = `h${level}` as const;
  return (
    <section {...(title ? { "aria-labelledby": id } : {})} {...rest} className={cx("du-identity du-identity-panel", className)}>
      {(title || aside) && (
        <header className="du-identity-head">
          <div>{title && <Title id={id}>{title}</Title>}{detail && <p>{detail}</p>}</div>
          {aside && <div className="du-identity-acts">{aside}</div>}
        </header>
      )}
      {children}
    </section>
  );
}

export interface ItemProps extends Omit<ComponentPropsWithRef<"li">, "title"> {
  /** 最前面，例如拖动的把手。 */
  lead?: ReactNode;
  mark?: ReactNode;
  title: ReactNode;
  tags?: ReactNode;
  /** 名字下面一行，用间隔号隔开。空的略过。 */
  detail?: readonly ReactNode[];
  /** 再下面：问题、说明、展开的内容。 */
  below?: ReactNode;
  /** 右边：处境与操作。窄了移到下面。 */
  side?: ReactNode;
  quiet?: boolean;
}

/** 列表里的一行。 */
export function Item({ lead, mark, title, tags, detail, below, side, quiet, className, ...rest }: ItemProps) {
  const parts = (detail ?? []).filter((part) => part !== undefined && part !== null && part !== false && part !== "");
  return (
    <li {...rest} data-quiet={quiet || undefined} className={cx("du-identity-item", className)}>
      {lead}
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
