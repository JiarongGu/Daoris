import { useEffect, useId, useRef, useState, type HTMLAttributes, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { useArtifactWords } from "../words.tsx";
import type { Actor, When } from "../types.ts";
import { useAct } from "./act.ts";
import { fullTime, relativeTime, toDate } from "./format.ts";
import { cx, Hint, Icon, IconButton, isComposing, renderIcon, useNow, useRoving, useSharedWords, type IconSource, Avatar } from "./foundation.ts";
import "./parts.css";

/* ---------- 几选一 ---------- */

export interface SegmentOption<T extends string = string> {
  value: T;
  label: string;
  icon?: IconSource | undefined;
  hint?: string | undefined;
  shortcut?: string | undefined;
  disabled?: boolean | undefined;
  /** 角上的数字，例如问题条数。 */
  count?: number | undefined;
}

export interface SegmentedProps<T extends string> {
  label: string;
  value: T;
  options: readonly SegmentOption<T>[];
  onChange: (value: T) => void;
  /** 只画图标，名字放进提示。 */
  iconOnly?: boolean | undefined;
  /** tabs 用在切换一块内容；radio 用在选一个值。 */
  as?: "radio" | "tabs" | undefined;
  /** 做成标签页时，对应内容的 id。 */
  panelId?: string | undefined;
  size?: "sm" | "md" | undefined;
  block?: boolean | undefined;
  className?: string | undefined;
}

export function Segmented<T extends string>({ label, value, options, onChange, iconOnly, as = "radio", panelId, size = "sm", block, className }: SegmentedProps<T>) {
  const role = as === "tabs" ? "tab" : "radio";
  const onKeyDown = useRoving({ selector: `[role=${role}]`, orientation: "both", onMove: (element) => element.click() });
  const reachable = options.some((option) => option.value === value && !option.disabled) ? value : options.find((option) => !option.disabled)?.value;
  return (
    <div role={as === "tabs" ? "tablist" : "radiogroup"} aria-label={label} onKeyDown={onKeyDown}
      className={cx("du-artifacts-segmented", `du-artifacts-segmented-${size}`, block && "du-artifacts-segmented-block", className)}>
      {options.map((option) => {
        const on = option.value === value;
        const button = (
          <button key={option.value} type="button" role={role} disabled={option.disabled} tabIndex={option.value === reachable ? 0 : -1}
            {...(as === "tabs" ? { "aria-selected": on, ...(on && panelId ? { "aria-controls": panelId } : {}) } : { "aria-checked": on })}
            {...(iconOnly ? { "aria-label": option.label } : {})}
            onClick={() => { if (!on) onChange(option.value); }}>
            {renderIcon(option.icon, size === "sm" ? 15 : 16)}
            {!iconOnly && <span>{option.label}</span>}
            {option.count ? <small>{option.count > 99 ? "99+" : option.count}</small> : null}
          </button>
        );
        const hint = option.hint ?? (iconOnly ? option.label : undefined);
        return hint ? <Hint key={option.value} content={hint} shortcut={option.shortcut}>{button}</Hint> : button;
      })}
    </div>
  );
}

/* ---------- 可以就地改的标题 ---------- */

export interface EditableTitleProps {
  value: string;
  /** 不给就只是标题，不能改。返回 Promise 时等它做完；失败会留在编辑里并说明。 */
  onRename?: ((next: string) => unknown) | undefined;
  label: string;
  maxLength?: number | undefined;
  as?: "h2" | "h3" | "span" | undefined;
  className?: string | undefined;
  /** 由外面（例如菜单里的“重命名”）打开编辑。 */
  editing?: boolean | undefined;
  onEditingChange?: ((editing: boolean) => void) | undefined;
}

export function EditableTitle({ value, onRename, label, maxLength = 120, as: Tag = "h2", className, editing: outside, onEditingChange }: EditableTitleProps) {
  const [inside, setInside] = useState(false);
  const [draft, setDraft] = useState(value);
  const editing = Boolean(onRename) && (outside ?? inside);
  const input = useRef<HTMLInputElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const settled = useRef(false);
  const words = useArtifactWords();
  const act = useAct(onRename);
  const problemId = useId();

  const setEditing = (next: boolean) => { setInside(next); onEditingChange?.(next); };
  useEffect(() => {
    if (!editing) return;
    settled.current = false;
    setDraft(value);
    act.clear();
    requestAnimationFrame(() => input.current?.select());
    // 只在进入编辑的那一刻取原来的名字。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [editing]);

  const leave = (refocus: boolean) => {
    settled.current = true;
    setEditing(false);
    if (refocus) requestAnimationFrame(() => button.current?.focus());
  };
  const save = async (refocus: boolean) => {
    if (settled.current || act.busy) return;
    const next = draft.trim();
    if (!next || next === value) { leave(refocus); return; }
    if (await act.run(next)) leave(refocus);
    else input.current?.focus();
  };

  if (editing) {
    return (
      <span className={cx("du-artifacts-title", className)}>
        <input ref={input} value={draft} maxLength={maxLength} aria-label={label} aria-invalid={Boolean(act.problem)} {...(act.problem ? { "aria-describedby": problemId } : {})}
          readOnly={act.busy} className="du-artifacts-title-input" onChange={(event) => { setDraft(event.target.value); act.clear(); }}
          onBlur={() => void save(false)}
          onKeyDown={(event: KeyboardEvent) => {
            event.stopPropagation();
            if (isComposing(event)) return;
            if (event.key === "Enter") { event.preventDefault(); void save(true); }
            if (event.key === "Escape") { event.preventDefault(); leave(true); }
          }} />
        {act.problem && <span id={problemId} role="alert" className="du-artifacts-title-problem">{act.problem}</span>}
      </span>
    );
  }
  return (
    <Tag className={cx("du-artifacts-title", className)} title={value}>
      {onRename && (outside === undefined || onEditingChange)
        ? <Hint content={words.common.rename}><button ref={button} type="button" className="du-artifacts-title-button" onClick={() => setEditing(true)}>{value}</button></Hint>
        : <span className="du-artifacts-title-text">{value}</span>}
    </Tag>
  );
}

/* ---------- 时间与人 ---------- */

export function Time({ at, className }: { at: When; className?: string | undefined }) {
  const now = useNow(30_000);
  const shared = useSharedWords();
  const date = toDate(at);
  if (Number.isNaN(date.getTime())) return null;
  return (
    <time dateTime={date.toISOString()} title={fullTime(date, shared.locale)} className={cx("du-artifacts-time", className)}>
      {relativeTime(date, now, shared.locale, shared.justNow)}
    </time>
  );
}

/** 小头像加名字。nameless 时名字只给读屏。 */
export function Byline({ actor, nameless, size = 18 }: { actor: Actor; nameless?: boolean | undefined; size?: number | undefined }) {
  const agent = actor.kind === "agent";
  return (
    <span className="du-artifacts-by">
      {actor.avatar ?? <Avatar decorative name={actor.name} size={size} shape={agent ? "square" : "circle"} icon={agent ? "sparkle" : undefined} />}
      <span className={nameless ? "du-foundation-hidden" : undefined}>{actor.name}</span>
    </span>
  );
}

/* ---------- 空、提醒、进度 ---------- */

export interface EmptyStateProps {
  icon?: IconSource | undefined;
  title: ReactNode;
  children?: ReactNode;
  actions?: ReactNode;
  tone?: "neutral" | "danger" | undefined;
  /** 撑满所在的区域并居中。 */
  fill?: boolean | undefined;
  className?: string | undefined;
}

export function EmptyState({ icon, title, children, actions, tone = "neutral", fill, className }: EmptyStateProps) {
  return (
    <div className={cx("du-artifacts-empty", fill && "du-artifacts-empty-fill", className)} data-tone={tone}>
      {icon && <span className="du-artifacts-empty-icon">{renderIcon(icon, 22)}</span>}
      <strong>{title}</strong>
      {children && <div className="du-artifacts-empty-text">{children}</div>}
      {actions && <div className="du-artifacts-empty-actions">{actions}</div>}
    </div>
  );
}

export interface NoticeProps extends HTMLAttributes<HTMLDivElement> {
  tone?: "neutral" | "accent" | "warning" | "danger" | "success" | "info" | undefined;
  icon?: IconSource | undefined;
  actions?: ReactNode;
  onDismiss?: (() => void) | undefined;
}

const noticeIcons = { neutral: "info", accent: "sparkle", warning: "warning", danger: "alert", success: "success", info: "info" } as const;

/** 一条贴在内容旁边的说明。失败用 role="alert"，其余安静地出现。 */
export function Notice({ tone = "neutral", icon, actions, onDismiss, className, children, ...rest }: NoticeProps) {
  const words = useSharedWords();
  return (
    <div role={tone === "danger" ? "alert" : "status"} {...rest} className={cx("du-artifacts-notice", className)} data-tone={tone}>
      <span className="du-artifacts-notice-icon">{renderIcon(icon ?? noticeIcons[tone], 16)}</span>
      <div className="du-artifacts-notice-text">{children}</div>
      {actions && <div className="du-artifacts-notice-actions">{actions}</div>}
      {onDismiss && <IconButton icon="close" label={words.close} size="xs" onClick={onDismiss} />}
    </div>
  );
}

/** 细进度条。不给 value 就是不知道还有多久。 */
export function Meter({ value, label, tone = "accent", className }: { value?: number | undefined; label: string; tone?: "accent" | "success" | "danger" | undefined; className?: string | undefined }) {
  const known = value !== undefined;
  const part = Math.max(0, Math.min(1, value ?? 0));
  return (
    <div role="progressbar" aria-label={label} aria-valuemin={0} aria-valuemax={100} {...(known ? { "aria-valuenow": Math.round(part * 100) } : {})}
      className={cx("du-artifacts-meter", className)} data-tone={tone} data-unknown={!known || undefined}>
      <span style={known ? { transform: `scaleX(${part})` } : undefined} />
    </div>
  );
}

export function SearchBox({ value, onChange, placeholder, label, className }: { value: string; onChange: (value: string) => void; placeholder?: string | undefined; label: string; className?: string | undefined }) {
  const words = useArtifactWords();
  const input = useRef<HTMLInputElement>(null);
  return (
    <div className={cx("du-artifacts-search", className)}>
      <Icon name="search" size={15} />
      <input ref={input} type="search" value={value} aria-label={label} placeholder={placeholder ?? label} onChange={(event) => onChange(event.target.value)}
        onKeyDown={(event) => { if (event.key === "Escape" && value && !isComposing(event)) { event.preventDefault(); event.stopPropagation(); onChange(""); } }} />
      {value && <IconButton icon="close" label={words.common.clear} size="xs" onClick={() => { onChange(""); input.current?.focus(); }} />}
    </div>
  );
}

/* ---------- 可拖的分隔 ---------- */

export interface ResizerProps {
  label: string;
  /** 当前宽度，像素。 */
  value: number;
  min: number;
  max: number;
  /** 被改大小的那块在分隔的哪一边。 */
  side: "left" | "right" | "top" | "bottom";
  onChange: (value: number) => void;
  /** 双击回到的大小。 */
  initial?: number | undefined;
}

/** 分隔线：拖动、方向键（按住 Shift 走大步）、Home 与 End、双击复原。 */
export function Resizer({ label, value, min, max, side, onChange, initial }: ResizerProps) {
  const from = useRef<{ at: number; value: number }>(undefined);
  const [dragging, setDragging] = useState(false);
  const across = side === "left" || side === "right";
  const sign = side === "left" || side === "top" ? 1 : -1;
  const set = (next: number) => onChange(Math.round(Math.max(min, Math.min(max, next))));
  const at = (event: PointerEvent) => (across ? event.clientX : event.clientY);
  const stop = () => { from.current = undefined; setDragging(false); };
  return (
    <div role="separator" tabIndex={0} aria-label={label} aria-orientation={across ? "vertical" : "horizontal"} aria-valuenow={value} aria-valuemin={min} aria-valuemax={max}
      className={cx("du-artifacts-resizer", across ? "du-artifacts-resizer-across" : "du-artifacts-resizer-down")} data-dragging={dragging || undefined}
      onPointerDown={(event) => {
        if (event.button !== 0) return;
        event.preventDefault();
        event.currentTarget.setPointerCapture(event.pointerId);
        event.currentTarget.focus();
        from.current = { at: at(event), value };
        setDragging(true);
      }}
      onPointerMove={(event) => { if (from.current) set(from.current.value + (at(event) - from.current.at) * sign); }}
      onPointerUp={stop} onPointerCancel={stop} onLostPointerCapture={stop}
      onDoubleClick={() => { if (initial !== undefined) set(initial); }}
      onKeyDown={(event) => {
        const step = event.shiftKey ? 64 : 16;
        const grow = across ? "ArrowRight" : "ArrowDown";
        const shrink = across ? "ArrowLeft" : "ArrowUp";
        if (event.key === grow) set(value + step * sign);
        else if (event.key === shrink) set(value - step * sign);
        else if (event.key === "Home") set(min);
        else if (event.key === "End") set(max);
        else return;
        event.preventDefault();
      }} />
  );
}

/** 把一段话里命中的部分标出来。 */
export function Marked({ text, query }: { text: string; query: string }) {
  const needle = query.trim().toLocaleLowerCase();
  const at = needle ? text.toLocaleLowerCase().indexOf(needle) : -1;
  if (at < 0) return text;
  return <>{text.slice(0, at)}<mark className="du-artifacts-mark">{text.slice(at, at + needle.length)}</mark>{text.slice(at + needle.length)}</>;
}
