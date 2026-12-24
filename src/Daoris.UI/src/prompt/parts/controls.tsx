/* 面板里的几样小控件：开关、分段。 */
import { useId, type CSSProperties, type ReactNode } from "react";
import { useRoving } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/icon.tsx";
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
      {icon && <Icon name={icon} size={17} />}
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
  const roving = useRoving({ selector: "[role=radio]", onMove: node => onChange(node.dataset.id ?? "") });
  const inside = options.some(option => option.id === value);
  const longest = wrap ? Math.max(...options.map(option => option.label.length)) : 0;
  const columns = Math.min(options.length, longest > 11 ? 2 : longest > 7 || options.length === 5 || options.length === 6 ? 3 : 4);
  return (
    <div role="radiogroup" aria-label={label} className={cx("du-prompt-segments", block && "du-prompt-segments-block", wrap && "du-prompt-segments-wrap")} data-size={size} style={wrap ? { "--_columns": columns } as CSSProperties : undefined} onKeyDown={roving}>
      {options.map((option, i) => (
        <button key={option.id} type="button" role="radio" data-id={option.id} aria-checked={option.id === value} aria-disabled={option.unavailable ? true : undefined}
          title={option.unavailable ?? option.detail} tabIndex={option.id === value || (!inside && i === 0) ? 0 : -1} onClick={() => { if (!option.unavailable) onChange(option.id); }}>
          {option.icon && <Icon name={option.icon} size={15} />}<span>{option.label}</span>
        </button>
      ))}
    </div>
  );
}
