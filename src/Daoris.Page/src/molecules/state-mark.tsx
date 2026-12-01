import type { Key, RowState } from "../gen/contract.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";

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
export function StateMark({ state }: { state: RowState }) {
  const mark = marks[state];
  return <Box className={`state-mark ${mark.tone}`}><Icon glyph={mark.glyph} tone={mark.tone} /><Text tone="strong">{ui(mark.word)}</Text></Box>;
}
