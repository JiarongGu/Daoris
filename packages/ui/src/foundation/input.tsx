import type { ComponentPropsWithRef, CSSProperties, ReactNode } from "react";
import { Icon } from "./icon.tsx";
import { cx } from "./utils.ts";
import "./input.css";

export type InputSize = "xs" | "sm" | "md" | "lg";

interface Look {
  size?: InputSize | undefined;
  /** 不画框，融进它所在的那个框或那一行。 */
  bare?: boolean | undefined;
}

export interface InputProps extends Look, Omit<ComponentPropsWithRef<"input">, "size" | "onChange"> {
  onChange?: ((value: string) => void) | undefined;
}

/** 一行字的输入框，只有框。要标签、说明、报错或清空按钮，用 TextField。 */
export const Input = ({ size = "md", bare, className, onChange, ...rest }: InputProps) =>
  <input type="text" {...rest} onChange={(event) => onChange?.(event.target.value)} data-size={size} data-bare={bare || undefined} className={cx("du-foundation-field", className)} />;

export interface AreaProps extends Look, Omit<ComponentPropsWithRef<"textarea">, "onChange"> {
  /** 等宽字，写代码和 Markdown 用。 */
  mono?: boolean | undefined;
  onChange?: ((value: string) => void) | undefined;
  minRows?: number;
  maxRows?: number;
}

/** 几行字的输入框，跟着内容长高。 */
export const Area = ({ size = "md", bare, mono, minRows = 2, maxRows = 14, className, style, onChange, ...rest }: AreaProps) => (
  <textarea {...rest} onChange={(event) => onChange?.(event.target.value)} rows={minRows} data-size={size} data-bare={bare || undefined} data-mono={mono || undefined} className={cx("du-foundation-field", className)}
    style={{ "--_min": minRows, "--_max": Math.max(minRows, maxRows), ...style } as CSSProperties} />
);

export interface NativeSelectProps<T extends string | number = string> extends Look, Omit<ComponentPropsWithRef<"select">, "size" | "value" | "onChange"> {
  /** 没有可见标签时给读屏的名字。 */
  label?: string;
  value?: T | undefined;
  onChange?: ((value: T) => void) | undefined;
  /** 占满一行。平时和最长的选项一样宽。 */
  block?: boolean | undefined;
  options?: readonly { value: T; label: string; disabled?: boolean }[] | undefined;
  children?: ReactNode;
}

/** 系统自带的下拉。选项要带说明、图标或能搜索时，用 Select。 */
export const NativeSelect = <T extends string | number = string>({ size = "md", bare, block, options, label, onChange, className, style, children, ...rest }: NativeSelectProps<T>) => (
  <span className={cx("du-foundation-select", className)} style={style} data-block={block || undefined}>
    <select aria-label={label} {...rest} data-size={size} data-bare={bare || undefined} className="du-foundation-field"
      onChange={(event) => onChange?.((typeof rest.value === "number" ? Number(event.target.value) : event.target.value) as T)}>
      {options?.map((option) => <option key={option.value} value={option.value} disabled={option.disabled}>{option.label}</option>)}
      {children}
    </select>
    <Icon name="chevronDown" size="sm" />
  </span>
);

export interface RangeInputProps extends Omit<ComponentPropsWithRef<"input">, "type" | "size" | "onChange"> {
  onChange?: ((value: number) => void) | undefined;
}

/** 一条滑杆，只有杆。要刻度、气泡或两个把手，用 Slider。 */
export const RangeInput = ({ className, style, min = 0, max = 100, onChange, ...rest }: RangeInputProps) => {
  const now = Number(rest.value ?? rest.defaultValue ?? min), part = (now - Number(min)) / (Number(max) - Number(min) || 1);
  return <input {...rest} type="range" min={min} max={max} onChange={(event) => onChange?.(event.target.valueAsNumber)} className={cx("du-foundation-range", className)} style={{ "--_at": `${Math.min(1, Math.max(0, part)) * 100}%`, ...style } as CSSProperties} />;
};
