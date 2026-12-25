import { useId, useRef, type CSSProperties, type ReactNode } from "react";
import { useArtifactWords } from "../words.tsx";
import { cx, Icon, IconButton, isComposing, renderIcon, useRoving, type IconSource } from "./foundation.ts";
import { Segmented } from "./parts.tsx";
import "../browser/browser.css";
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
  | (ControlBase & { type: "choice"; options: readonly { value: string; label: string; icon?: IconSource; hint?: string }[]; look?: "segments" | "select" })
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

export interface ControlListProps {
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
  className?: string | undefined;
}

export function ControlList({ controls, values, onChange, onCommit, initial, disabled, showMissing, className }: ControlListProps) {
  const groups: { name: string | undefined; items: Control[] }[] = [];
  for (const control of controls) {
    if (control.when && !control.when(values)) continue;
    const last = groups.at(-1);
    if (last && last.name === control.group) last.items.push(control);
    else groups.push({ name: control.group, items: [control] });
  }
  return (
    <div className={cx("du-artifacts-controls", className)}>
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
  if (control.type === "choice" && control.look !== "select" && control.options.length <= 4) {
    return (
      <div className="du-artifacts-control">
        <div className="du-artifacts-control-head"><span>{control.label}</span>{reset}</div>
        <Segmented label={control.label} value={String(value)} options={control.options.map((option) => ({ ...option, disabled }))} onChange={both} block />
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
        <input id={id} type="range" min={control.min} max={control.max} step={control.step ?? 1} value={Number(value)} disabled={disabled} {...described}
          aria-valuetext={`${value}${control.unit ?? ""}`} className="du-artifacts-range"
          style={{ "--_part": `${((Number(value) - control.min) / (control.max - control.min || 1)) * 100}%` } as CSSProperties}
          onChange={(event) => onChange(event.target.valueAsNumber)}
          onPointerUp={(event) => onCommit(event.currentTarget.valueAsNumber)} onKeyUp={(event) => { if (event.key.startsWith("Arrow") || event.key === "Home" || event.key === "End" || event.key.startsWith("Page")) onCommit(event.currentTarget.valueAsNumber); }} />
      )}
      {control.type === "number" && (
        <NumberBox id={id} label={control.label} value={Number(value)} min={control.min} max={control.max} step={control.step} unit={control.unit} disabled={disabled} onChange={both} />
      )}
      {control.type === "text" && (control.multiline ? (
        <textarea id={id} className="du-artifacts-input" rows={3} value={String(value)} placeholder={control.placeholder} maxLength={control.maxLength} disabled={disabled} required={control.required}
          aria-invalid={missing || undefined} {...described} onChange={(event) => onChange(event.target.value)} onBlur={(event) => onCommit(event.target.value)} />
      ) : (
        <input id={id} className="du-artifacts-input" value={String(value)} placeholder={control.placeholder} maxLength={control.maxLength} disabled={disabled} required={control.required}
          aria-invalid={missing || undefined} {...described} onChange={(event) => onChange(event.target.value)} onBlur={(event) => onCommit(event.target.value)} />
      ))}
      {control.type === "choice" && (
        <Select id={id} value={String(value)} options={control.options} disabled={disabled} onChange={both} {...described} />
      )}
      {missing && <p role="alert" className="du-artifacts-control-problem">{words.common.required}</p>}
      {help}
    </div>
  );
}

/* ---------- 单个控件 ---------- */

export interface SwitchProps {
  id?: string;
  checked: boolean;
  onChange: (checked: boolean) => void;
  disabled?: boolean | undefined;
  label?: string;
  "aria-describedby"?: string;
}

export function Switch({ id, checked, onChange, disabled, label, ...rest }: SwitchProps) {
  return (
    <button {...rest} {...(id ? { id } : {})} type="button" role="switch" aria-checked={checked} {...(label ? { "aria-label": label } : {})} disabled={disabled}
      className="du-artifacts-switch" onClick={() => onChange(!checked)}><span /></button>
  );
}

export function Select({ id, label, value, options, onChange, disabled, className, ...rest }: {
  id?: string; label?: string; value: string; options: readonly { value: string; label: string }[]; onChange: (value: string) => void; disabled?: boolean | undefined; className?: string; "aria-describedby"?: string;
}) {
  return (
    <span className={cx("du-artifacts-select", className)}>
      <select {...rest} id={id} aria-label={label} value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)}>
        {options.map((option) => <option key={option.value} value={option.value}>{option.label}</option>)}
      </select>
      <Icon name="chevronDown" size="sm" />
    </span>
  );
}

export interface OptionCard {
  value: string;
  label: string;
  detail?: ReactNode;
  icon?: IconSource;
  disabledReason?: string | undefined;
}

/** 带说明的几选一，用在分享范围、导出格式这类要先看清楚再选的地方。 */
export function OptionList({ label, value, options, onChange, disabled, className }: { label: string; value: string | undefined; options: readonly OptionCard[]; onChange: (value: string) => void; disabled?: boolean | undefined; className?: string }) {
  const onKeyDown = useRoving({ selector: "[role=radio]", orientation: "both", onMove: (element) => element.click() });
  const first = options.some((option) => option.value === value) ? value : options.find((option) => !option.disabledReason)?.value;
  return (
    <div role="radiogroup" aria-label={label} onKeyDown={onKeyDown} className={cx("du-artifacts-options", className)}>
      {options.map((option) => (
        <button key={option.value} type="button" role="radio" aria-checked={option.value === value} aria-disabled={Boolean(option.disabledReason) || undefined} disabled={disabled}
          tabIndex={option.value === first ? 0 : -1} className="du-artifacts-option" onClick={() => { if (!option.disabledReason && option.value !== value) onChange(option.value); }}>
          {option.icon && <span className="du-artifacts-option-icon">{renderIcon(option.icon, "lg")}</span>}
          <span className="du-artifacts-option-text"><span>{option.label}</span>{(option.disabledReason || option.detail) && <small>{option.disabledReason ?? option.detail}</small>}</span>
          <span aria-hidden="true" className="du-artifacts-option-dot" />
        </button>
      ))}
    </div>
  );
}

function NumberBox({ id, label, value, min, max, step = 1, unit, disabled, onChange }: { id: string; label: string; value: number; min?: number | undefined; max?: number | undefined; step?: number | undefined; unit?: string | undefined; disabled?: boolean | undefined; onChange: (value: number) => void }) {
  const words = useArtifactWords();
  const keep = (next: number) => Math.min(max ?? Infinity, Math.max(min ?? -Infinity, next));
  const input = useRef<HTMLInputElement>(null);
  const settle = () => {
    const node = input.current;
    if (!node) return;
    const next = keep(node.valueAsNumber);
    if (Number.isNaN(next)) { node.value = String(value); return; }
    node.value = String(next);
    if (next !== value) onChange(next);
  };
  return (
    <span className="du-artifacts-number">
      <IconButton icon="minus" label={words.common.less(label)} size="xs" disabled={disabled || (min !== undefined && value <= min)} hint={false} onClick={() => onChange(keep(value - step))} />
      <input ref={input} id={id} key={value} type="number" defaultValue={value} min={min} max={max} step={step} disabled={disabled} onBlur={settle}
        onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); settle(); } }} />
      {unit && <span aria-hidden="true">{unit}</span>}
      <IconButton icon="plus" label={words.common.more(label)} size="xs" disabled={disabled || (max !== undefined && value >= max)} hint={false} onClick={() => onChange(keep(value + step))} />
    </span>
  );
}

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
