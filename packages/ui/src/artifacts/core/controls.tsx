import type { RootProps } from "../../foundation/utils.ts";
import { NumberField } from "../../forms/inputs/Number.tsx";
import { RangeInput, Area, Input, NativeSelect } from "../../foundation/input.tsx";
import { Switch } from "../../forms/choice/Choice.tsx";
import { useId, type CSSProperties } from "react";
import { useArtifactWords } from "../words.tsx";
import { cx, Icon, IconButton, useRoving, type IconSource } from "./foundation.ts";
import "../browser/browser.css";
import { Segments } from "../../foundation/segments.tsx";
import "./controls.css";

export type ControlValue = string | number | boolean;
export type ControlValues = Record<string, ControlValue>;

interface ControlBase {
  id: string;
  label: string;
  help?: string;
  /** 同一组的排在一个小标题下。 */
  group?: string;
  /** 满足条件才出现，例如选了“自定义尺寸”才显示宽高。 */
  when?: (values: ControlValues) => boolean;
}

/**
 * 一个可以调的量。样式微调、模板变量、导出选项共用这一种写法，
 * 应用只给数据，不用为每种产物另画一张表单。
 */
export type Control =
  | (ControlBase & { type: "text"; placeholder?: string; multiline?: boolean; required?: boolean; maxLength?: number })
  | (ControlBase & { type: "range"; min: number; max: number; step?: number; unit?: string })
  | (ControlBase & { type: "number"; min?: number; max?: number; step?: number; unit?: string })
  | (ControlBase & { type: "color"; swatches?: readonly string[] })
  | (ControlBase & { type: "choice"; options: readonly { value: string; label: string; icon?: IconSource; hint?: string }[]; variant?: "segments" | "select" })
  | (ControlBase & { type: "switch" });

export const controlDefault = (control: Control): ControlValue =>
  control.type === "switch" ? false
    : control.type === "range" ? control.min
      : control.type === "number" ? control.min ?? 0
        : control.type === "color" ? control.swatches?.[0] ?? "#000000"
          : control.type === "choice" ? control.options[0]?.value ?? ""
            : "";

/** 必填却空着的那些。提交前用它判断。 */
export const missingControls = (controls: readonly Control[], values: ControlValues): Control[] =>
  controls.filter((control) => control.type === "text" && control.required && (control.when?.(values) ?? true) && !String(values[control.id] ?? "").trim());

export interface ControlListProps extends RootProps {
  controls: readonly Control[];
  values: ControlValues;
  /** 每动一下都会报告，适合实时预览。 */
  onChange: (id: string, value: ControlValue) => void;
  /** 一次调整结束（松手、离开、选定）时报告，适合存盘或重新生成。 */
  onCommit?: ((id: string, value: ControlValue) => void) | undefined;
  /** 原来的值。给了它，改过的项旁边会出现复原。 */
  initial?: ControlValues | undefined;
  disabled?: boolean | undefined;
  /** 指出哪些必填项还空着。 */
  showMissing?: boolean | undefined;
}

export function ControlList({ controls, values, onChange, onCommit, initial, disabled, showMissing, className, style, ref }: ControlListProps) {
  const groups: { name: string | undefined; items: Control[] }[] = [];
  for (const control of controls) {
    if (control.when && !control.when(values)) continue;
    const last = groups.at(-1);
    if (last && last.name === control.group) last.items.push(control);
    else groups.push({ name: control.group, items: [control] });
  }
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-controls", className)}>
      {groups.map((group, index) => (
        <div key={`${group.name ?? ""}-${index}`} role="group" {...(group.name ? { "aria-label": group.name } : {})} className="du-artifacts-controls-group">
          {group.name && <h4>{group.name}</h4>}
          {group.items.map((control) => (
            <ControlRow key={control.id} control={control} value={values[control.id] ?? controlDefault(control)} disabled={disabled} showMissing={showMissing}
              changed={initial !== undefined && initial[control.id] !== undefined && initial[control.id] !== values[control.id]}
              onReset={() => { const back = initial?.[control.id]; if (back !== undefined) { onChange(control.id, back); onCommit?.(control.id, back); } }}
              onChange={(value) => onChange(control.id, value)} onCommit={(value) => onCommit?.(control.id, value)} />
          ))}
        </div>
      ))}
    </div>
  );
}

interface RowProps {
  control: Control;
  value: ControlValue;
  changed: boolean;
  disabled: boolean | undefined;
  showMissing: boolean | undefined;
  onReset: () => void;
  onChange: (value: ControlValue) => void;
  onCommit: (value: ControlValue) => void;
}

