/* 几个里选一个，和带加减的数字框。只在本目录里用。 */
import { useState } from "react";
import { Icon } from "../../foundation/icon.tsx";
import "../styles/base.css";

/** 带加减的小数字框。敲的时候可以空着，离开时回到合法的值。 */
export function Stepper({ label, value, min = 1, max = 999, onChange, disabled }: {
  label: string; value: number; min?: number; max?: number; onChange: (value: number) => void; disabled?: boolean;
}) {
  const [text, setText] = useState<string | null>(null);
  const set = (next: number) => { setText(null); onChange(Math.max(min, Math.min(max, next))); };
  return (
    <span className="du-calendar-stepper" role="group" aria-label={label}>
      <button type="button" tabIndex={-1} aria-label="减一" disabled={disabled || value <= min} onClick={() => set(value - 1)}><Icon name="minus" size="sm" /></button>
      <input inputMode="numeric" aria-label={label} disabled={disabled} value={text ?? String(value)}
        onFocus={(event) => event.currentTarget.select()} onBlur={() => setText(null)}
        onChange={(event) => {
          const digits = event.target.value.replace(/\D/g, "").slice(0, 3);
          setText(digits);
          if (digits && Number(digits) >= min && Number(digits) <= max) onChange(Number(digits));
        }}
        onKeyDown={(event) => {
          if (event.key !== "ArrowUp" && event.key !== "ArrowDown") return;
          event.preventDefault();
          set(value + (event.key === "ArrowUp" ? 1 : -1));
        }} />
      <button type="button" tabIndex={-1} aria-label="加一" disabled={disabled || value >= max} onClick={() => set(value + 1)}><Icon name="plus" size="sm" /></button>
    </span>
  );
}
