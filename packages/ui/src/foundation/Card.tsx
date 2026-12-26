import { useId, type ComponentPropsWithRef, type CSSProperties, type MouseEvent, type ReactNode } from "react";
import { CopyButton } from "./Button.tsx";
import { Icon, renderIcon, type IconSource } from "./Icon.tsx";
import { Truncate } from "./Text.tsx";
import { cx, type Tone } from "./utils.ts";
import "./card.css";

export interface CardProps extends Omit<ComponentPropsWithRef<"article">, "title"> {
  title?: ReactNode;
  description?: ReactNode;
  icon?: IconSource;
  /** 顶上的图，顶到边。 */
  media?: ReactNode;
  /** 右上角的操作。整张卡可以点时，它们仍然单独可点。 */
  actions?: ReactNode;
  footer?: ReactNode;
  /** 整张卡可以点。真正的按钮是标题，读屏只会念到一次。 */
  onPress?: (event: MouseEvent<HTMLElement>) => void;
  /** 整张卡是一个链接。 */
  href?: string;
  /** 给了就是可选择的卡。 */
  selected?: boolean;
  disabled?: boolean;
  size?: "sm" | "md";
}

export function Card({ title, description, icon, media, actions, footer, onPress, href, selected, disabled, size = "md", className, children, ...rest }: CardProps) {
  const id = useId();
  const pressable = Boolean(onPress || href);
  const heading = href && !disabled
    ? <a href={href} className="du-foundation-card-press" onClick={onPress}>{title}</a>
    : pressable
      ? <button type="button" disabled={disabled} {...(selected === undefined ? {} : { "aria-pressed": selected })} className="du-foundation-card-press" onClick={onPress}>{title}</button>
      : title;
  return (
    <article {...(title ? { "aria-labelledby": id } : {})} {...rest} data-selected={selected || undefined} data-disabled={disabled || undefined}
      className={cx("du-foundation-card", `du-foundation-card-${size}`, pressable && "du-foundation-card-pressable", className)}>
      {media && <div className="du-foundation-card-media">{media}</div>}
      <div className="du-foundation-card-inner">
        {(title || icon || actions) && (
          <header className="du-foundation-card-head">
            {icon && <span className="du-foundation-card-icon">{renderIcon(icon, "lg")}</span>}
            <div className="du-foundation-card-words">
              {title && <div id={id} className="du-foundation-card-title">{heading}</div>}
              {description && <div className="du-foundation-card-description">{description}</div>}
            </div>
            {selected && !actions && <Icon name="check" size="md" className="du-foundation-card-check" />}
            {actions && <div className="du-foundation-card-actions">{actions}</div>}
          </header>
        )}
        {children && <div className="du-foundation-card-body">{children}</div>}
        {footer && <footer className="du-foundation-card-footer">{footer}</footer>}
      </div>
    </article>
  );
}

export interface Fact {
  term: ReactNode;
  value: ReactNode;
  /** 给了就在值后面放复制按钮，true 表示复制 value 本身。 */
  copy?: string | true;
  key?: string;
  /** 路径、编号这类用等宽字。 */
  mono?: boolean;
  /** 分几列时占满整行。 */
  wide?: boolean;
}

export interface FactsProps extends Omit<ComponentPropsWithRef<"dl">, "children"> {
  items: readonly Fact[];
  /** 名字一栏的宽度。 */
  termWidth?: number;
  /** 名字在旁边，还是在值的上面。 */
  layout?: "side" | "stack";
  /** 一行放几对，窄了自动变少。 */
  columns?: 1 | 2 | 3;
}

/** 名字和值，一行一条。没有值的写“—”，不留空白。 */
export function Facts({ items, termWidth = 112, layout = "side", columns = 1, className, style, ...rest }: FactsProps) {
  return (
    <dl {...rest} data-layout={layout} data-columns={columns > 1 ? columns : undefined} className={cx("du-foundation-facts", className)} style={{ "--_term": `${termWidth}px`, ...style } as CSSProperties}>
      {items.map(({ term, value, copy, key, mono, wide }, at) => {
        const missing = value === undefined || value === null || value === "";
        const text = copy === true ? (typeof value === "string" || typeof value === "number" ? String(value) : undefined) : copy;
        return (
          <div key={key ?? (typeof term === "string" ? term : at)} className="du-foundation-fact" data-mono={mono || undefined} data-wide={wide || undefined}>
            <dt>{term}</dt>
            <dd>
              {missing ? <span className="du-foundation-fact-none">—</span> : typeof value === "string" && text ? <Truncate at="middle">{value}</Truncate> : <span className="du-foundation-fact-value">{value}</span>}
              {text && !missing && <CopyButton value={text} size="xs" className="du-foundation-fact-copy" />}
            </dd>
          </div>
        );
      })}
    </dl>
  );
}

export interface StatProps extends Omit<ComponentPropsWithRef<"div">, "children"> {
  label: ReactNode;
  value: ReactNode;
  unit?: ReactNode;
  /** 与之前相比，例如“+12%”。好坏由 tone 决定，不由正负号猜。 */
  change?: ReactNode;
  trend?: "up" | "down" | "flat";
  tone?: Tone;
  description?: ReactNode;
}

/** 一个要紧的数字。 */
export function Stat({ label, value, unit, change, trend, tone = "neutral", description, className, ...rest }: StatProps) {
  return (
    <div {...rest} className={cx("du-foundation-stat", className)}>
      <div className="du-foundation-stat-label">{label}</div>
      <div className="du-foundation-stat-line">
        <span className="du-foundation-stat-value">{value}</span>
        {unit && <span className="du-foundation-stat-unit">{unit}</span>}
        {change && (
          <span className={cx("du-foundation-stat-change", `du-foundation-status-${tone}`)}>
            {trend && <Icon name={trend === "up" ? "arrowUp" : trend === "down" ? "arrowDown" : "minus"} size="xs" />}{change}
          </span>
        )}
      </div>
      {description && <div className="du-foundation-stat-note">{description}</div>}
    </div>
  );
}
