import { h } from "./dom.ts";

/// A glyph that carries meaning with its word beside it (never alone): hidden from reading aloud.
export function icon(glyph: string, tone = ""): HTMLSpanElement {
  return h("span", { class: tone ? `icon ${tone}` : "icon", text: glyph, attrs: { "aria-hidden": "true" } });
}
