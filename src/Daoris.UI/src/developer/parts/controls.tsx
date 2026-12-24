/** 本目录内部用的几个紧凑控件，不对外导出。按钮直接用 foundation 的。 */
import { useId, useRef, type KeyboardEvent, type ReactNode } from "react";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { cx } from "../../foundation/utils.ts";
import { useWords } from "../words.ts";

export interface SegmentOption<T extends string> { value: T; label: string; icon?: IconSource; disabled?: boolean }

/** 几个里选一个，紧凑到能放进工具栏。方向键换，整组只占一个 Tab 位。 */
export function Segments<T extends string>({ value, options, onChange, label, iconOnly }: {
  value: T; options: readonly SegmentOption<T>[]; onChange: (value: T) => void; label: string; iconOnly?: boolean;
}) {
  const root = useRef<HTMLDivElement>(null);
  const move = (event: KeyboardEvent) => {
    const step = event.key === "ArrowRight" || event.key === "ArrowDown" ? 1 : event.key === "ArrowLeft" || event.key === "ArrowUp" ? -1 : 0;
    if (!step) return;
    event.preventDefault();
    event.stopPropagation();
    let at = options.findIndex((option) => option.value === value);
    for (let tries = 0; tries < options.length; tries++) {
      at = (at + step + options.length) % options.length;
      if (options[at].disabled) continue;
      onChange(options[at].value);
      root.current?.querySelectorAll<HTMLElement>('[role="radio"]')[at]?.focus();
      return;
    }
  };
  return (
    <div ref={root} className="du-developer-segments" role="radiogroup" aria-label={label} onKeyDown={move}>
      {options.map((option) => (
        <button
          key={option.value} type="button" role="radio" aria-checked={option.value === value} disabled={option.disabled}
          tabIndex={option.value === value ? 0 : -1} title={iconOnly ? option.label : undefined}
          aria-label={iconOnly ? option.label : undefined} onClick={() => onChange(option.value)}
        >
          {renderIcon(option.icon, 14)}
          {!iconOnly && <span>{option.label}</span>}
        </button>
      ))}
    </div>
  );
}

export function Check({ checked, onChange, children, disabled, title }: {
  checked: boolean; onChange: (checked: boolean) => void; children: ReactNode; disabled?: boolean; title?: string;
}) {
  const id = useId();
  return (
    <label className="du-developer-check" htmlFor={id} title={title}>
      <input id={id} type="checkbox" checked={checked} disabled={disabled} onChange={(event) => onChange(event.target.checked)} />
      <span className="du-developer-check-box" aria-hidden="true"><Icon name="check" size={11} /></span>
      <span>{children}</span>
    </label>
  );
}

/** 占满一块的状态：在等、空着、没成。 */
export function Blank({ icon, title, children, busy, tone, action }: {
  icon?: IconSource; title: string; children?: ReactNode; busy?: boolean; tone?: "danger"; action?: ReactNode;
}) {
  return (
    <div className="du-developer-blank" data-tone={tone} role={tone === "danger" ? "alert" : "status"} aria-busy={busy || undefined}>
      {busy ? <Spinner size={20} /> : icon && <span className="du-developer-blank-icon">{renderIcon(icon, 20)}</span>}
      <strong>{title}</strong>
      {children && <p>{children}</p>}
      {action && <div className="du-developer-blank-action">{action}</div>}
    </div>
  );
}

const WIDTHS = [42, 68, 55, 80, 34, 61, 74, 28, 50, 66, 38, 72];
const STEPS = [0, 2, 4, 4, 2];

/** 代码还没来时的占位：几条长短不一的灰条。 */
export function CodeSkeleton({ rows = 9, label, className }: { rows?: number; label?: string; className?: string }) {
  const words = useWords();
  return (
    <div className={cx("du-developer-skeleton", className)} role="status" aria-busy="true">
      <span className="du-foundation-hidden">{label ?? words.loading}</span>
      {Array.from({ length: rows }, (_, index) => (
        <span key={index} aria-hidden="true" style={{ width: `${WIDTHS[index % WIDTHS.length]}%`, marginInlineStart: `${STEPS[index % STEPS.length]}ch` }} />
      ))}
    </div>
  );
}
