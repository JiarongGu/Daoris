import { h } from "./dom.ts";

/// The only pressable thing. `kind` is `primary` for what the owner answers with, else `quiet`.
export function button(label: string, kind: "primary" | "quiet" = "quiet", title = ""): HTMLButtonElement {
  return h("button", { class: `button ${kind}`, text: label, title, attrs: { type: "button" } });
}

export function nav(label: string, current: boolean, href: string): HTMLAnchorElement {
  return h("a", { class: current ? "nav current" : "nav", text: label, attrs: { href, ...(current ? { "aria-current": "page" } : {}) } });
}
