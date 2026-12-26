import { useState } from "react";
import { NumberField } from "../../forms/inputs/Number.tsx";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { PickerChip } from "../parts/Chip.tsx";
import type { BudgetUnit, BudgetValue } from "../types.ts";
import { usePromptWords, type PromptWords } from "../words.tsx";
import "../styles/catalogue.css";
import { Segments } from "../../foundation/Segments.tsx";
import "../styles/pickers.css";

export const budgetText = (value: BudgetValue, units: readonly BudgetUnit[], words: PromptWords): string => {
  if (!value) return words.budget.none;
  const unit = units.find(item => item.id === value.unit);
  return unit?.format ? unit.format(value.limit) : `${words.amount(value.limit)} ${unit?.name ?? ""}`.trim();
};

export interface BudgetControlProps {
  units: readonly BudgetUnit[];
  value: BudgetValue;
  onChange: (value: BudgetValue) => void;
  /** 这个上限已经用掉多少，与上限同一单位。没有报告就别给。 */
  used?: number;
}

/** 这一次最多做到哪里：按轮数、时间或令牌，应用给哪几种就有哪几种。 */
export function BudgetControl({ units, value, onChange, used, className, style, ref }: BudgetControlProps & RootProps) {
  const words = usePromptWords();
  const [picked, setPicked] = useState(value?.unit ?? units[0]?.id);
  const unit = units.find(item => item.id === (value?.unit ?? picked)) ?? units[0];
  if (!unit) return null;
  const write = (limit: number) => budgetText({ unit: unit.id, limit }, units, words);
  const own = value !== null && !unit.presets.includes(value.limit);
  return (
    <div style={style} ref={ref} className={cx("du-prompt-budget", className)}>
      {units.length > 1 && <Segments block size="sm" label={words.budget.title} value={unit.id} options={units.map(item => ({ value: item.id, label: item.name }))}
        onChange={id => { setPicked(id); const next = units.find(item => item.id === id); if (value && next?.presets[0] !== undefined) onChange({ unit: id, limit: next.presets[0] }); }} />}
      <div className="du-prompt-budget-presets" role="group" aria-label={unit.name}>
        <button type="button" aria-pressed={value === null} onClick={() => onChange(null)}>{words.budget.none}</button>
        {unit.presets.map(limit => <button key={limit} type="button" aria-pressed={value?.limit === limit} onClick={() => onChange({ unit: unit.id, limit })}>{write(limit)}</button>)}
      </div>
      <label className={cx("du-prompt-budget-own", own && "du-prompt-budget-own-on")}>
        <span>{words.budget.custom}</span>
        <NumberField key={unit.id} size="sm" aria-label={`${words.budget.custom}（${unit.name}）`} value={own ? value.limit : null} min={unit.min ?? 1} {...(unit.max === undefined ? {} : { max: unit.max })} step={unit.step ?? 1}
          onCommit={limit => { if (limit !== null) onChange({ unit: unit.id, limit }); }} />
        <span>{unit.name}</span>
      </label>
      {value && used !== undefined && (
        <div className="du-prompt-budget-used"><span>{used >= value.limit ? words.budget.reached : words.budget.used(write(used), write(value.limit))}</span><MeterTrack label={words.budget.title} share={used / Math.max(value.limit, 1e-9)} tone={used >= value.limit ? "danger" : "neutral"} /></div>
      )}
      <p className="du-prompt-panel-note">{words.budget.detail}</p>
    </div>
  );
}

export function BudgetPicker({ disabled, folds, className, style, ref, ...control }: BudgetControlProps & { disabled?: boolean; folds?: boolean } & RootProps<HTMLButtonElement>) {
  const words = usePromptWords();
  const { value, units, used } = control;
  const text = budgetText(value, units, words);
  const share = value && used !== undefined ? used / Math.max(value.limit, 1e-9) : 0;
  return (
    <PickerChip className={className} style={style} ref={ref} icon="target" folds={folds ?? true} title={words.budget.title} width={310} disabled={disabled} tone={share >= 1 ? "danger" : share >= 0.8 ? "warning" : "neutral"} hint={words.budget.current(text)} aria-label={words.budget.current(text)}
      panel={() => <div className="du-prompt-panel du-prompt-panel-section"><h3 className="du-prompt-panel-title">{words.budget.title}</h3><BudgetControl {...control} /></div>}>
      {value ? text : words.unset}
    </PickerChip>
  );
}