function ControlRow({ control, value, changed, disabled, showMissing, onReset, onChange, onCommit }: RowProps) {
  const id = useId();
  const words = useArtifactWords();
  const reset = changed && <IconButton icon="undo" label={words.tweak.resetOne(control.label)} size="xs" onClick={onReset} />;
  const help = control.help && <p id={`${id}-help`} className="du-artifacts-control-help">{control.help}</p>;
  const described = control.help ? { "aria-describedby": `${id}-help` } : {};
  const both = (next: ControlValue) => { onChange(next); onCommit(next); };

  if (control.type === "switch") {
    return (
      <div className="du-artifacts-control du-artifacts-control-inline">
        <div><label htmlFor={id}>{control.label}</label>{help}</div>
        {reset}
        <Switch id={id} checked={value === true} disabled={disabled} onChange={both} {...described} />
      </div>
    );
  }
  if (control.type === "choice" && control.variant !== "select" && control.options.length <= 4) {
    return (
      <div className="du-artifacts-control">
        <div className="du-artifacts-control-head"><span>{control.label}</span>{reset}</div>
        <Segments size="sm" label={control.label} value={String(value)} options={control.options.map((option) => ({ ...option, disabled }))} onChange={both} block />
        {help}
      </div>
    );
  }
  if (control.type === "color") {
    return (
      <div className="du-artifacts-control">
        <div className="du-artifacts-control-head"><span>{control.label}</span>{reset}<output>{String(value)}</output></div>
        <ColorRow label={control.label} value={String(value)} swatches={control.swatches} disabled={disabled} onChange={onChange} onCommit={onCommit} />
        {help}
      </div>
    );
  }
  const missing = Boolean(showMissing && control.type === "text" && control.required && !String(value).trim());
  return (
    <div className="du-artifacts-control">
      <div className="du-artifacts-control-head">
        <label htmlFor={id}>{control.label}{control.type === "text" && control.required && <i aria-hidden="true">*</i>}</label>
        {reset}
        {control.type === "range" && <output htmlFor={id}>{String(value)}{control.unit}</output>}
      </div>
      {control.type === "range" && (
        <RangeInput id={id} min={control.min} max={control.max} step={control.step ?? 1} value={Number(value)} disabled={disabled} {...described}
          aria-valuetext={`${value}${control.unit ?? ""}`}
          style={{ "--_part": `${((Number(value) - control.min) / (control.max - control.min || 1)) * 100}%` } as CSSProperties}
          onChange={onChange}
          onPointerUp={(event) => onCommit(event.currentTarget.valueAsNumber)} onKeyUp={(event) => { if (event.key.startsWith("Arrow") || event.key === "Home" || event.key === "End" || event.key.startsWith("Page")) onCommit(event.currentTarget.valueAsNumber); }} />
      )}
      {control.type === "number" && (
        <NumberField id={id} steppers="split" suffix={control.unit} value={Number(value)} min={control.min} max={control.max} step={control.step} disabled={disabled}
            onChange={(next) => { if (next !== null) onChange(next); }} onCommit={(next) => { if (next !== null) onCommit(next); }} />
      )}
      {control.type === "text" && (control.multiline ? (
        <Area id={id} minRows={3} value={String(value)} placeholder={control.placeholder} maxLength={control.maxLength} disabled={disabled} required={control.required}
          aria-invalid={missing || undefined} {...described} onChange={onChange} onBlur={(event) => onCommit(event.target.value)} />
      ) : (
        <Input id={id} value={String(value)} placeholder={control.placeholder} maxLength={control.maxLength} disabled={disabled} required={control.required}
          aria-invalid={missing || undefined} {...described} onChange={onChange} onBlur={(event) => onCommit(event.target.value)} />
      ))}
      {control.type === "choice" && (
        <NativeSelect block id={id} value={String(value)} options={control.options} disabled={disabled} onChange={both} {...described} />
      )}
      {missing && <p role="alert" className="du-artifacts-control-problem">{words.common.required}</p>}
      {help}
    </div>
  );
}

/* ---------- 单个控件 ---------- */


function ColorRow({ label, value, swatches = [], disabled, onChange, onCommit }: { label: string; value: string; swatches: readonly string[] | undefined; disabled: boolean | undefined; onChange: (value: string) => void; onCommit: (value: string) => void }) {
  const words = useArtifactWords();
  const onKeyDown = useRoving({ selector: "[role=radio]", onMove: (element) => element.click() });
  const known = swatches.some((color) => color.toLowerCase() === value.toLowerCase());
  return (
    <div role="radiogroup" aria-label={label} onKeyDown={onKeyDown} className="du-artifacts-colors">
      {swatches.map((color, index) => {
        const on = color.toLowerCase() === value.toLowerCase();
        return (
          <button key={color} type="button" role="radio" aria-checked={on} aria-label={color} title={color} disabled={disabled} tabIndex={on || (!known && index === 0) ? 0 : -1}
            style={{ backgroundColor: color }} onClick={() => { onChange(color); onCommit(color); }} />
        );
      })}
      <label className="du-artifacts-colors-own" data-on={!known || undefined} style={known ? undefined : { backgroundColor: value }}>
        <span className="du-foundation-hidden">{words.tweak.ownColor}</span>
        {known && <Icon name="plus" size="sm" />}
        <input type="color" value={/^#[\da-f]{6}$/iu.test(value) ? value : "#888888"} disabled={disabled} onChange={(event) => onChange(event.target.value)} onBlur={(event) => onCommit(event.target.value)} />
      </label>
    </div>
  );
}
