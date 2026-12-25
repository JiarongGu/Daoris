/* 面板里的几样小控件：开关、分段。 */
import { useId, type CSSProperties, type ReactNode } from "react";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { Segments as Choices } from "../../foundation/segments.tsx";
import { cx } from "../../foundation/utils.ts";
import "../styles/controls.css";

export interface SwitchRowProps {
  label: string;
  detail?: ReactNode;
  icon?: IconName | undefined;
  on: boolean;
  onChange: (on: boolean) => void;
  unavailable?: string | undefined;
}

export function SwitchRow({ label, detail, icon, on, onChange, unavailable }: SwitchRowProps) {
  const id = useId();
  const note = unavailable ?? detail;
  return (
    <button type="button" role="switch" aria-checked={on} aria-disabled={unavailable ? true : undefined} aria-describedby={note ? id : undefined} aria-label={label}
      className="du-prompt-switch-row" onClick={() => { if (!unavailable) onChange(!on); }}>
      {icon && <Icon name={icon} size="md" />}
      <span className="du-prompt-switch-text"><span>{label}</span>{note && <small id={id}>{note}</small>}</span>
      <span className="du-prompt-switch" aria-hidden="true" />
    </button>
  );
}

export interface SegmentsProps {
  label: string;
  value: string | undefined;
  options: readonly { id: string; label: string; icon?: IconName | undefined; unavailable?: string | undefined; detail?: string | undefined }[];
  onChange: (id: string) => void;
  /** 占满一行，各段等宽。 */
  block?: boolean;
  /** 几段多了排成对齐的几行，每一段都看得见。 */
  wrap?: boolean;
  size?: "sm" | "md";
}

export function Segments({ label, value, options, onChange, block, wrap, size = "md" }: SegmentsProps) {
  const longest = wrap ? Math.max(...options.map(option => option.label.length)) : 0;
  const columns = Math.min(options.length, longest > 11 ? 2 : longest > 7 || options.length === 5 || options.length === 6 ? 3 : 4);
  return <Choices label={label} value={value} onChange={onChange} size={size} style={wrap ? { "--_columns": columns } as CSSProperties : undefined}
    className={cx("du-prompt-segments", block && "du-prompt-segments-block", wrap && "du-prompt-segments-wrap")}
    options={options.map(({ id, label: name, icon, unavailable, detail }) => ({ value: id, label: name, icon, blocked: unavailable, hint: detail }))} />;
}
