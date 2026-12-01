import type { Evidence, Key } from "../gen/contract.ts";
import { instant, ui } from "../core/translate.ts";
import { h } from "../atoms/dom.ts";
import { text } from "../atoms/text.ts";

const how: Record<string, Key> = { read: "evidence.read", said: "evidence.said", measured: "evidence.measured", guessed: "evidence.guessed" };

/// How a claim is known, as of when, and the model tier that ran where one did: every claim the window shows says it.
export function evidenceLine(evidence: Evidence): HTMLSpanElement {
  const known = how[evidence.how];
  const line = ui("evidence.line", { how: known ? ui(known) : evidence.how, time: instant(evidence.asOf) });
  return h("span", { class: "evidence" }, text(line, "muted"), evidence.tier ? text(ui("evidence.tier", { tier: evidence.tier }), "muted") : null);
}
