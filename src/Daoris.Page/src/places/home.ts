import type { Store } from "../core/store.ts";
import { show, ui } from "../core/translate.ts";
import { h } from "../atoms/dom.ts";
import { text } from "../atoms/text.ts";
import { labelCount } from "../molecules/label-count.ts";
import { keyedList } from "../organisms/keyed-list.ts";
import { rowView, type Press } from "../organisms/row-view.ts";

/// Home: the three sections the host chose and ordered, each a heading with its count over its rows. It draws what the root row names and nothing else.
export function home(store: Store, press: Press): HTMLElement {
  const place = h("div", { class: "place home" });
  const section = (id: string) => {
    const host = h("section", { class: "section", attrs: { "data-section": id } });
    const draw = () => {
      const row = store.row(id);
      host.replaceChildren(...(row ? [labelCount(show(row.title), row.children.length)] : []));
      if (row) host.append(row.children.length > 0 ? list : text(ui("home.empty"), "muted"));
    };
    const list = keyedList(store, id, (child) => rowView(store, child, press));
    store.subscribe(id, draw);
    draw();
    return host;
  };
  const sections = new Map<string, HTMLElement>();
  const sync = () => {
    const ids = store.row("place/home")?.children ?? [];
    place.replaceChildren(...(ids.length === 0 ? [text(ui("home.connecting"), "muted")] : ids.map((id) => sections.get(id) ?? (sections.set(id, section(id)), sections.get(id)!))));
  };
  store.subscribe("place/home", sync);
  sync();
  return place;
}
