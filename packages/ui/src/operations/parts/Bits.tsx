// 各处都用的小部件：标签、进度、时间、人、空白和报错。
import { ChangeCount } from "../../foundation/ChangeCount.tsx";
import type { RootProps } from "../../foundation/utils.ts";
import { Callout } from "../../foundation/Feedback.tsx";
import { Person } from "../../foundation/Person.tsx";
import { SectionHead } from "../../foundation/Layout.tsx";
import type { AvatarSize } from "../../foundation/Avatar.tsx";
import { useEffect, useId, useRef, type ComponentPropsWithRef, type ReactNode } from "react";
import { clockText, HOUR, moment, momentText, spanParts } from "../core/time.ts";
import { useClock, useOperationsSettings, useWords } from "../Settings.tsx";
import type { Moment, Participant, Tone } from "../types.ts";
import { cx, ParticipantMark, useLatest, type IconName } from "./shared.ts";
import "../base.css";

export interface CardProps extends Omit<ComponentPropsWithRef<"section">, "title"> {
  title?: ReactNode;
  /** 标题下面的一行。 */
  description?: ReactNode;
  icon?: IconName;
  tone?: Tone;
  /** 标题右边。 */
  actions?: ReactNode;
  /** 内容贴边，列表用。 */
  flush?: boolean;
}

/** 有标题的一块。这个目录里成块的东西都是它。 */
export function Card({ title, description, icon, tone, actions, flush, className, children, ...rest }: CardProps) {
  const id = useId();
  return (
    <section {...(title ? { "aria-labelledby": id } : {})} {...rest} data-tone={tone} data-flush={flush || undefined} className={cx("du-operations du-operations-card", className)}>
      {(title || actions) && <SectionHead level={3} id={id} title={title} description={description} icon={icon} actions={actions} />}
      {children}
    </section>
  );
}

/** 用了多久。还在走时是一块表，停下来后是一句话。 */
export function Elapsed({ from, to, live }: { from?: Moment; to?: Moment; live?: boolean }) {
  const words = useWords(), start = moment(from), end = moment(to), ticking = !!live && end === undefined;
  const now = useClock(ticking && start !== undefined ? "second" : "minute");
  if (start === undefined || !ticking && end === undefined) return null;
  const long = Math.max(0, (end ?? now) - start);
  return <span className="du-operations-time" {...(ticking ? { role: "timer", "aria-live": "off" } : {})}>{ticking ? clockText(long) : words.span(spanParts(long))}</span>;
}

/** 倒数到某一刻。一小时以内走秒，更久只说几小时几分。到点叫一次 onDone。 */
export function CountdownText({ to, prefix, onDone, className, style, ref }: { to: Moment; prefix?: (time: string) => string; onDone?: () => void } & RootProps<HTMLSpanElement>) {
  const words = useWords(), at = moment(to), rough = useClock();
  const near = at !== undefined && at - rough < HOUR && at - rough > -HOUR;
  const now = useClock(near ? "second" : "minute"), left = at === undefined ? 0 : at - now, over = left <= 0;
  const told = useRef(false), tell = useLatest(onDone);
  useEffect(() => {
    if (!over) told.current = false;
    else if (!told.current) { told.current = true; tell(); }
  }, [over, tell]);
  if (at === undefined) return null;
  const said = over ? words.soon : left < HOUR ? clockText(left + 999) : words.span(spanParts(left));
  return <span style={style} ref={ref} className={cx("du-operations-time", className)} role="timer" aria-live="off">{over || !prefix ? said : prefix(said)}</span>;
}

/** 多久以前；隔天就写日期。悬停看完整时刻。 */
export function When({ at, ahead }: { at: Moment | undefined; /** 说的是将来的一刻。 */ ahead?: boolean }) {
  const { words, zone, locale } = useOperationsSettings(), now = useClock(), when = moment(at);
  if (when === undefined) return null;
  const full = momentText(when, now, zone, locale), since = now - when;
  const said = ahead || since > 24 * HOUR || since < -60_000 ? full : words.ago(Math.max(0, Math.floor(since / 60_000)));
  return <time className="du-operations-time" dateTime={new Date(when).toISOString()} title={full}>{said}</time>;
}

/** 头像加名字。maker 为真时跟上厂家和型号。 */
export const Who = ({ who, size = "xs", maker, role }: { who: Participant; size?: AvatarSize; maker?: boolean; role?: string }) =>
  <Person name={who.name} avatar={<ParticipantMark who={who} size={size} />} details={[role, maker && [who.maker, who.model].filter(Boolean).join(" ")]} />;

/** 刚才那一下没办成。没有话说就不画。 */
export const Problem = ({ children, onClose }: { children?: ReactNode; onClose?: () => void }) =>
  children ? <Callout size="sm" tone="danger" live onDismiss={onClose}>{children}</Callout> : null;

/** 改了几个文件、增减几行。 */
export function FileChanges({ files, added, removed }: { files?: number; added: number; removed: number }) {
  const words = useWords();
  return (
    <span className="du-operations-delta">
      {files !== undefined && <span>{words.files(files)}</span>}<ChangeCount added={added} removed={removed} />
    </span>
  );
}
