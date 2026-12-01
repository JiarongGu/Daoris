import type { Row } from "../gen/contract.ts";
import type { Reply } from "../core/connection.ts";
import type { Store } from "../core/store.ts";
import { show } from "../core/translate.ts";
import { h } from "../atoms/dom.ts";
import { text } from "../atoms/text.ts";
import { time } from "../atoms/time.ts";
import { stateMark } from "../molecules/state-mark.ts";
import { decisionCard } from "./decision-card.ts";

export type Press = (row: string, verb: string, version: number) => Promise<Reply>;

/// One line for a row that asks nothing of the owner: its state, its title, what it waits on and since when.
function rowLine(row: Row): HTMLElement {
  return h("div", { class: "row-line" },
    stateMark(row.state),
    text(show(row.title), "title"),
    row.waitsOn ? text(show(row.waitsOn), "muted") : null,
    row.since ? time(row.since) : null);
}

/// The one renderer of a row, chosen by what the row offers: a row that needs the owner and offers acts is a decision card, any other a line.
export function renderRow(row: Row, press: Press): HTMLElement {
  return row.state === "NeedsYou" && row.acts.length > 0 ? decisionCard(row, press) : rowLine(row);
}

/// A row drawn and kept drawn: it draws again whenever the store holds a newer version of that row, and stops when it has left the page.
export function rowView(store: Store, id: string, press: Press): HTMLElement {
  const host = h("article", { class: "row", attrs: { "data-row": id } });
  let stop = () => {};
  const draw = () => {
    const row = store.row(id);
    if (host.isConnected === false && host.dataset.drawn) { stop(); return; }
    host.dataset.drawn = "1";
    host.replaceChildren(...(row ? [renderRow(row, press)] : []));
  };
  stop = store.subscribe(id, draw);
  draw();
  return host;
}
