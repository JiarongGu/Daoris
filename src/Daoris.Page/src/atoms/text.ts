import { h } from "./dom.ts";

/// A run of text. `tone` names a role (`muted`, `strong`), never a colour.
export function text(words: string, tone = ""): HTMLSpanElement {
  return h("span", { class: tone ? `text ${tone}` : "text", text: words });
}

/// A paragraph of text that keeps its line breaks, for what the owner reads in full.
export function paragraph(words: string): HTMLParagraphElement {
  return h("p", { class: "paragraph", text: words });
}

export function heading(words: string, level: 1 | 2 | 3 = 2): HTMLHeadingElement {
  return h(`h${level}`, { class: "heading", text: words });
}
