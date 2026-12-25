/** 本目录内部用的几个紧凑控件，不对外导出。按钮直接用 foundation 的。 */
import { useId, type ReactNode } from "react";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { Segments as Choices, type SegmentsProps } from "../../foundation/segments.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { cx } from "../../foundation/utils.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";

/** 几个里选一个，紧凑到能放进工具栏。 */
export const Segments = <T extends string>(props: Pick<SegmentsProps<T>, "value" | "options" | "onChange" | "label" | "iconOnly">) => <Choices {...props} iconSize="sm" className="du-developer-segments" />;

export function Check({ checked, onChange, children, disabled, title }: {
  checked: boolean; onChange: (checked: boolean) => void; children: ReactNode; disabled?: boolean; title?: string;
}) {
  const id = useId();
  return (
    <label className="du-developer-check" htmlFor={id} title={title}>
      <input id={id} type="checkbox" checked={checked} disabled={disabled} onChange={(event) => onChange(event.target.checked)} />
      <span className="du-developer-check-box" aria-hidden="true"><Icon name="check" size="xs" /></span>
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
      {busy ? <Spinner size="lg" /> : icon && <span className="du-developer-blank-icon">{renderIcon(icon, "lg")}</span>}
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
