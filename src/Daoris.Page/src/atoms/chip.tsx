import type { ReactNode } from "react";
import "./chip.css";

/// A small outlined capsule: a part of a line, or with `onClick` a pick that stays pressed while it is the one chosen.
export function Chip({ children, picked, onClick }: { children: ReactNode; picked?: boolean; onClick?: () => void }) {
  return onClick
    ? <button type="button" className={`chip pick${picked ? " picked" : ""}`} aria-pressed={picked} onClick={onClick}>{children}</button>
    : <span className="chip">{children}</span>;
}

/// A word on a soft ground; `tone` is `neutral`, `accent`, `you`, `ok` or `fail`.
export function Pill({ children, tone = "neutral" }: { children: ReactNode; tone?: "neutral" | "accent" | "you" | "ok" | "fail" }) {
  return <span className={`pill ${tone}`}>{children}</span>;
}

/// A number the owner reads at a glance: the amber count of what waits, or a neutral one.
export function Count({ children, tone = "neutral", label }: { children: ReactNode; tone?: "neutral" | "you"; label?: string }) {
  return <span className={`count ${tone}`} aria-label={label}>{children}</span>;
}
