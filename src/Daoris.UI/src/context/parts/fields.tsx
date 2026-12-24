import { useId, useLayoutEffect, useRef, type ComponentPropsWithRef, type KeyboardEvent, type ReactNode } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { useRoving } from "../../foundation/hooks.ts";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { Hint } from "../../foundation/hint.tsx";
import { cx, isComposing, mergeRefs } from "../../foundation/utils.ts";
import { useContextWords } from "../core/words.tsx";

export interface FieldControl { id: string; "aria-describedby"?: string; "aria-invalid"?: true }
export interface FieldProps {
  label: ReactNode;
  hint?: ReactNode;
  error?: string | false;
  optional?: boolean;
  /** 标签右侧，例如字数。 */
  side?: ReactNode;
  children: (control: FieldControl) => ReactNode;
}

export function Field({ label, hint, error, optional, side, children }: FieldProps) {
  const { common: w } = useContextWords();
  const id = useId();
  const described = [error && `${id}e`, hint && `${id}h`].filter(Boolean).join(" ");
  return (
    <div className="du-context-field">
      <div className="du-context-field-top">
        <label htmlFor={id}>{label}{optional && <span className="du-context-faint">（{w.optional}）</span>}</label>
        {side && <span className="du-context-field-side">{side}</span>}
      </div>
      {children({ id, ...(described ? { "aria-describedby": described } : {}), ...(error ? { "aria-invalid": true } : {}) })}
      {error && <p id={`${id}e`} className="du-context-field-error"><Icon name="alert" size={14} />{error}</p>}
      {hint && <p id={`${id}h`} className="du-context-field-hint">{hint}</p>}
    </div>
  );
}

export function Input({ className, ...rest }: ComponentPropsWithRef<"input">) {
  return <input type="text" {...rest} className={cx("du-context-input", className)} />;
}

export interface AreaProps extends ComponentPropsWithRef<"textarea"> {
  minRows?: number;
  maxRows?: number;
}

/** 随内容长高的多行输入。 */
export function Area({ minRows = 2, maxRows = 14, className, ref, value, ...rest }: AreaProps) {
  const own = useRef<HTMLTextAreaElement>(null);
  useLayoutEffect(() => {
    const node = own.current;
    if (!node) return;
    const fit = () => {
      const style = getComputedStyle(node);
      const line = parseFloat(style.lineHeight) || 22;
      const edges = parseFloat(style.paddingTop) + parseFloat(style.paddingBottom) + 2;
      node.style.height = "0px";
      const height = Math.min(Math.max(node.scrollHeight + 2, minRows * line + edges), maxRows * line + edges);
      node.style.height = `${height}px`;
    };
    fit();
    let width = node.clientWidth;
    const watch = new ResizeObserver(() => { if (node.clientWidth !== width) { width = node.clientWidth; fit(); } });
    watch.observe(node);
    return () => watch.disconnect();
  }, [value, minRows, maxRows]);
  return <textarea {...rest} value={value} rows={minRows} ref={mergeRefs(own, ref)} className={cx("du-context-input", "du-context-area", className)} />;
}

export interface SearchFieldProps {
  value: string;
  onChange: (value: string) => void;
  label: string;
  placeholder?: string;
  onEnter?: () => void;
  /** 按下方向键，把焦点交给下面的列表。 */
  onDown?: () => void;
  busy?: boolean;
  className?: string;
  first?: boolean;
}

export function SearchField({ value, onChange, label, placeholder, onEnter, onDown, busy, className, first }: SearchFieldProps) {
  const { common: w } = useContextWords();
  const input = useRef<HTMLInputElement>(null);
  const key = (event: KeyboardEvent) => {
    if (isComposing(event)) return;
    if (event.key === "Escape" && value) { event.preventDefault(); event.stopPropagation(); onChange(""); }
    else if (event.key === "Enter" && onEnter) { event.preventDefault(); onEnter(); }
    else if (event.key === "ArrowDown" && onDown) { event.preventDefault(); onDown(); }
  };
  return (
    <div className={cx("du-context-search", className)}>
      <Icon name="search" size={16} />
      <input ref={input} type="text" role="searchbox" enterKeyHint="search" aria-label={label} aria-busy={busy || undefined} placeholder={placeholder ?? label} value={value} {...(first ? { "data-first": true } : {})}
        autoComplete="off" spellCheck={false} onChange={(event) => onChange(event.target.value)} onKeyDown={key} />
      {value && <IconButton size="xs" round icon="close" label={w.clearSearch} hint={false} onClick={() => { onChange(""); input.current?.focus(); }} />}
    </div>
  );
}

export interface SegmentOption<T extends string> { value: T; label: string; icon?: IconSource; count?: number; disabled?: boolean }
export interface SegmentsProps<T extends string> {
  label: string;
  value: T;
  options: readonly SegmentOption<T>[];
  onChange: (value: T) => void;
  /** 只画图标，名字放进提示。 */
  iconOnly?: boolean;
  className?: string;
}

