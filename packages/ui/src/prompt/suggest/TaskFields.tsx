/* 对话与任务共用一个输入框：切到任务，多出一排字段，写法与发送都不变。 */
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import type { IconName } from "../../foundation/Icon.tsx";
import { PickerChip } from "../parts/Chip.tsx";
import { OptionPicker } from "../pickers/PlacePicker.tsx";
import type { PlaceOption } from "../types.ts";
import { Segments, type SegmentOption } from "../../foundation/Segments.tsx";
import "../styles/suggest.css";

/** 这一句当什么用：对话、任务、计划。 */
export function IntentSwitch({ label, options, value, onChange, className, style, ref }: { label: string; options: readonly SegmentOption[]; value: string; onChange: (id: string) => void } & RootProps) {
  return <Segments style={style} ref={ref} className={className} size="sm" label={label} options={options} value={value} onChange={onChange} />;
}

export type TaskField =
  | { id: string; label: string; icon?: IconName; options: readonly PlaceOption[]; value: string | null; onChange: (id: string) => void; empty?: string; search?: string; onCreate?: (name: string) => void }
  /** 列表表达不了的，例如日期，面板由应用给。 */
  | { id: string; label: string; icon?: IconName; value: string | null; empty?: string; panel: (close: () => void) => ReactNode; width?: number };

export function TaskFields({ fields, label, disabled, className, style, ref }: { fields: readonly TaskField[]; label: string; disabled?: boolean } & RootProps) {
  return (
    <div style={style} ref={ref} className={cx("du-prompt-fields", className)} role="group" aria-label={label}>
      {fields.map(field => "options" in field
        ? <OptionPicker key={field.id} label={field.label} options={field.options} value={field.value} onChange={field.onChange} disabled={disabled} {...(field.icon ? { icon: field.icon } : {})} {...(field.empty ? { empty: field.empty } : {})} {...(field.search ? { search: field.search } : {})} onCreate={field.onCreate} />
        : <PickerChip key={field.id} icon={field.icon} title={field.label} width={field.width ?? 300} disabled={disabled} hint={field.label} aria-label={`${field.label}：${field.value ?? field.empty ?? ""}`} panel={field.panel}>{field.value ?? field.empty ?? field.label}</PickerChip>)}
    </div>
  );
}
