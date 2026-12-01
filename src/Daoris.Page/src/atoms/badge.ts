import { h } from "./dom.ts";

/// A small word on a coloured ground; `tone` is one of the state tones (`idle`, `working`, `waiting`, `needs`, `done`, `failed`, `off`) or `count`.
export function badge(words: string, tone: string): HTMLSpanElement {
  return h("span", { class: `badge ${tone}`, text: words });
}
