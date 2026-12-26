/*
  推理强度。第一格总是“默认”，就是不另外指定；后面是这个模型报告的几档，名字照厂家的写。
  没有报告有哪几档，是一格文字，照着写；明确不能调，只说明一句。
*/
import { useState, type ReactNode } from "react";
import { Button } from "../../foundation/Button.tsx";
import { isComposing, type RootProps, cx } from "../../foundation/utils.ts";
import { Field, type ControlProps } from "../../forms/field/Field.tsx";
import { TextField } from "../../forms/inputs/Text.tsx";
import { Select } from "../../forms/select/Select.tsx";
import { OptionList, type OptionItem } from "../core/Options.tsx";
import { PickerChip, type PickerChipProps } from "../parts/Chip.tsx";
import type { EffortOption, ModelOption } from "../types.ts";
import { usePromptWords, type PromptWords } from "../words.tsx";
import { effortsOf, varies } from "./run.ts";
import "../styles/catalogue.css";
import { Segments } from "../../foundation/Segments.tsx";
import "../styles/pickers.css";

export interface EffortPickerProps {
  /** 各档的名字和说明，从轻到重。没有写到的一档照它自己的名字显示。 */
  efforts: readonly EffortOption[];
  /** 不写是默认。 */
  value: string | undefined;
  onChange: (id: string | undefined) => void;
  /** 当前模型。它报告了哪几档，就能选哪几档。 */
  model?: ModelOption | undefined;
}

/** 这一档叫什么。没有指定时说“默认”。 */
export const effortName = (words: PromptWords, efforts: readonly EffortOption[], id: string | undefined) => id === undefined ? words.effort.usual : id === "default" ? words.effort.reset : efforts.find(effort => effort.id === id)?.name ?? id;

const blank = (words: PromptWords, model?: ModelOption) => model?.efforts?.includes("default") ? words.effort.unspecified : words.effort.usual;
const itemsOf = (words: PromptWords, levels: readonly EffortOption[]) =>
  levels.map(({ id, name, description }) => ({ id, label: id === "default" ? words.effort.reset : name, description }));

interface Note { text: string; wrong?: boolean }

/** 控件下面的一句：这一档是什么，默认是哪一档，或者为什么没有得选。 */
function noteOf(words: PromptWords, { efforts, value, model }: Omit<EffortPickerProps, "onChange">): Note | undefined {
  const levels = effortsOf(model, efforts), differs = varies(model, "efforts");
  if (value !== undefined && levels && !levels.some(({ id }) => id === value)) return { text: words.effort.stray(value), wrong: true };
  if (!levels) return model && { text: words.effort.unknown };
  if (!levels.length) return { text: differs ? words.effort.apart : words.effort.fixed };
  if (value === undefined && model?.efforts?.includes("default")) return { text: words.effort.inherit };
  const usual = model?.defaultEffort, own = value === undefined ? usual === undefined ? words.effort.usualUnknown : words.effort.usualIs(effortName(words, efforts, usual)) : levels.find(({ id }) => id === value)?.description;
  const text = [own, differs && words.effort.shared].filter(Boolean).join(words.effort.then);
  return text ? { text } : undefined;
}

const Written = ({ value, onChange, ...rest }: Pick<EffortPickerProps, "value" | "onChange"> & ControlProps) => {
  const words = usePromptWords();
  return <TextField {...rest} value={value ?? ""} placeholder={words.effort.usual} spellCheck={false} autoComplete="off" onChange={text => onChange(text.trim() || undefined)} />;
};

/** 一排档位加一句说明，放在面板里。 */
export function EffortControl(props: EffortPickerProps & RootProps) {
  const words = usePromptWords(), { efforts, value, onChange, model } = props, levels = effortsOf(model, efforts), note = noteOf(words, props);
  return (
    <div style={props.style} ref={props.ref} className={cx("du-prompt-effort", props.className)}>
      {!levels ? <Written size="sm" aria-label={words.effort.title} value={value} onChange={onChange} />
        : levels.length > 0 && <Segments wrap label={words.effort.title} value={value ?? ""} options={[{ value: "", label: blank(words, model) }, ...itemsOf(words, levels).map(({ id, label, description }) => ({ value: id, label, hint: description }))]} onChange={id => onChange(id || undefined)} />}
      {note && <p className="du-prompt-panel-note" data-tone={note.wrong ? "warning" : undefined}>{note.text}</p>}
    </div>
  );
}

