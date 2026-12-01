import { ui } from "../core/translate.ts";
import { places, type Place } from "../core/router.ts";
import { h } from "../atoms/dom.ts";
import { nav } from "../atoms/button.ts";

/// The window's frame: a rail of the places and one pane for the place shown. The rail holds only the places there are.
export function frame(current: Place, pane: HTMLElement): HTMLElement {
  const rail = h("nav", { class: "rail", attrs: { "aria-label": ui("rail.label") } },
    ...places.map((place) => nav(ui(`rail.${place}`), place === current, `#${place}`)));
  return h("div", { class: "frame" }, rail, h("main", { class: "pane" }, pane));
}
