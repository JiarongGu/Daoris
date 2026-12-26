import { RangeInput } from "../foundation/Input.tsx";
import { Spinner } from "../foundation/Spinner.tsx";
import { cx } from "./core/hooks.ts";
import { type MediaIconName } from "./core/Icons.tsx";
import "./styles/base.css";

/* 目录内部共用的小控件，不对外导出。 */

export interface RangeProps {
  label: string;
  value: number;
  min?: number;
  max?: number;
  step?: number;
  /** 双击回到的值。 */
  rest?: number;
  /** 读屏念的话，例如“80%”。 */
  text?: string;
  disabled?: boolean;
  className?: string;
  onChange: (value: number) => void;
}

/** 平台自己的滑块，换了样子，键盘和触摸都是现成的。 */
export function Range({ label, value, min = 0, max = 1, step = 0.01, rest, text, disabled, className, onChange }: RangeProps) {
  return (
    <RangeInput className={cx("du-media-range", className)} aria-label={label} aria-valuetext={text} title={label}
      min={min} max={max} step={step} value={value} disabled={disabled}
      onChange={onChange}
      onDoubleClick={rest === undefined ? undefined : () => onChange(rest)} />
  );
}

export interface Option<T extends string = string> {
  value: T;
  label: string;
  icon?: MediaIconName;
}

/** 盖在画面正中的等待。晚一点才出现，快的时候不闪。 */
export function Waiting({ label }: { label: string }) {
  return <span className="du-media-waiting"><Spinner size="xl" label={label} /></span>;
}

