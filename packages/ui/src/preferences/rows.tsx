import { useId, type ComponentPropsWithRef, type ReactNode } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Clamp } from "../foundation/text.tsx";
import { cx, type RootProps } from "../foundation/utils.ts";
import "./rows.css";

export interface SettingsPartProps extends Omit<ComponentPropsWithRef<"section">, "title"> {
  title: string;
  description?: ReactNode;
  /** 标题右侧的动作，例如“添加”。 */
  actions?: ReactNode;
}

/** 一页里的一段：标题、说明，下面放 SettingsRows 或别的内容。 */
export function SettingsPart({ title, description, actions, className, children, ...rest }: SettingsPartProps) {
  const id = useId();
  return <section aria-labelledby={id} {...rest} className={cx("du-preferences-block", className)}>
    <header>
      <div>
        <h3 id={id}>{title}</h3>
        {description && <p>{description}</p>}
      </div>
      {actions && <div className="du-preferences-acts">{actions}</div>}
    </header>
    {children}
  </section>;
}

export interface SettingsRowsProps extends ComponentPropsWithRef<"div"> {
  layout?: "rows" | "cards";
  /** 旁边没有标题时，读屏靠它知道这一组是什么。 */
  label?: string;
}

/** 一组设置，合在一个面里，行与行之间一条细线。 */
export function SettingsRows({ label, layout, className, ...rest }: SettingsRowsProps) {
  return <div role={label ? "group" : undefined} aria-label={label} {...rest} className={cx("du-preferences-rows", layout === "cards" && "du-preferences-cards", className)} />;
}

export interface SettingsRowProps extends Omit<ComponentPropsWithRef<"article">, "title"> {
  title: ReactNode;
  /** 标题后面的小字，例如值从哪里来。 */
  from?: ReactNode;
  /** 刚才那次改动的结果，紧跟着标题。 */
  state?: ReactNode;
  /** 标题下面的一句说明。 */
  description?: ReactNode;
  /** 右侧的控件和动作，窄了移到下面。 */
  control?: ReactNode;
  /** 此刻不能改的原因，停在控件上能看到。 */
  locked?: string;
}

/** 一条设置。改起来只要一步的，控件放 control；要写字的，把 SettingsDraft 放在里面。 */
export function SettingsRow({ title, from, state, description, control, locked, className, children, ...rest }: SettingsRowProps) {
  const id = useId();
  return <article tabIndex={-1} aria-labelledby={id} {...rest} className={cx("du-preferences-item", className)}>
    <div className="du-preferences-item-line">
      <div className="du-preferences-item-words">
        <div className="du-preferences-item-name"><span id={id} className="du-preferences-item-title">{title}</span>{state}{from && <span className="du-preferences-item-from">{from}</span>}</div>
        {description && <div className="du-preferences-item-note">{description}</div>}
      </div>
      {control && <div className="du-preferences-acts" title={locked}>{control}</div>}
    </div>
    {children && <div className="du-preferences-item-body">{children}</div>}
  </article>;
}

export interface SettingsEntryProps extends Omit<ComponentPropsWithRef<"section">, "title"> {
  title: string;
  /** 标题前的记号，例如头像。 */
  mark?: ReactNode;
  /** 收起时也看得见的一行。 */
  summary?: ReactNode;
  /** 不用展开就能按的控件，例如开关。 */
  actions?: ReactNode;
  open: boolean;
  /** 不给就一直是现在的样子，例如搜索替人打开的。 */
  onOpenChange?: (open: boolean) => void;
}

/** 一项里有好几条设置，就地展开。收起时里面的内容不画。 */
export function SettingsEntry({ title, mark, summary, actions, open, onOpenChange, className, children, ...rest }: SettingsEntryProps) {
  const id = useId();
  const words = <><span className="du-preferences-item-title">{title}</span>{summary && <span className="du-preferences-entry-summary">{summary}</span>}</>;
  return <section tabIndex={-1} aria-labelledby={id} {...rest} data-open={open || undefined} className={cx("du-preferences-entry", className)}>
    <div className="du-preferences-entry-head">
      {!onOpenChange && mark}
      <h4 id={id} className="du-preferences-entry-name">{onOpenChange
        ? <button type="button" aria-expanded={open} aria-controls={open ? id + "-body" : undefined} onClick={() => onOpenChange(!open)}>
          {mark}<span className="du-preferences-entry-label">{words}</span><Icon name="chevronRight" size="md" /></button>
        : <span>{words}</span>}</h4>
      {actions && <div className="du-preferences-acts">{actions}</div>}
    </div>
    {open && <div id={id + "-body"} className="du-preferences-entry-body">{children}</div>}
  </section>;
}

export interface SettingsValueProps extends RootProps {
  /** 原样显示，换行也留着。 */
  children: ReactNode;
  /** 先露几行。不给就全部显示。 */
  lines?: number;
}

/** 现在的值，放在那一条设置下面。 */
export function SettingsValue({ children, lines, className, style, ref }: SettingsValueProps) {
  return lines ? <Clamp ref={ref} style={style} lines={lines} className={cx("du-preferences-value", className)}>{children}</Clamp> : <div ref={ref} style={style} className={cx("du-preferences-value", className)}>{children}</div>;
}

export interface SettingsOrigin {
  /** 它与生效值的关系，例如“已被覆盖”。 */
  relation: ReactNode;
  /** 写在哪里。 */
  origin: ReactNode;
  value: ReactNode;
}

/** 这个值还在哪些地方写过，各写了什么。 */
export function SettingsOrigins({ label, items, className, style, ref }: { label?: string; items: readonly SettingsOrigin[] } & RootProps<HTMLUListElement>) {
  return items.length === 0 ? null : <ul style={style} ref={ref} aria-label={label} className={cx("du-preferences-origins", className)}>{items.map(({ relation, origin, value }, at) =>
    <li key={at}><span>{relation} · {origin}</span><div>{value}</div></li>)}</ul>;
}
