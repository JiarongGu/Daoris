import type { ComponentProps, ReactNode } from "react";

/// The only pressable thing. `kind` is `primary` for what the owner answers with, else `quiet`; `holding` draws the ring of a held press.
export function Button({ kind = "quiet", holding = false, children, ...rest }: { kind?: "primary" | "quiet"; holding?: boolean; children: ReactNode } & Omit<ComponentProps<"button">, "className">) {
  return <button type="button" className={`button ${kind}${holding ? " holding" : ""}`} {...rest}>{children}</button>;
}

/// An address the window goes to (another place); never leaves it.
export function Link({ href, children }: { href: string; children: ReactNode }) {
  return <a className="link" href={href}>{children}</a>;
}

export function Nav({ label, current, href }: { label: string; current: boolean; href: string }) {
  return <a className={current ? "nav current" : "nav"} href={href} aria-current={current ? "page" : undefined}>{label}</a>;
}
