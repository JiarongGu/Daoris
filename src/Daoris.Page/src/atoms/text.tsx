import type { ReactNode } from "react";
import "./text.css";

type Tone = "soft" | "faint" | "strong" | "title" | "small" | "caption" | "preview" | "meta" | "state" | "wait"
  | "attention" | "live" | "warning" | "muted" | "notice" | "ok" | "fail" | "code" | "aside";

export function Text({ children, tone }: { children: ReactNode; tone?: Tone }) {
  return <span className={tone ? `text ${tone}` : "text"}>{children}</span>;
}

/// Keep the owner's line breaks in authored text. A clamped one shows how it begins. A centered one stands under the question on the start.
export function Paragraph({ children, tone, lines = false, clamp = false, centered = false }: {
  children: ReactNode; tone?: "soft" | "read"; lines?: boolean; clamp?: boolean; centered?: boolean;
}) {
  return <p className={`paragraph${tone ? " " + tone : ""}${lines ? " lines" : ""}${clamp ? " clamp" : ""}${centered ? " centered" : ""}`}>{children}</p>;
}

/// `line` sets a page's first heading as one line among controls, where the page itself says what it is.
export function Heading({ children, level = 2, title, attention, line }: {
  children: ReactNode; level?: 1 | 2 | 3; title?: string; attention?: boolean; line?: boolean;
}) {
  const H = `h${level}` as const;
  return <H className={`heading level-${level}${attention ? " attention" : ""}${line ? " line" : ""}`} title={title}>{children}</H>;
}
