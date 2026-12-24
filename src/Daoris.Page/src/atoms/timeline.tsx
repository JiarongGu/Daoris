import type { ReactNode } from "react";
import "./timeline.css";

/// What happened, one below the other on a rail. An item may bring its own mark in place of the dot.
export function Timeline({ label, items }: { label: string; items: { key: string | number; mark?: ReactNode; body: ReactNode }[] }) {
  return <ol className="timeline" aria-label={label}>
    {items.map(({ key, mark, body }) => <li key={key} className={mark ? "marked" : undefined}>{mark}{body}</li>)}
  </ol>;
}
