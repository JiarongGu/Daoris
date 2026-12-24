import type { ButtonHTMLAttributes, ReactNode, Ref } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Segments as Choices, type SegmentsProps } from "../foundation/segments.tsx";
import "./base.css";
import { cx } from "./hooks.ts";

/* 本目录内部用的小件：勾选、并排选择、占位。按钮、图标、空态都用 foundation。 */

/** 只是画出来的勾选框，状态由外层的行来说。 */
export function CheckMark({ state, className }: { state: boolean | "mixed"; className?: string }) {
  return (
    <span className={cx("du-files-check", className)} data-state={state === "mixed" ? "mixed" : state ? "on" : "off"} aria-hidden="true">
      {state === "mixed" ? <Icon name="minus" size={12} strokeWidth={2.25} /> : state ? <Icon name="check" size={12} strokeWidth={2.25} /> : null}
    </span>
  );
}

export interface CheckboxProps {
  checked: boolean | "mixed";
  onChange: (checked: boolean) => void;
  label: string;
  /** 把文字也画出来。 */
  visible?: boolean;
  disabled?: boolean;
  className?: string;
}

export function Checkbox({ checked, onChange, label, visible, disabled, className }: CheckboxProps) {
  return (
    <button
      type="button"
      role="checkbox"
      aria-checked={checked}
      aria-label={visible ? undefined : label}
      disabled={disabled}
      className={cx("du-files-checkbox", className)}
      onClick={() => onChange(checked !== true)}
    >
      <CheckMark state={checked} />
      {visible && <span>{label}</span>}
    </button>
  );
}

/** 并排的几个选择。 */
export const Segments = <T extends string>({ className, ...rest }: Pick<SegmentsProps<T>, "label" | "value" | "options" | "onChange" | "iconOnly"> & { className?: string }) =>
  <Choices {...rest} iconSize={16} className={cx("du-files-segments", className)} />;

/** 还没取到时占住位置的几行。 */
export function Bones({ lines, label }: { lines: number; label: string }) {
  return (
    <div role="status" aria-label={label} className="du-files-bones">
      {Array.from({ length: lines }, (_, index) => (
        <div key={index}>
          <span className="du-files-bone" style={{ width: 18, height: 18, borderRadius: "50%" }} />
          <span>
            <span className="du-files-bone" style={{ width: `${46 + ((index * 19) % 38)}%`, height: 11 }} />
            <span className="du-files-bone" style={{ width: "30%", height: 9 }} />
          </span>
        </div>
      ))}
    </div>
  );
}
