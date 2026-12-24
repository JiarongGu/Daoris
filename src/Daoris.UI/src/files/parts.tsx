import { useRef } from "react";
import type { ButtonHTMLAttributes, KeyboardEvent, ReactNode, Ref } from "react";
import { Icon, renderIcon, type IconSource } from "../foundation/icon.tsx";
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

export interface SegmentOption<T extends string> {
  value: T;
  label: string;
  icon?: IconSource;
  count?: number;
}

/** 并排的几个选择，方向键切换。 */
export function Segments<T extends string>({ label, value, options, onChange, iconsOnly, className }: {
  label: string;
  value: T;
  options: readonly SegmentOption<T>[];
  onChange: (value: T) => void;
  iconsOnly?: boolean;
  className?: string;
}) {
  const row = useRef<HTMLDivElement>(null);
  const onKeyDown = (event: KeyboardEvent) => {
    const step = event.key === "ArrowRight" || event.key === "ArrowDown" ? 1 : event.key === "ArrowLeft" || event.key === "ArrowUp" ? -1 : 0;
    if (step === 0) return;
    event.preventDefault();
    event.stopPropagation();
    const at = options.findIndex((option) => option.value === value);
    const to = (at + step + options.length) % options.length;
    const next = options[to];
    if (!next) return;
    onChange(next.value);
    row.current?.querySelectorAll<HTMLElement>("[role=radio]")[to]?.focus();
  };
  return (
    <div ref={row} role="radiogroup" aria-label={label} className={cx("du-files-segments", className)} onKeyDown={onKeyDown}>
      {options.map((option) => (
        <button
          key={option.value}
          type="button"
          role="radio"
          aria-checked={option.value === value}
          aria-label={iconsOnly ? option.label : undefined}
          title={iconsOnly ? option.label : undefined}
          tabIndex={option.value === value ? 0 : -1}
          className="du-files-segment"
          onClick={() => onChange(option.value)}
        >
          {renderIcon(option.icon)}
          {!iconsOnly && <span>{option.label}</span>}
          {option.count !== undefined && <span className="du-files-segment-count">{option.count}</span>}
        </button>
      ))}
    </div>
  );
}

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
