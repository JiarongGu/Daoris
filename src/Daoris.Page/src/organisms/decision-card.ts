import type { Row } from "../gen/contract.ts";
import { say, show, ui } from "../core/translate.ts";
import { h } from "../atoms/dom.ts";
import { paragraph, text } from "../atoms/text.ts";
import { time } from "../atoms/time.ts";
import { actButton } from "../molecules/act-button.ts";
import { evidenceLine } from "../molecules/evidence-line.ts";
import { stateMark } from "../molecules/state-mark.ts";
import type { Press } from "./row-view.ts";

/// The one anatomy of everything that needs the owner: what is asked, what each answer does and where to look (the row's detail, as its unit wrote it),
/// who waits and since when, how it is known, and the acts the row offers, each a button named for its verb. A refusal is said beside the buttons.
export function decisionCard(row: Row, press: Press): HTMLElement {
  const refusal = h("p", { class: "refusal", attrs: { role: "status" } });
  const acts = row.acts.map((act, i) =>
    actButton(act, i === 0, async () => {
      const reply = await press(row.id, act.verb, row.version);
      refusal.textContent = reply.type === "refusal" ? ui("page.refused", { words: say(reply.words) }) : "";
    }));
  return h("section", { class: "decision-card", attrs: { "aria-label": show(row.title) } },
    h("header", { class: "card-head" }, stateMark(row.state), row.since ? time(row.since) : null),
    h("h3", { class: "card-title", text: show(row.title) }),
    row.detail ? paragraph(show(row.detail)) : null,
    row.waitsOn ? text(show(row.waitsOn), "muted") : null,
    evidenceLine(row.evidence),
    h("div", { class: "card-acts" }, ...acts),
    refusal);
}
