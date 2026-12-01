import { number } from "../core/translate.ts";
import { badge } from "../atoms/badge.ts";
import { h } from "../atoms/dom.ts";
import { heading } from "../atoms/text.ts";

/// A heading with how many stand under it: the count the owner reads at a glance.
export function labelCount(label: string, count: number): HTMLDivElement {
  return h("div", { class: "label-count" }, heading(label, 2), badge(number(count), "count"));
}
