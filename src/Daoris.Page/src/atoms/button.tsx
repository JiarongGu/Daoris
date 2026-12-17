import type { ComponentProps } from "react";
import "./button.css";

export function Button({ size = "sm", variant = "default", full, children, title, disabled, onClick, command,
  "aria-label": label, "aria-expanded": expanded, "aria-current": current, "aria-haspopup": popup,
  role, id, tabIndex, "aria-selected": selected, "aria-controls": controls }: {
  full?: boolean;
  command?: string;
  size?: "sm" | "square"; variant?: "default" | "ghost" | "primary" | "danger";
} & Pick<ComponentProps<"button">, "children" | "title" | "disabled" | "onClick" | "aria-label" | "aria-expanded" | "aria-current" |
  "role" | "id" | "tabIndex" | "aria-selected" | "aria-controls" | "aria-haspopup">) {
  return <button type="button" title={title} disabled={disabled} onClick={onClick}
    role={role} id={id} tabIndex={tabIndex} aria-selected={selected} aria-controls={controls}
    data-command={command} aria-label={label} aria-expanded={expanded} aria-current={current} aria-haspopup={popup}
    className={`button ${variant} ${size}${full ? " full" : ""}`}>{children}</button>;
}