/** 弹出来的单子。上下键只是走，回车或点一下才定下来，然后收起。没有报告有哪几档时照着写，也要按一下才算。 */
function EffortList({ efforts, value, model, onChange, busy, description: more, resettable = true, close }: EffortPickerProps & Pick<EffortChipProps, "busy" | "description" | "resettable"> & { close: () => void }) {
  const words = usePromptWords(), [text, setText] = useState(value ?? ""), levels = effortsOf(model, efforts), note = noteOf(words, { efforts, value: undefined, model });
  const take = (id: string | undefined) => { if (id !== value) onChange(id); close(); };
  if (!levels && !busy) return (
    <div className="du-prompt-panel-section">
      <h3 className="du-prompt-panel-title">{words.effort.title}</h3>
      <div className="du-prompt-effort-own" onKeyDown={event => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); take(text.trim() || undefined); } }}>
        <TextField size="sm" aria-label={words.effort.title} value={text} placeholder={words.effort.usual} spellCheck={false} autoComplete="off" onChange={setText} />
        <Button size="sm" variant="solid" tone="accent" onClick={() => take(text.trim() || undefined)}>{words.model.use}</Button>
      </div>
      <p className="du-prompt-panel-note">{note?.text ?? words.effort.unknown}</p>
      {more && <p className="du-prompt-panel-note">{more}</p>}
    </div>
  );
  // 还在读的时候先有默认和正在用的一档，读到了再补齐。补齐时重新落在正在用的一档上，免得行挪了位置，回车选错。
  const known = levels ?? [], items: OptionItem[] = [
    ...resettable || value === undefined ? [{ id: "", label: blank(words, model), description: levels && !note?.wrong ? note?.text : undefined }] : [],
    ...itemsOf(words, known),
    // 正在用、却没有报告的一档留在单子里，看得到，也说得清。
    ...value === undefined || known.some(({ id }) => id === value) ? [] : [{ id: value, label: effortName(words, efforts, value), ...levels && { description: words.effort.stray(value), tone: "warning" as const } }],
  ];
  const foot = busy && !levels ? words.effort.reading : varies(model, "efforts") ? words.effort.shared : undefined;
  return <OptionList key={levels ? "read" : "reading"} label={words.effort.title} items={items} value={value ?? ""} onSelect={id => take(id || undefined)} busy={busy} footer={(foot || more) && <>{foot && <p className="du-prompt-panel-note" role="status">{foot}</p>}{more && <p className="du-prompt-panel-note">{more}</p>}</>} />;
}

export interface EffortChipProps extends EffortPickerProps, Pick<PickerChipProps, "icon" | "tone" | "disabled" | "onOpenChange" | "aria-label">, RootProps<HTMLButtonElement> {
  /** 还在读有哪几档。 */
  busy?: boolean | undefined;
  /** 单子最下面的一两句：什么时候改，改了会怎样。 */
  description?: ReactNode;
  /** 选定过一档以后回不到“默认”的，写 `false`，单子里就不列它。 */
  resettable?: boolean | undefined;
  /** 停在这一枚上时说的话。不写就说它是什么。 */
  hint?: string | undefined;
}

/** 一枚：现在是哪一档。选定一档就收起，只叫一次 onChange。明确不能调的那一枚按不开，停在上面看得到原因。 */
export function EffortPicker({ icon = "bulb", tone, disabled, onOpenChange, "aria-label": spoken, busy, description, resettable, hint, className, style, ref, ...props }: EffortChipProps) {
  const words = usePromptWords(), { efforts, value, model } = props;
  const fixed = effortsOf(model, efforts)?.length === 0 && value === undefined, name = fixed ? words.effort.none : value === undefined ? blank(words, model) : effortName(words, efforts, value);
  return (
    <PickerChip className={className} style={style} ref={ref} icon={icon} tone={tone} title={words.effort.title} width={280} align="end" disabled={disabled} aria-disabled={fixed || undefined} arrow={!fixed} onOpenChange={onOpenChange}
      hint={fixed ? noteOf(words, props)?.text : hint ?? words.effort.title} aria-label={spoken ?? words.effort.current(name)} data-part="effort" panel={close => <EffortList {...props} busy={busy} description={description} resettable={resettable} close={close} />}>
      {name}
    </PickerChip>
  );
}

export interface EffortFieldProps extends EffortPickerProps, RootProps {
  label?: string | undefined;
  disabled?: boolean | undefined;
}

/** 表单里的一格。以前写下、现在没有报告的一档还留在单子里，看得到，也说得清。 */
export function EffortField({ label, disabled, className, style, ref, ...props }: EffortFieldProps) {
  const words = usePromptWords(), { efforts, value, onChange, model } = props, levels = effortsOf(model, efforts), note = noteOf(words, props);
  const usual = !levels?.length ? words.effort.none : model?.defaultEffort === undefined || model.efforts?.includes("default") ? blank(words, model) : words.effort.usualWith(effortName(words, efforts, model.defaultEffort));
  const options = levels && [{ value: "", label: usual }, ...itemsOf(words, levels).map(({ id, label, description }) => ({ value: id, label, ...(description ? { description } : {}) })),
    ...(value === undefined || levels.some(({ id }) => id === value) ? [] : [{ value, label: value }])];
  return (
    <Field style={style} ref={ref} className={className} label={label ?? words.effort.title} disabled={disabled || options?.length === 1} help={note?.wrong ? undefined : note?.text} warning={note?.wrong ? note.text : undefined}>
      {options ? <Select value={value ?? ""} options={options} onChange={id => onChange(id || undefined)} /> : <Written value={value} onChange={onChange} />}
    </Field>
  );
}
