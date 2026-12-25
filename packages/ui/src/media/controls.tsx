import { type CSSProperties, type ReactNode } from "react";
import { Spinner } from "../foundation/spinner.tsx";
import { cx } from "./core/hooks.ts";
import { type MediaIconName, Icon } from "./core/icons.tsx";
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
  const share = max > min ? (value - min) / (max - min) * 100 : 0;
  return (
    <input type="range" className={cx("du-media-range", className)} aria-label={label} aria-valuetext={text} title={label}
      min={min} max={max} step={step} value={value} disabled={disabled}
      style={{ "--du-media-share": `${share}%` } as CSSProperties}
      onChange={(event) => onChange(event.currentTarget.valueAsNumber)}
      onDoubleClick={rest === undefined ? undefined : () => onChange(rest)} />
  );
}

export interface Option<T extends string = string> {
  value: T;
  label: string;
  icon?: MediaIconName;
}

/** 并排放得下的几个选项，选一个。 */
/** 盖在画面正中的等待。晚一点才出现，快的时候不闪。 */
export function Waiting({ label }: { label: string }) {
  return <span className="du-media-waiting"><Spinner size="xl" label={label} /></span>;
}

export interface TroubleProps {
  icon?: MediaIconName;
  children: ReactNode;
  /** 出错时会读出来；只是没有内容时不打断人。 */
  urgent?: boolean;
  action?: ReactNode;
  compact?: boolean;
}

/** 没有、没到、坏了：一个图标、一句话、一个出路。 */
export function Trouble({ icon = "warning", children, urgent, action, compact }: TroubleProps) {
  return (
    <div className="du-media-trouble" role={urgent ? "alert" : undefined} data-compact={compact ? "" : undefined}>
      <Icon name={icon} size={compact ? "lg" : "xl"} />
      <p>{children}</p>
      {action}
    </div>
  );
}
