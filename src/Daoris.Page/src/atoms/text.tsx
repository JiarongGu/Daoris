import type { ReactNode } from "react";

/// A run of text. `tone` names a role (`muted`, `strong`), never a colour.
export function Text({ children, tone = "" }: { children: ReactNode; tone?: string }) {
  return <span className={tone ? `text ${tone}` : "text"}>{children}</span>;
}

/// A paragraph of text that keeps its line breaks, for what the owner reads in full; with `role` it is the status line a refusal is said on.
export function Paragraph({ children, role }: { children?: ReactNode; role?: "status" }) {
  return <p className={role ? "refusal" : "paragraph"} role={role}>{children}</p>;
}

export function Heading({ children, level = 2 }: { children: ReactNode; level?: 1 | 2 | 3 }) {
  const H = `h${level}` as const;
  return <H className="heading">{children}</H>;
}
