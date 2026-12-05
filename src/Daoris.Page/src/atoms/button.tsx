import type { ComponentProps, MouseEvent, ReactNode } from "react";
import "./button.css";

/// The only pressable thing, `type="button"`. `variant` is `primary` for what the owner answers with, `default`, `ghost` (no edge), `danger` or `search` (the side panel's field, which opens the palette); `size` is
/// `control`, `sm`, `square` (an icon alone) or `sm-square` (an icon alone, small); `aria-pressed` is drawn as pressed. `holding` draws the fill of a held press, which `sending` follows.
export function Button({ variant = "default", size = "control", holding = false, children, ...rest }: {
  variant?: "primary" | "default" | "ghost" | "danger" | "search"; size?: "control" | "sm" | "square" | "sm-square"; holding?: boolean; children: ReactNode;
} & Omit<ComponentProps<"button">, "className">) {
  return <button type="button" className={`button ${variant} ${size}${holding ? " holding" : ""}`} {...rest}>{children}</button>;
}

/// An address the window goes to (another place); never leaves it. `className` is the molecule's own name for how it is drawn.
export function Link({ href, children, className = "link", current, label, data, onClick }: { href: string; children: ReactNode; className?: string; current?: boolean; label?: string; data?: string; onClick?: (event: MouseEvent<HTMLAnchorElement>) => void }) {
  return <a className={className} href={href} aria-current={current ? "page" : undefined} aria-label={label} title={label} data-row={data} onClick={onClick}>{children}</a>;
}
