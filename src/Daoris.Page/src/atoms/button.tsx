import type { ComponentProps } from "react";
import "./button.css";

export function Button({ size = "sm", variant = "default", full, ...rest }: {
  full?: boolean;
  size?: "sm" | "square"; variant?: "default" | "ghost" | "primary" | "danger";
} & Omit<ComponentProps<"button">, "className" | "style">) {
  return <button type="button" {...rest} className={`button ${variant} ${size}${full ? " full" : ""}`} />;
}
