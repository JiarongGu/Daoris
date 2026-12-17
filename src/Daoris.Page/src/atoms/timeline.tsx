import type { ReactNode } from "react";
import "./timeline.css";

export function Timeline({ label, items }: { label: string; items: { key: number; body: ReactNode }[] }) {
  return <ol className="timeline" aria-label={label}>
    {items.map(item => <li key={item.key}>{item.body}</li>)}
  </ol>;
}

export function Output({ label, text }: { label: string; text: string }) {
  return <pre className="output" role="region" aria-label={label} tabIndex={0}>{text}</pre>;
}
