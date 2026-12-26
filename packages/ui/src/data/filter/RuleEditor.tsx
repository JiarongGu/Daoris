import { NativeSelect, Input } from "../../foundation/Input.tsx";
import { useEffect, useState } from "react";
import { renderIcon } from "../../foundation/Icon.tsx";
import { dayKey } from "../core/format.ts";
import { MiniField } from "../core/Controls.tsx";
import { colorOf } from "../core/palette.ts";
import { useDataWords } from "../core/words.tsx";
import { opsOf, startValue, type FacetValue, type FilterField, type FilterOp, type FilterRule } from "./model.ts";
import "../styles/base.css";
import { CheckInput } from "../../foundation/Check.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import "../styles/filter.css";

/** 编辑一条条件。改了立刻生效，没有单独的“确定”。 */
export function RuleEditor<Row>({ field, rule, facet, onChange }: { field: FilterField<Row>; rule: FilterRule; facet: readonly FacetValue[]; onChange: (rule: FilterRule) => void }) {
  const w = useDataWords();
  const ops = opsOf[field.kind];
  const set = (value: FilterRule["value"]) => onChange({ ...rule, value });
  const swap = (op: FilterOp) => {
    const before = startValue(field.kind, rule.op), after = startValue(field.kind, op);
    const alike = Array.isArray(before) === Array.isArray(after) && typeof before === typeof after && (before === null) === (after === null);
    onChange({ ...rule, op, value: alike ? rule.value : after });
  };
  return <div className="du-data-rule">
    {ops.length > 1 && <label className="du-data-rule-op"><strong>{field.label}</strong><NativeSelect size="sm" value={rule.op} onChange={(next) => swap(next as FilterOp)}>{ops.map((op) => <option key={op} value={op}>{w.ops[op]}</option>)}</NativeSelect></label>}
    {rule.op === "empty" || rule.op === "filled" ? null
      : field.kind === "choice" ? <ChoiceList options={facet} selected={rule.value as readonly string[]} onChange={set} />
      : field.kind === "flag" ? <div className="du-data-choices" role="radiogroup" aria-label={field.label}>{[true, false].map((value) => <label key={String(value)}><CheckInput type="radio" name={rule.id} checked={rule.value === value} onChange={() => set(value)} /><span>{value ? w.yes : w.no}</span></label>)}</div>
      : field.kind === "text" ? <TextValue value={String(rule.value ?? "")} label={field.label} onChange={set} />
      : field.kind === "number" ? rule.op === "between"
        ? <div className="du-data-pair">{([0, 1] as const).map((end) => <MiniField key={end} label={end ? w.maximum : w.minimum}>{(id) => <NumberValue id={id} value={(rule.value as readonly [number | null, number | null])[end]} onChange={(value) => { const pair = [...rule.value as readonly (number | null)[]] as [number | null, number | null]; pair[end] = value; set(pair); }} />}</MiniField>)}</div>
        : <NumberValue label={field.label} value={rule.value as number | null} onChange={set} />
      : rule.op === "within" ? <div className="du-data-quick">{[1, 7, 14, 30, 90].map((days) => <button key={days} type="button" aria-pressed={rule.value === days} onClick={() => set(days)}>{days === 1 ? w.today : w.lastDays(days)}</button>)}</div>
      : rule.op === "between" ? <div className="du-data-pair">{([0, 1] as const).map((end) => <MiniField key={end} label={end ? w.to : w.from}>{(id) => <DayValue id={id} value={(rule.value as readonly [string | null, string | null])[end]} min={end ? (rule.value as readonly (string | null)[])[0] : null} onChange={(value) => { const pair = [...rule.value as readonly (string | null)[]] as [string | null, string | null]; pair[end] = value; set(pair); }} />}</MiniField>)}</div>
      : <DayValue label={field.label} value={rule.value as string | null} onChange={set} />}
  </div>;
}

function TextValue({ value, label, onChange }: { value: string; label: string; onChange: (value: string) => void }) {
  return <SearchField size="sm" value={value} label={label} placeholder={label} onChange={onChange} />;
}

/** 输到一半的“-”“1.”先留在框里，成了数字才报出去。 */
export function NumberValue({ value, onChange, id, label }: { value: number | null; onChange: (value: number | null) => void; id?: string; label?: string }) {
  const [draft, setDraft] = useState(value === null ? "" : String(value));
  useEffect(() => { setDraft((old) => Number(old) === value && old !== "" ? old : value === null ? "" : String(value)); }, [value]);
  const bad = draft.trim() !== "" && Number.isNaN(Number(draft));
  return <Input size="sm" id={id} type="text" inputMode="decimal" autoComplete="off" aria-label={label} aria-invalid={bad || undefined} value={draft} onChange={(next) => {
    const text = next;
    setDraft(text);
    if (text.trim() === "") onChange(null); else if (!Number.isNaN(Number(text))) onChange(Number(text));
  }} />;
}

export function DayValue({ value, onChange, id, label, min }: { value: string | null; onChange: (value: string | null) => void; id?: string; label?: string; min?: string | null }) {
  return <Input size="sm" id={id} type="date" aria-label={label} value={value ?? ""} min={min ?? undefined} max={dayKey(new Date(9999, 11, 31))} onChange={(next) => onChange(next || null)} />;
}

export function ChoiceList({ options, selected, onChange, search = options.length > 8 }: { options: readonly FacetValue[]; selected: readonly string[]; onChange: (chosen: string[]) => void; search?: boolean }) {
  const w = useDataWords();
  const [query, setQuery] = useState("");
  const found = options.filter((option) => option.label.toLowerCase().includes(query.trim().toLowerCase()));
  return <>
    {search && <SearchField size="sm" value={query} onChange={setQuery} label={w.searchValues} />}
    <div className="du-data-choices" role="group" aria-label={w.values}>
      {found.map((option) => <label key={option.value} data-none={option.count === 0 || undefined}>
        <CheckInput checked={selected.includes(option.value)} onChange={() => onChange(selected.includes(option.value) ? selected.filter((item) => item !== option.value) : [...selected, option.value])} />
        {option.icon ? renderIcon(option.icon, "sm") : option.color !== undefined && <i className="du-data-dot" style={{ background: colorOf(option.color) }} />}
        <span>{option.label}</span><small>{option.count.toLocaleString(w.locale)}</small>
      </label>)}
      {!found.length && <p>{w.noValues}</p>}
    </div>
  </>;
}
