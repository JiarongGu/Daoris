import type { ComponentProps } from "react";
import "./button.css";

export function Button({ size = "sm", variant = "default", full, command, ...props }: {
  full?: boolean;
  command?: string;
  size?: "sm" | "square"; variant?: "default" | "ghost" | "primary" | "danger";
} & Pick<ComponentProps<"button">, "children" | "title" | "disabled" | "onClick" | "aria-label" | "aria-expanded" | "aria-current" |
  "role" | "id" | "tabIndex" | "aria-selected" | "aria-controls" | "aria-haspopup">) {
  return <button type="button" {...props} data-command={command} className={`button ${variant} ${size}${full ? " full" : ""}`} />;
}
