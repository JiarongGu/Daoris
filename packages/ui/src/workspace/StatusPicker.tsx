import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useWorkspaceWords } from "./words.ts";
import type { ReactNode } from "react";
import { Icon } from "../foundation/icon.tsx";
import { StatusDot as Dot } from "../foundation/status.tsx";
import type { Tone } from "./types.ts";
import "./styles/base.css";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import "./styles/people.css";

export interface StatusOption {
  value: string;
  label: string;
  tone?: Tone;
  hint?: string;
  /** 0 到 1，画成渐满的圆；不给则是实心点。 */
  progress?: number;
  disabled?: boolean;
}

export function StatusPie({ tone = "neutral", progress, className, style }: { tone?: Tone; progress?: number } & Pick<RootProps, "className" | "style">) {
  if (progress === undefined) return <Dot tone={tone} style={style} className={className} />;
  const amount = Math.min(Math.max(progress, 0), 1);
  return (
    <svg style={style} className={cx("du-workspace-ring", className)} data-tone={tone} width="14" height="14" viewBox="0 0 14 14" aria-hidden="true">
      <circle cx="7" cy="7" r="5.75" fill="none" stroke="currentColor" strokeWidth="1.5" />
      <circle cx="7" cy="7" r="2" fill="none" stroke="currentColor" strokeWidth="4" pathLength="1" strokeDasharray={`${amount} 1`} transform="rotate(-90 7 7)" />
    </svg>
  );
}

export interface StatusPickerProps extends Pick<RootProps, "className" | "style"> {
  options: readonly StatusOption[];
  value: string;
  onChange?: (value: string) => void;
  label?: string;
  disabled?: boolean;
  readOnly?: boolean;
}

/** 状态由使用方定义；组件不预设任何一套流程。 */
export function StatusPicker({ options, value, onChange, label: ownLabel, disabled, readOnly, className, style }: StatusPickerProps) {
  const w = useWorkspaceWords();
  const label = ownLabel ?? w.status;
  const current = options.find((option) => option.value === value);
  const body: ReactNode = (
    <>
      <StatusPie tone={current?.tone} progress={current?.progress} />
      <span>{current?.label ?? w.unknownStatus}</span>
    </>
  );
  if (readOnly || !onChange) return <span style={style} className={cx("du-workspace-status", className)} data-tone={current?.tone ?? "neutral"}>{body}</span>;
  return (
    <MenuButton style={style} className={className} label={label} variant="soft" disabled={disabled} entries={options.map((option) => ({
        id: option.value,
        label: option.label,
        description: option.hint,
        icon: <StatusPie tone={option.tone} progress={option.progress} />,
        checked: option.value === value,
        disabled: option.disabled,
        onSelect: () => option.value !== value && onChange(option.value),
      }))}>
      {body}
    </MenuButton>
  );
}

export type Priority = "urgent" | "high" | "normal" | "low";

const PRIORITIES: readonly Priority[] = ["urgent", "high", "normal", "low"];

/** 旗子的颜色之外总带文字，不只靠颜色区分。 */
export function PriorityMark({ priority, className, style, ref }: { priority: Priority } & RootProps<HTMLSpanElement>) {
  const w = useWorkspaceWords();
  return (
    <span style={style} ref={ref} className={cx("du-workspace-priority", className)} data-priority={priority}>
      <Icon name="flag" size="sm" />
      <span className="du-foundation-hidden">{w.priority}</span>
      {w.priorities[priority]}
    </span>
  );
}

export interface PriorityPickerProps extends RootProps<HTMLButtonElement> {
  value: Priority;
  onChange: (value: Priority) => void;
  disabled?: boolean;
}

export function PriorityPicker({ value, onChange, disabled, className, style, ref }: PriorityPickerProps) {
  const w = useWorkspaceWords();
  return (
    <MenuButton style={style} ref={ref} className={className} label={w.priority} variant="soft" disabled={disabled} entries={PRIORITIES.map((item) => ({
        id: item,
        label: w.priorities[item],
        icon: <span className="du-workspace-priority" data-priority={item}><Icon name="flag" size="sm" /></span>,
        checked: item === value,
        onSelect: () => item !== value && onChange(item),
      }))}>
      <PriorityMark priority={value} />
    </MenuButton>
  );
}