/** 几项里选一项，全部摆在面前。方向键直接换。 */
export function Segments<T extends string>({ label, value, options, onChange, iconOnly, className }: SegmentsProps<T>) {
  const roving = useRoving({ selector: "[role='radio']", orientation: "both", onMove: (node) => onChange(node.dataset.value as T) });
  return (
    <div role="radiogroup" aria-label={label} className={cx("du-context-segments", iconOnly && "du-context-segments-icons", className)} onKeyDown={roving}>
      {options.map((option) => {
        const on = option.value === value;
        const button = (
          <button key={option.value} type="button" role="radio" aria-checked={on} aria-label={iconOnly ? option.label : undefined} tabIndex={on ? 0 : -1} data-value={option.value} disabled={option.disabled} onClick={() => onChange(option.value)}>
            {renderIcon(option.icon, 15)}
            {!iconOnly && option.label}
            {option.count !== undefined && <span className="du-context-count">{option.count}</span>}
          </button>
        );
        return iconOnly ? <Hint key={option.value} content={option.label}>{button}</Hint> : button;
      })}
    </div>
  );
}

export interface SwitchProps { checked: boolean; onChange: (checked: boolean) => void; label: string; disabled?: boolean; busy?: boolean; describedBy?: string }

export function Switch({ checked, onChange, label, disabled, busy, describedBy }: SwitchProps) {
  return (
    <button type="button" role="switch" aria-checked={checked} aria-label={label} aria-describedby={describedBy} aria-busy={busy || undefined} disabled={disabled} className="du-context-switch" onClick={() => { if (!busy) onChange(!checked); }}>
      <span aria-hidden="true" />
    </button>
  );
}

export interface SwitchRowProps extends SwitchProps { description?: ReactNode; children?: ReactNode }

/** 开关与它的说明。 */
export function SwitchRow({ description, children, ...rest }: SwitchRowProps) {
  const id = useId();
  return (
    <div className="du-context-switch-row">
      <div className="du-context-grow">
        <div className="du-context-strong">{rest.label}</div>
        {description && <p id={id} className="du-context-note">{description}</p>}
        {children}
      </div>
      <Switch {...rest} describedBy={description ? id : undefined} />
    </div>
  );
}

export interface CheckProps { checked: boolean; mixed?: boolean; onChange: (checked: boolean, range: boolean) => void; label: string; disabled?: boolean; children?: ReactNode; className?: string }

/** 复选。按住 Shift 点会把 range 交给调用者连选。 */
export function Check({ checked, mixed, onChange, label, disabled, children, className }: CheckProps) {
  const shift = useRef(false);
  return (
    <label className={cx("du-context-check", className)}>
      <input type="checkbox" checked={checked} disabled={disabled} aria-label={children ? undefined : label}
        ref={(node) => { if (node) node.indeterminate = Boolean(mixed && !checked); }}
        onClick={(event) => { shift.current = event.shiftKey; }} onChange={(event) => { onChange(event.target.checked, shift.current); shift.current = false; }} />
      <span aria-hidden="true"><Icon name={mixed && !checked ? "minus" : "check"} size={12} /></span>
      {children}
    </label>
  );
}

export interface OptionCardsProps<T extends string> {
  label: string;
  value: T | undefined;
  options: readonly { value: T; label: string; description?: ReactNode; icon?: IconSource; aside?: ReactNode; blocked?: string }[];
  onChange: (value: T) => void;
  columns?: 1 | 2 | 3;
}

/** 带说明的单选，适合选择会影响后果的场合。 */
export function OptionCards<T extends string>({ label, value, options, onChange, columns = 1 }: OptionCardsProps<T>) {
  const roving = useRoving({ selector: "[role='radio']", orientation: "both", onMove: (node) => onChange(node.dataset.value as T) });
  const first = options.find((option) => !option.blocked)?.value;
  return (
    <div role="radiogroup" aria-label={label} className={`du-context-options du-context-options-${columns}`} onKeyDown={roving}>
      {options.map((option) => (
        <button key={option.value} type="button" role="radio" aria-checked={option.value === value} aria-disabled={option.blocked ? true : undefined} data-value={option.value}
          tabIndex={option.value === value || (value === undefined && option.value === first) ? 0 : -1} className="du-context-option"
          onClick={() => { if (!option.blocked) onChange(option.value); }}>
          {option.icon ? <span className="du-context-option-icon">{renderIcon(option.icon, 17)}</span> : <span className="du-context-radio" aria-hidden="true" />}
          <span className="du-context-grow">
            <span className="du-context-strong">{option.label}</span>
            {(option.blocked ?? option.description) && <span className="du-context-note">{option.blocked ?? option.description}</span>}
          </span>
          {option.aside && <span className="du-context-option-aside">{option.aside}</span>}
        </button>
      ))}
    </div>
  );
}
