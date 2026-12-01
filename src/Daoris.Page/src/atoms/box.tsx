import type { HTMLAttributes, ReactNode, Ref } from "react";

type Tag = "div" | "section" | "header" | "footer" | "article" | "nav" | "main" | "aside" | "ul" | "li" | "form" | "dl" | "dt" | "dd";

/// The one container: a named class on a structural element. Every layout above the atoms is made of it. `label` names it for assistive tools, `data` is the id
/// of the row it draws.
export function Box({ as: As = "div", className, label, data, reference, children, ...rest }: {
  as?: Tag; className?: string; label?: string; data?: string; reference?: Ref<HTMLElement>; children?: ReactNode;
} & Omit<HTMLAttributes<HTMLElement>, "className" | "children">) {
  return <As className={className} aria-label={label} data-row={data} ref={reference as never} {...rest}>{children}</As>;
}
