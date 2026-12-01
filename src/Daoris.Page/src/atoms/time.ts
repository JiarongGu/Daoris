import { instant } from "../core/translate.ts";
import { h } from "./dom.ts";

/// An instant as the reader's language writes it; the machine-readable value rides along.
export function time(iso: string): HTMLTimeElement {
  return h("time", { class: "time", text: instant(iso), attrs: { datetime: iso } });
}
