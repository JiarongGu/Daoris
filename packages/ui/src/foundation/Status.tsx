import type { CSSProperties, HTMLAttributes, KeyboardEvent, MouseEvent, ReactNode } from "react";
import { Icon, renderIcon, type IconName, type IconSize, type IconSource } from "./Icon.tsx";
import { Spinner } from "./Spinner.tsx";
import { chain, cx, type Tone, type RootProps } from "./utils.ts";
import { useWords, type WorkState } from "./words.tsx";
import "./status.css";

export interface BadgeProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  tone?: Tone;
  /** soft 是默认；outline 更轻；solid 只给最要紧的一个；media 盖在图片和影片上。 */
  variant?: "soft" | "outline" | "solid" | "media";
  size?: "sm" | "md";
  icon?: IconSource;
  dot?: boolean;
}

/** 说明一个东西是什么的小牌子，不能点。 */
export function Badge({ tone = "neutral", variant = "soft", size = "md", icon, dot, className, children, ref, ...rest }: BadgeProps) {
  return (
    <span ref={ref} {...rest} className={cx("du-foundation-badge", `du-foundation-badge-${variant}`, `du-foundation-badge-${size}`, `du-foundation-status-${tone}`, className)}>
      {dot && <span aria-hidden="true" className="du-foundation-badge-dot" />}
      {renderIcon(icon, size === "sm" ? "xs" : "sm")}
      <span>{children}</span>
    </span>
  );
}

export interface CounterProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  value: number;
  max?: number;
  tone?: Tone;
  /** 填色，用来提醒；默认只是安静的数字。 */
  strong?: boolean;
  /** 是零也显示。 */
  showZero?: boolean;
  /** 读屏听到的整句，例如“3 条未读”。 */
  label?: string;
}

export function Counter({ value, max = 99, tone = "neutral", strong, showZero, label, className, ref, ...rest }: CounterProps) {
  if (value <= 0 && !showZero) return null;
  const text = value > max ? `${max}+` : String(value);
  return (
    <span ref={ref} {...rest} className={cx("du-foundation-counter", strong && "du-foundation-counter-strong", `du-foundation-status-${tone}`, className)}>
      <span key={text} aria-hidden={label ? true : undefined}>{text}</span>
      {label && <span className="du-foundation-hidden">{label}</span>}
    </span>
  );
}

export interface TagProps extends Omit<HTMLAttributes<HTMLSpanElement>, "onClick" | "onSelect">, Pick<RootProps<HTMLSpanElement>, "ref"> {
  /** 1 到 8 号分类色，前面多一个色点；不给就是灰的。 */
  hue?: number | undefined;
  icon?: IconSource;
  size?: "sm" | "md";
  /** 给了就可以点，例如按这个标签筛选。 */
  onPress?: (event: MouseEvent<HTMLButtonElement>) => void;
  selected?: boolean;
  /** 给了就有移除按钮；焦点在上面时 Delete 与退格也能移除。 */
  onRemove?: () => void;
  /** 移除按钮的读屏名字，默认“移除 + 标签文字”。 */
  removeLabel?: string;
  disabled?: boolean;
  children: ReactNode;
}

/** 可以点、可以移除的标签。 */
export function Tag({ hue, icon, size = "md", onPress, selected, onRemove, removeLabel, disabled, className, style, children, ref, ...rest }: TagProps) {
  const words = useWords();
  const onKeyDown = (event: KeyboardEvent) => {
    if (!onRemove || disabled || (event.key !== "Delete" && event.key !== "Backspace")) return;
    event.preventDefault();
    onRemove();
  };
  const body = <>{hue && !icon && <span aria-hidden="true" className="du-foundation-tag-dot" />}{renderIcon(icon, "sm")}<span className="du-foundation-tag-words">{children}</span></>;
  return (
    <span ref={ref} {...rest} data-selected={selected || undefined} data-disabled={disabled || undefined} onKeyDown={chain(rest.onKeyDown, onKeyDown)}
      style={hue ? { "--_tint": `var(--du-hue-${hue})`, ...style } as CSSProperties : style}
      className={cx("du-foundation-tag", `du-foundation-tag-${size}`, Boolean(onPress) && "du-foundation-tag-pressable", className)}>
      {onPress
        ? <button type="button" disabled={disabled} {...(selected === undefined ? {} : { "aria-pressed": selected })} className="du-foundation-tag-body" onClick={onPress}>{body}</button>
        : <span className="du-foundation-tag-body">{body}</span>}
      {onRemove && (
        <button type="button" disabled={disabled} className="du-foundation-tag-remove" onClick={onRemove}
          aria-label={removeLabel ?? (typeof children === "string" ? `${words.remove} ${children}` : words.remove)}>
          <Icon name="close" size="xs" />
        </button>
      )}
    </span>
  );
}

export interface StatusDotProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  tone?: Tone;
  /** 向外扩散的一圈，表示此刻正在发生。一屏不要超过一两个。 */
  live?: boolean;
  size?: "sm" | "md";
  /** 单独出现时必须说明。 */
  label?: string;
}

export function StatusDot({ tone = "neutral", live, size = "md", label, className, style, ref, ...rest }: StatusDotProps) {
  return (
    <span ref={ref} {...(label ? { role: "img", "aria-label": label } : { "aria-hidden": true })} {...rest} style={style} data-size={size}
      className={cx("du-foundation-dot", live && "du-foundation-dot-live", `du-foundation-status-${tone}`, className)} />
  );
}

/** 每种处境的记号与语气，别处要画同样的状态时从这里取。 */
export const stateLook: Record<WorkState, { icon: IconName; tone: Tone }> = {
  draft: { icon: "circleDashed", tone: "neutral" },
  queued: { icon: "clock", tone: "neutral" },
  running: { icon: "circle", tone: "accent" },
  waiting: { icon: "circleDot", tone: "warning" },
  paused: { icon: "circlePause", tone: "neutral" },
  done: { icon: "success", tone: "success" },
  failed: { icon: "failure", tone: "danger" },
  cancelled: { icon: "ban", tone: "neutral" },
};

export interface StateMarkProps extends Omit<HTMLAttributes<HTMLSpanElement>, "children">, Pick<RootProps<HTMLSpanElement>, "ref"> {
  state: WorkState;
  /** 换掉默认的说法。 */
  label?: string;
  /** 只画记号，说法给读屏。 */
  iconOnly?: boolean;
  size?: IconSize;
}

/** 工作状态的记号加文字。每种形状都不同，不靠颜色也分得清。 */
export function StateMark({ state, label, iconOnly, size = "md", className, ref, ...rest }: StateMarkProps) {
  const words = useWords();
  const { icon, tone } = stateLook[state];
  const said = label ?? words.states[state];
  return (
    <span ref={ref} {...rest} className={cx("du-foundation-state", `du-foundation-status-${tone}`, className)}>
      {state === "running" ? <Spinner size={size} /> : <Icon name={icon} size={size} />}
      <span className={iconOnly ? "du-foundation-hidden" : "du-foundation-state-words"}>{said}</span>
    </span>
  );
}
