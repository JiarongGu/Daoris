import type { ComponentProps } from "react";
import "./button.css";

export function Button({ size = "sm", variant = "default", className = "", ...rest }: {
  size?: "sm" | "square"; variant?: "default" | "ghost" | "primary" | "danger";
} & ComponentProps<"button">) {
  return <button type="button" className={`button ${variant} ${size} ${className}`} {...rest} />;
}
