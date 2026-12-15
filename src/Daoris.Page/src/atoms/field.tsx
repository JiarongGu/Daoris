import { useRef } from "react";
import "./field.css";

type Props = { label: string; value?: string; edit: (text: string) => void; submit?: () => void };

export function Field({ label, value, edit, submit }: Props) {
  return <label className="field">{label}
    <input value={value ?? ""} onChange={event => edit(event.currentTarget.value)}
      onKeyDown={event => {
        if (event.key === "Enter" && !event.repeat && !event.nativeEvent.isComposing && event.keyCode !== 229) submit?.();
      }} />
  </label>;
}

export function DraftField({ label, value, edit, submit }: Props) {
  const composing = useRef(false);
  return <textarea className="draft" rows={2} aria-label={label} placeholder={label} value={value ?? ""}
    onChange={event => edit(event.currentTarget.value)}
    onCompositionStart={() => { composing.current = true; }}
    onCompositionEnd={() => { composing.current = false; }}
    onKeyDown={event => {
      if (!submit || event.key !== "Enter" || event.shiftKey || composing.current ||
          event.nativeEvent.isComposing || event.keyCode === 229) return;
      event.preventDefault();
      if (!event.repeat) submit();
    }} />;
}
