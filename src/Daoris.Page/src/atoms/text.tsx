import type { ReactNode } from "react";
import "./text.css";

type Tone = "soft" | "faint" | "strong" | "title" | "small" | "caption" | "preview" | "meta" | "state" | "wait"
  | "attention" | "live" | "warning" | "muted" | "notice";

export function Text({ children, tone }: { children: ReactNode; tone?: Tone }) {
  return <span className={tone ? `text ${tone}` : "text"}>{children}</span>;
}

/// Keep the owner's line breaks in authored text.
export function Paragraph({ children, tone, lines = false }: { children: ReactNode; tone?: "soft" | "read"; lines?: boolean }) {
  return <p className={`paragraph${tone ? " " + tone : ""}${lines ? " lines" : ""}`}>{children}</p>;
}

export function Heading({ children, level = 2, title, attention }: {
  children: ReactNode; level?: 1 | 2 | 3; title?: string; attention?: boolean;
}) {
  const H = `h${level}` as const;
  return <H className={`heading level-${level}${attention ? " attention" : ""}`} title={title}>{children}</H>;
}
