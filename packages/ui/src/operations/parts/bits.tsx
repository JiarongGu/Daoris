// 各处都用的小部件：标签、进度、时间、人、空白和报错。
import type { AvatarSize } from "../../foundation/avatar.tsx";
import { useEffect, useId, useRef, type ComponentPropsWithRef, type ReactNode } from "react";
import { clockText, HOUR, moment, momentText, spanParts } from "../core/time.ts";
import { useClock, useOperationsSettings, useWords } from "../settings.tsx";
import type { Moment, Participant, Tone } from "../types.ts";
import { cx, Icon, IconButton, ParticipantMark, useLatest, type IconName } from "./shared.ts";
import "../base.css";

export interface CardProps extends Omit<ComponentPropsWithRef<"section">, "title"> {
  title?: ReactNode;
  /** 标题下面的一行。 */
  note?: ReactNode;
  icon?: IconName;
  tone?: Tone;
  /** 标题右边。 */
  aside?: ReactNode;
  /** 内容贴边，列表用。 */
  flush?: boolean;
}

/** 有标题的一块。这个目录里成块的东西都是它。 */
export function Card({ title, note, icon, tone, aside, flush, className, children, ...rest }: CardProps) {
  const id = useId();
  return (
    <section {...(title ? { "aria-labelledby": id } : {})} {...rest} data-tone={tone} data-flush={flush || undefined} className={cx("du-operations du-operations-card", className)}>
      {(title || aside) && (
        <header className="du-operations-head">
          {icon && <span className="du-operations-head-icon"><Icon name={icon} size="md" /></span>}
          <div className="du-operations-head-words">
            <h3 id={id}>{title}</h3>
            {note && <p>{note}</p>}
          </div>
          {aside && <div className="du-operations-head-aside">{aside}</div>}
        </header>
      )}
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
export function Countdown({ to, prefix, onDone }: { to: Moment; prefix?: (time: string) => string; onDone?: () => void }) {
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
  return <span className="du-operations-time" role="timer" aria-live="off">{over || !prefix ? said : prefix(said)}</span>;
}

/** 多久以前；隔天就写日期。悬停看完整时刻。 */
export function When({ at, ahead }: { at: Moment | undefined; /** 说的是将来的一刻。 */ ahead?: boolean }) {
  const { words, zone, locale } = useOperationsSettings(), now = useClock(), when = moment(at);
  if (when === undefined) return null;
  const full = momentText(when, now, zone, locale), since = now - when;
  const said = ahead || since > 12 * HOUR || since < -60_000 ? full : words.ago(Math.max(0, Math.floor(since / 60_000)));
  return <time className="du-operations-time" dateTime={new Date(when).toISOString()} title={full}>{said}</time>;
}

/** 头像加名字。maker 为真时跟上厂家和型号。 */
export function Who({ who, size = "xs", maker, role }: { who: Participant; size?: AvatarSize; maker?: boolean; role?: string }) {
  const quiet = [role, maker && [who.maker, who.model].filter(Boolean).join(" ")].filter((part): part is string => !!part && part !== who.name);
  return (
    <span className="du-operations-who">
      <ParticipantMark who={who} size={size} />
      <span className="du-operations-who-name">{who.name}</span>
      {quiet.map((part) => <small key={part}>{part}</small>)}
    </span>
  );
}

export function Problem({ children, onClose }: { children?: ReactNode; onClose?: () => void }) {
  const words = useWords();
  if (!children) return null;
  return (
    <p className="du-operations-problem" role="alert">
      <Icon name="alert" size="md" /><span>{children}</span>
      {onClose && <IconButton size="xs" icon="close" label={words.close} hint={false} onClick={onClose} />}
    </p>
  );
}

/** 增删行数。颜色之外还有正负号，不靠颜色也读得出来。 */
export function Delta({ files, added, removed }: { files?: number; added: number; removed: number }) {
  const words = useWords();
  return (
    <span className="du-operations-delta" aria-label={words.changes(files, added, removed)}>
      {files !== undefined && <span>{words.files(files)}</span>}<ins>+{added}</ins><del>−{removed}</del>
    </span>
  );
}
