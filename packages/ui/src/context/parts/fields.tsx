import { useId, useLayoutEffect, useRef, type ComponentPropsWithRef, type ReactNode } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { cx, mergeRefs } from "../../foundation/utils.ts";
import { useContextWords } from "../core/words.tsx";
import "./parts.css";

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
      {error && <p id={`${id}e`} className="du-context-field-error"><Icon name="alert" size="sm" />{error}</p>}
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

