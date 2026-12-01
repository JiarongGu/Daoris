import type { KeyboardEvent, Ref } from "react";
import "./field.css";

/// A place to type: one line, or with `lines` a box that keeps its line breaks and grows with them (to eight). `label` names it for the reader and for assistive
/// tools; `bare` draws no edge, for a field that lives inside a box that has one (the composer).
export function Field({ label, value, onChange, lines = 1, bare = false, placeholder, invalid = false, disabled = false, onKeyDown, reference }: {
  label: string; value: string; onChange: (value: string) => void; lines?: number; bare?: boolean; placeholder?: string; invalid?: boolean; disabled?: boolean;
  onKeyDown?: (event: KeyboardEvent) => void; reference?: Ref<HTMLTextAreaElement & HTMLInputElement>;
}) {
  const shared = { className: `field${bare ? " bare" : ""}`, "aria-label": label, "aria-invalid": invalid || undefined, placeholder: placeholder ?? label, value, disabled, onKeyDown };
  return lines > 1
    ? <textarea {...shared} ref={reference} rows={lines} onChange={(e) => onChange(e.target.value)} />
    : <input {...shared} ref={reference} type="text" onChange={(e) => onChange(e.target.value)} />;
}
