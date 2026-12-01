/// A place to type: one line, or with `lines` a box that keeps its line breaks. `label` names it for the reader and for assistive tools.
export function Field({ label, value, onChange, lines = 1 }: { label: string; value: string; onChange: (value: string) => void; lines?: number }) {
  return lines > 1
    ? <textarea className="field" aria-label={label} placeholder={label} rows={lines} value={value} onChange={(e) => onChange(e.target.value)} />
    : <input className="field" type="text" aria-label={label} placeholder={label} value={value} onChange={(e) => onChange(e.target.value)} />;
}
