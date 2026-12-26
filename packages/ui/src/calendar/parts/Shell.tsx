import { useCalendarWords } from "../words.ts";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { useId, type PointerEvent, type ReactNode, type Ref } from "react";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { FieldNote } from "../../forms/field/Field.tsx";
import { segmentNodes } from "./Segments.tsx";
import "../../foundation/input.css";
import "../styles/base.css";

export type FieldSize = "sm" | "md" | "lg";

export type FieldProps = RootProps & {
  label?: string;
  /** 标签只给读屏软件 */
  hideLabel?: boolean;
  help?: ReactNode;
  /** 外面判定的错误，优先于组件自己发现的 */
  error?: ReactNode;
  size?: FieldSize;
  disabled?: boolean;
  readOnly?: boolean;
  required?: boolean;
  /** 可以一键清空，默认可以；必填时没有 */
  clearable?: boolean;
  /** 写了就跟着表单提交 */
  name?: string;
};

export type ShellProps = FieldProps & {
  boxRef?: Ref<HTMLDivElement>;
  icon?: IconName;
  children: ReactNode;
  /** 组件自己发现的问题 */
  found?: ReactNode;
  /** 不是错误的提醒 */
  notice?: ReactNode;
  filled?: boolean;
  onClear?: () => void;
  trigger?: { label: string; open: boolean; onToggle: () => void };
  formValue?: string | null;
  popover?: ReactNode;
  after?: ReactNode;
};

/** 日期和时刻输入共用的外框：标签、边框、清空、打开浮层、说明和错误。 */
export function useShellIds() {
  const id = useId();
  return { label: `${id}-label`, note: `${id}-note` };
}

export function Shell(props: ShellProps & { ids: ReturnType<typeof useShellIds> }) {
  const w = useCalendarWords();
  const {
    ids, label, hideLabel, help, error, size = "md", disabled, readOnly, required, clearable = true, name, className, style, ref,
    boxRef, icon, children, found, notice, filled, onClear, trigger, formValue, popover, after,
  } = props;
  const wrong = error ?? found;
  const note = wrong ?? notice ?? help;
  const land = (event: PointerEvent<HTMLDivElement>) => {
    const target = event.target as Element;
    if (disabled || target.closest("[data-segment], button, input, [popover]")) return;
    // 点在空白处，落到离得最近的那一格。
    event.preventDefault();
    const nodes = segmentNodes(event.currentTarget);
    const distance = (node: HTMLElement) => {
      const box = node.getBoundingClientRect();
      return Math.max(box.left - event.clientX, event.clientX - box.right, 0);
    };
    nodes.sort((a, b) => distance(a) - distance(b))[0]?.focus();
  };
  return (
    <div ref={ref} className={cx("du-calendar-field", className)} style={style} data-size={size} data-invalid={wrong ? "" : undefined} data-disabled={disabled ? "" : undefined}
      data-readonly={readOnly ? "" : undefined}>
      {label && (
        <span id={ids.label} className={hideLabel ? "du-foundation-hidden" : "du-forms-label"}>
          {label}{required && <span className="du-forms-star" title={w.required} aria-hidden="true">*</span>}
        </span>
      )}
      <div className="du-forms-field-body">
      <div ref={boxRef} className={cx("du-foundation-field du-calendar-box", disabled && "is-disabled", readOnly && "is-readonly")} data-size={size} data-tone={wrong ? "danger" : undefined} data-segments="" onPointerDown={land}>
        {icon && <span className="du-calendar-box-icon"><Icon name={icon} /></span>}
        {children}
        <span className="du-calendar-box-end">
          {clearable && !required && filled && !disabled && !readOnly && onClear && (
            <button type="button" className="du-calendar-box-button du-calendar-clear" aria-label={w.clearWhat(label ?? "")} title={w.clear}
              onClick={(event) => {
                const box = event.currentTarget.closest<HTMLElement>("[data-segments]");
                onClear();
                if (box) (segmentNodes(box)[0] ?? box.querySelector("input"))?.focus();
              }}>
              <Icon name="close" size="sm" />
            </button>
          )}
          {trigger && (
            <button type="button" className="du-calendar-box-button" aria-label={trigger.label} aria-haspopup="dialog" aria-expanded={trigger.open}
              disabled={disabled || readOnly} onClick={trigger.onToggle}>
              <Icon name="chevronDown" size="md" />
            </button>
          )}
        </span>
      </div>
      {popover}
      <FieldNote id={ids.note} tone={wrong ? "danger" : notice ? "warning" : undefined} lines={note ? [note] : []} />
      </div>
      {after}
      {name && <input type="hidden" name={name} value={formValue ?? ""} disabled={disabled} />}
    </div>
  );
}
