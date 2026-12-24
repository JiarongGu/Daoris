import type { ReactNode } from "react";
import { useRoving } from "../../foundation/hooks.ts";
import { cx } from "../../foundation/utils.ts";
import "./segments.css";

export interface Segment<T extends string> {
  value: T;
  label: string;
  /** 代替文字显示的内容，名字仍用 label。 */
  content?: ReactNode;
  count?: number;
}

export interface SegmentsProps<T extends string> {
  label: string;
  value: T;
  options: readonly Segment<T>[];
  onChange: (value: T) => void;
  className?: string;
}

/** 几个里选一个，并排放得下时用。方向键直接切换。 */
export function Segments<T extends string>({ label, value, options, onChange, className }: SegmentsProps<T>) {
  const roving = useRoving({ selector: "[role='radio']", onMove: (element) => element.click() });
  return (
    <div role="radiogroup" aria-label={label} className={cx("du-documents-segments", className)} onKeyDown={roving}>
      {options.map((option) => (
        <button key={option.value} type="button" role="radio" aria-checked={option.value === value} aria-label={option.content === undefined ? undefined : option.label} title={option.content === undefined ? undefined : option.label}
          tabIndex={option.value === value ? 0 : -1} onClick={() => { if (option.value !== value) onChange(option.value); }}>
          {option.content ?? option.label}{option.count !== undefined && <span>{option.count}</span>}
        </button>
      ))}
    </div>
  );
}
