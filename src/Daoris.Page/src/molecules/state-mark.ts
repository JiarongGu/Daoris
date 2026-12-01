import type { Key, RowState } from "../gen/contract.ts";
import { ui } from "../core/translate.ts";
import { h } from "../atoms/dom.ts";
import { icon } from "../atoms/icon.ts";
import { text } from "../atoms/text.ts";

const marks: Record<RowState, { glyph: string; tone: string; word: Key }> = {
  Idle: { glyph: "○", tone: "idle", word: "state.idle" },
  Working: { glyph: "◐", tone: "working", word: "state.working" },
  Waiting: { glyph: "◔", tone: "waiting", word: "state.waiting" },
  NeedsYou: { glyph: "●", tone: "needs", word: "state.needs-you" },
  Done: { glyph: "✓", tone: "done", word: "state.done" },
  Failed: { glyph: "✕", tone: "failed", word: "state.failed" },
  Off: { glyph: "–", tone: "off", word: "state.off" },
};

/// A state is a colour, a glyph and a word together, so none of them has to be seen to be known.
export function stateMark(state: RowState): HTMLSpanElement {
  const mark = marks[state];
  return h("span", { class: `state-mark ${mark.tone}` }, icon(mark.glyph, mark.tone), text(ui(mark.word), "strong"));
}
