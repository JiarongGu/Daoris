import type { Store } from "../core/store.ts";
import { h } from "../atoms/dom.ts";

/// The children of a row, in the order the row gives them, one element per id: an element is made when its id first appears and kept while it stays,
/// so a change to one row never redraws its neighbours.
export function keyedList(store: Store, parentId: string, make: (id: string) => HTMLElement): HTMLElement {
  const list = h("div", { class: "list" });
  const items = new Map<string, HTMLElement>();
  const sync = () => {
    const ids = store.row(parentId)?.children ?? [];
    for (const [id, element] of items) if (!ids.includes(id)) { element.remove(); items.delete(id); }
    ids.forEach((id, i) => {
      let element = items.get(id);
      if (!element) { element = make(id); items.set(id, element); }
      if (list.children[i] !== element) list.insertBefore(element, list.children[i] ?? null);
    });
  };
  store.subscribe(parentId, sync);
  sync();
  return list;
}
