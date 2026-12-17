import { useRef, type Ref } from "react";
import "./field.css";

type Props = { label: string; value?: string; edit: (text: string) => void; submit?: () => void; multiline?: boolean };

export function Choice({ label, value, edit, options, display, disabled }: Props & {
  options: string[]; display?: (value: string) => string; disabled?: (value: string) => boolean;
}) {
  return <label className="field">{label}
    <select value={value} onChange={event => edit(event.currentTarget.value)}>
      {options.map(option => <option key={option} value={option} disabled={disabled?.(option)}>{display ? display(option) : option}</option>)}
    </select>
  </label>;
}

export function Field({ label, value, edit, submit, multiline, search, lines = 2 }: Props & { search?: Ref<HTMLInputElement>; lines?: number }) {
  const composing = useRef(false);
  const Editor = multiline ? "textarea" : "input";
  const draft = multiline || search ? label : undefined;
  const field = <Editor className={multiline ? "draft" : undefined} rows={multiline ? lines : undefined}
    ref={search as never} type={search ? "search" : undefined}
    aria-label={draft} placeholder={draft} value={value ?? ""} onChange={event => edit(event.currentTarget.value)}
    onCompositionStart={() => { composing.current = true; }}
    onCompositionEnd={() => { composing.current = false; }}
    onKeyDown={event => {
      if (!submit || event.key !== "Enter" || multiline && event.shiftKey || composing.current ||
          event.nativeEvent.isComposing || event.keyCode === 229) return;
      event.preventDefault();
      if (!event.repeat) submit();
    }} />;
  return multiline ? field : <label className="field">{!search && label}{field}</label>;
}
