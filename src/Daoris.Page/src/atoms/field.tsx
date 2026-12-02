import type { KeyboardEvent, Ref } from "react";
import "./field.css";

/// A place to type: one line, or with `lines` a box that keeps its line breaks and grows with them (to eight). `label` names it for the reader and for assistive
/// tools; `bare` draws no edge, for a field that lives inside a box that has one (the composer); `confidential` hides what is typed (one line, never echoed, never
/// offered to the browser's memory of what was typed; the browser's own eye shows it to the owner typing).
export function Field({ label, value, onChange, lines = 1, bare = false, confidential = false, placeholder, invalid = false, disabled = false, onKeyDown, reference, combo, focused = false }: {
  label: string; value: string; onChange: (value: string) => void; lines?: number; bare?: boolean; confidential?: boolean; placeholder?: string; invalid?: boolean; disabled?: boolean;
  onKeyDown?: (event: KeyboardEvent) => void; reference?: Ref<HTMLTextAreaElement & HTMLInputElement>;
  /** Makes the field the box of a list it searches (a combobox): the list it controls and the option the arrows are on. `focused` takes the focus on arriving. */
  combo?: { controls: string; active?: string }; focused?: boolean;
}) {
  const shared = { className: `field${bare ? " bare" : ""}`, "aria-label": label, "aria-invalid": invalid || undefined, placeholder: placeholder ?? label, value, disabled, onKeyDown, autoFocus: focused,
    ...(combo ? { role: "combobox", "aria-expanded": true, "aria-controls": combo.controls, "aria-activedescendant": combo.active, "aria-autocomplete": "list" as const } : {}) };
  return lines > 1 && !confidential
    ? <textarea {...shared} ref={reference} rows={lines} onChange={(e) => onChange(e.target.value)} />
    : <input {...shared} ref={reference} type={confidential ? "password" : "text"} autoComplete={confidential ? "off" : undefined} spellCheck={confidential ? false : undefined} onChange={(e) => onChange(e.target.value)} />;
}
