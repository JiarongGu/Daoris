import type { HTMLAttributes, ReactNode, Ref } from "react";
import "./box.css";

type Tag = "div" | "span" | "section" | "header" | "article" | "nav" | "main" | "details" | "summary" | "dl" | "dt" | "dd";

/// The one container: a named class on a structural element. Every layout above the atoms is made of it. `label` names it for assistive tools, `data` is the id
/// of the row it draws.
export function Box({ as: As = "div", className, label, data, reference, children, tone, edge, column, ...rest }: {
  as?: Tag; className?: string; label?: string; data?: string; reference?: Ref<HTMLElement>; children?: ReactNode;
  tone?: "muted" | "surface" | "warning" | "sheet" | "bar" | "resize" | "popover";
  edge?: "top" | "bottom" | "section";
  column?: "regular" | "compact" | "reading";
} & Omit<HTMLAttributes<HTMLElement>, "className" | "children" | "style">) {
  return <As className={className} aria-label={label} data-row={data} ref={reference as never}
    data-tone={tone} data-edge={edge} data-column={column} {...rest}>{children}</As>;
}
