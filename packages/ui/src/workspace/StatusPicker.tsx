import type { ReactNode } from "react";
import { Icon } from "../foundation/icon.tsx";
import type { Tone } from "./types.ts";
import { MenuButton } from "./internal/Menu.tsx";
import "./styles/base.css";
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

export function StatusDot({ tone = "neutral", progress }: { tone?: Tone; progress?: number }) {
  if (progress === undefined) return <span className="du-workspace-dot" data-tone={tone} aria-hidden="true" />;
  const amount = Math.min(Math.max(progress, 0), 1);
  return (
    <svg className="du-workspace-ring" data-tone={tone} width="14" height="14" viewBox="0 0 14 14" aria-hidden="true">
      <circle cx="7" cy="7" r="5.75" fill="none" stroke="currentColor" strokeWidth="1.5" />
      <circle cx="7" cy="7" r="2" fill="none" stroke="currentColor" strokeWidth="4" pathLength="1" strokeDasharray={`${amount} 1`} transform="rotate(-90 7 7)" />
    </svg>
  );
}

export interface StatusPickerProps {
  options: readonly StatusOption[];
  value: string;
  onChange?: (value: string) => void;
  label?: string;
  disabled?: boolean;
  readOnly?: boolean;
}

/** 状态由使用方定义；组件不预设任何一套流程。 */
export function StatusPicker({ options, value, onChange, label = "状态", disabled, readOnly }: StatusPickerProps) {
  const current = options.find((option) => option.value === value);
  const body: ReactNode = (
    <>
      <StatusDot tone={current?.tone} progress={current?.progress} />
      <span>{current?.label ?? "未知状态"}</span>
    </>
  );
  if (readOnly || !onChange) return <span className="du-workspace-status" data-tone={current?.tone ?? "neutral"}>{body}</span>;
  return (
    <MenuButton label={`${label}：${current?.label ?? "未知状态"}`} className="du-workspace-status" align="start" disabled={disabled} entries={options.map((option) => ({
        id: option.value,
        label: option.label,
        hint: option.hint,
        icon: <StatusDot tone={option.tone} progress={option.progress} />,
        checked: option.value === value,
        disabled: option.disabled,
        onSelect: () => option.value !== value && onChange(option.value),
      }))}>
      {body}
      <Icon name="chevronDown" size="xs" />
    </MenuButton>
  );
}

export type Priority = "urgent" | "high" | "normal" | "low";

export const PRIORITY_LABEL: Record<Priority, string> = { urgent: "紧急", high: "高", normal: "普通", low: "低" };
const PRIORITIES: readonly Priority[] = ["urgent", "high", "normal", "low"];

/** 旗子的颜色之外总带文字，不只靠颜色区分。 */
export function PriorityMark({ priority }: { priority: Priority }) {
  return (
    <span className="du-workspace-priority" data-priority={priority}>
      <Icon name="flag" size="sm" />
      <span className="du-foundation-hidden">优先级</span>
      {PRIORITY_LABEL[priority]}
    </span>
  );
}

export interface PriorityPickerProps {
  value: Priority;
  onChange: (value: Priority) => void;
  disabled?: boolean;
}

export function PriorityPicker({ value, onChange, disabled }: PriorityPickerProps) {
  return (
    <MenuButton label={`优先级：${PRIORITY_LABEL[value]}`} className="du-workspace-status" align="start" disabled={disabled} entries={PRIORITIES.map((item) => ({
        id: item,
        label: PRIORITY_LABEL[item],
        icon: <span className="du-workspace-priority" data-priority={item}><Icon name="flag" size="sm" /></span>,
        checked: item === value,
        onSelect: () => item !== value && onChange(item),
      }))}>
      <PriorityMark priority={value} />
      <Icon name="chevronDown" size="xs" />
    </MenuButton>
  );
}
