import "./rule.css";

/// A hairline: plain, with a `label` (a step where the work moved), or `dashed` (the read mark).
export function Rule({ label, dashed = false }: { label?: string; dashed?: boolean }) {
  return <div className={`rule${dashed ? " dashed" : ""}`} role="separator" aria-label={label}>{label ? <span>{label}</span> : null}</div>;
}
