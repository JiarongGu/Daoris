import { useId, type ReactNode } from "react";
import { Icon } from "../../foundation/icon.tsx";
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

