import type { ReactNode } from "react";
import type { Key, RowState } from "../gen/contract.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Icon, type Glyph } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import "./state-mark.css";

const marks: Record<RowState, { glyph: Glyph; tone: string; word: Key }> = {
  Idle: { glyph: "idle", tone: "idle", word: "state.idle" },
  Working: { glyph: "working", tone: "working", word: "state.working" },
  Waiting: { glyph: "waiting", tone: "waiting", word: "state.waiting" },
  NeedsYou: { glyph: "needs", tone: "needs", word: "state.needs-you" },
  Done: { glyph: "done", tone: "done", word: "state.done" },
  Failed: { glyph: "failed", tone: "failed", word: "state.failed" },
  Off: { glyph: "off", tone: "off", word: "state.off" },
  Stopped: { glyph: "off", tone: "off", word: "state.stopped" },
  Todo: { glyph: "idle", tone: "idle", word: "state.todo" },
};

/// The state's word alone, for a line that draws its glyph elsewhere.
export function StateWord({ state }: { state: RowState }) {
  return <Text>{ui(marks[state].word)}</Text>;
}

/// A state is a colour, a glyph and a word together, so none of them has to be seen to be known. `quiet` hides the word where something beside it names the
/// state already (it stays for assistive tools). What follows as `children` is drawn in the mark's own tone.
export function StateMark({ state, quiet = false, children }: { state: RowState; quiet?: boolean; children?: ReactNode }) {
  const mark = marks[state];
  return <Box className={`state-mark ${mark.tone}${quiet ? " quiet" : ""}`}><Icon name={mark.glyph} /><Box className="state-word"><Text>{ui(mark.word)}</Text></Box>{children}</Box>;
}
