import { useId, useRef, type ReactNode, type Ref } from "react";
import { composing } from "../core/keys.ts";
import { Icon } from "./icon.tsx";
import "./field.css";

/// Its list while the platform has it open. `:is` keeps an engine that does not know `:open` from refusing the whole selector.
const opened = ":is(select:open)";

type Props = { label: string; value?: string; edit: (text: string) => void; submit?: () => void; multiline?: boolean };
/// `help` says what a field is for before anything is typed. `problem` says what is wrong with what was, and takes its place.
type Said = { help?: string; problem?: string };

function Under({ id, help, problem }: Said & { id: string }) {
  return (problem || help) && <span id={id} className={problem ? "under problem" : "under"} role={problem ? "alert" : undefined}>{problem ?? help}</span>;
}

/// One of a few known values, in the platform's own list. `compact` puts the label before it on one quiet line.
export function Choice({ label, value, edit, options, display, disabled, compact, help, problem }: Props & Said & {
  compact?: boolean; options: (string | { label: string; options: string[] })[]; display?: (value: string) => string; disabled?: (value: string) => boolean;
}) {
  const under = useId();
  const option = (value: string) => <option key={value} value={value} disabled={disabled?.(value)}>{display ? display(value) : value}</option>;
  return <label className={compact ? "field compact" : "field"}>{label}
    <select value={value} aria-invalid={!!problem || undefined} aria-describedby={help || problem ? under : undefined}
      onChange={event => edit(event.currentTarget.value)}
      onKeyDown={event => { if (event.key === "Escape" && event.currentTarget.matches(opened)) event.stopPropagation(); }}>
      {options.map(item => typeof item === "string" ? option(item)
        : <optgroup key={item.label} label={item.label}>{item.options.map(option)}</optgroup>)}
    </select>
    <Under id={under} help={help} problem={problem} />
  </label>;
}

/// `hint` says what may be typed while the field is empty. Without one, a box and a search show their own label there. In a box of several lines
/// Enter submits and Shift+Enter makes a line. With `chord` Enter makes the line and Ctrl+Enter submits. `code` is for text a program reads.
/// `results` names the list a search moves through while the focus stays in the field, and the one Enter would open.
export function Field({ label, value, edit, submit, multiline, search, lines = 2, suggestions, hint, help, problem, code, input, chord, results }: Props & Said & {
  search?: Ref<HTMLInputElement>; lines?: number; suggestions?: string[]; hint?: string; code?: boolean; input?: Ref<HTMLTextAreaElement>; chord?: boolean;
  results?: { id: string; active?: string };
}) {
  const list = useId(), under = useId();
  const typing = useRef(false);
  const Editor = multiline ? "textarea" : "input";
  const draft = multiline || search ? label : undefined;
  const field = <Editor className={multiline ? code ? "draft code" : "draft" : code ? "code" : undefined} rows={multiline ? lines : undefined}
    ref={(input ?? search) as never} type={search ? "search" : undefined} list={suggestions?.length ? list : undefined} spellCheck={code ? false : undefined}
    aria-invalid={!!problem || undefined} aria-describedby={help || problem ? under : undefined}
    role={results && "combobox"} aria-expanded={results && true} aria-autocomplete={results && "list"}
    aria-controls={results?.id} aria-activedescendant={results?.active}
    aria-label={draft} placeholder={hint ?? draft} value={value ?? ""} onChange={event => edit(event.currentTarget.value)}
    onCompositionStart={() => { typing.current = true; }}
    onCompositionEnd={() => { typing.current = false; }}
    onKeyDown={event => {
      if (!submit || event.key !== "Enter" || typing.current || composing(event)) return;
      if (multiline && (event.shiftKey || chord && !event.ctrlKey && !event.metaKey)) return;
      event.preventDefault();
      if (!event.repeat) submit();
    }} />;
  const said = <Under id={under} help={help} problem={problem} />;
  if (multiline) return help || problem ? <span className="field">{field}{said}</span> : field;
  return <label className={search ? "field search" : "field"}>{search ? <Icon name="search" /> : label}{field}
    {!!suggestions?.length && <datalist id={list}>{suggestions.map(name => <option key={name} value={name} />)}</datalist>}
    {said}
  </label>;
}

/// One thing that is on or off among others, with the words it stands for beside it.
export function Check({ checked, edit, disabled, label, children }: {
  checked: boolean; edit: (checked: boolean) => void; disabled?: boolean; label?: string; children?: ReactNode;
}) {
  return <label className="check">
    <input type="checkbox" aria-label={label} checked={checked} disabled={disabled} onChange={event => edit(event.currentTarget.checked)} />
    {children}
  </label>;
}
