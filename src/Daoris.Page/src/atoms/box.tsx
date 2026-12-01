import type { ReactNode } from "react";

type Tag = "div" | "section" | "header" | "article" | "nav" | "main";

/// The one container: a named class on a structural element. Every layout above the atoms is made of it.
export function Box({ as: As = "div", className, label, data, children }: { as?: Tag; className?: string; label?: string; data?: string; children?: ReactNode }) {
  return <As className={className} aria-label={label} data-row={data}>{children}</As>;
}
