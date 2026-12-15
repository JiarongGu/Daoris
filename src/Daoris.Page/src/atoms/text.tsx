import type { ReactNode } from "react";
import "./text.css";

type Tone = "soft" | "faint" | "strong" | "title" | "small" | "small faint" | "preview" | "meta" | "state" | "wait";

export function Text({ children, tone }: { children: ReactNode; tone?: Tone }) {
  return <span className={tone ? `text ${tone}` : "text"}>{children}</span>;
}

/// Keep the owner's line breaks in authored text.
export function Paragraph({ children, tone, lines = false }: { children: ReactNode; tone?: "soft" | "read"; lines?: boolean }) {
  return <p className={`paragraph${tone ? " " + tone : ""}${lines ? " lines" : ""}`}>{children}</p>;
}

export function Heading({ children, level = 2, title }: { children: ReactNode; level?: 1 | 2 | 3; title?: string }) {
  const H = `h${level}` as const;
  return <H className={`heading level-${level}`} title={title}>{children}</H>;
}
