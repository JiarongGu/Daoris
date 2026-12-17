import type { ComponentProps } from "react";
import "./button.css";

export function Button({ size = "sm", variant = "default", full, children, title, disabled, onClick, command,
  "aria-label": label, "aria-expanded": expanded, "aria-current": current }: {
  full?: boolean;
  command?: string;
  size?: "sm" | "square"; variant?: "default" | "ghost" | "primary" | "danger";
} & Pick<ComponentProps<"button">, "children" | "title" | "disabled" | "onClick" | "aria-label" | "aria-expanded" | "aria-current">) {
  return <button type="button" title={title} disabled={disabled} onClick={onClick}
    data-command={command} aria-label={label} aria-expanded={expanded} aria-current={current}
    className={`button ${variant} ${size}${full ? " full" : ""}`}>{children}</button>;
}
