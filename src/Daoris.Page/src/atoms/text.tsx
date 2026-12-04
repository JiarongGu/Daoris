import type { ReactNode } from "react";
import "./text.css";

/// A run of text. `tone` names a role (`soft`, `faint`, `strong`, `mono`, `title`), never a colour. `lang` marks authored content that carries its own.
export function Text({ children, tone = "", lang }: { children: ReactNode; tone?: string; lang?: string }) {
  return <span className={tone ? `text ${tone}` : "text"} lang={lang}>{children}</span>;
}

/// A paragraph; `tone` as for `Text`, and `lines` keeps the line breaks of what the owner wrote.
export function Paragraph({ children, tone = "", lines = false, lang }: { children?: ReactNode; tone?: string; lines?: boolean; lang?: string }) {
  return <p className={`paragraph ${tone}${lines ? " lines" : ""}`} lang={lang}>{children}</p>;
}

export function Heading({ children, level = 2, title }: { children: ReactNode; level?: 1 | 2 | 3; title?: string }) {
  const H = `h${level}` as const;
  return <H className={`heading level-${level}`} title={title}>{children}</H>;
}

/// Inline code and a block of it: mono ink on the sunken ground.
export function Code({ children, block = false }: { children: ReactNode; block?: boolean }) {
  return block ? <pre className="code-block"><code>{children}</code></pre> : <code className="code">{children}</code>;
}
