import { usePress } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { act, row } from "../gallery/rows.ts";
import { RowActs } from "./row-acts.tsx";

const menu = { key: "lines.act.hand-over" } as const;
const session = row("session", {
  acts: [
    act("say-now", "lines.act.say-now"),
    act("stop", "lines.act.stop", { confirm: true }),
    act("to-claude", "lines.act.hand-to", { label: { key: "lines.act.hand-to", args: { agent: "claude-code" } }, menu }),
    act("to-codex", "lines.act.hand-to", { label: { key: "lines.act.hand-to", args: { agent: "codex" } }, menu }),
  ],
});

/// The first act primary, one held to confirm, and two that name one menu.
export function Fixture() {
  return <Box className="gallery-stack"><RowActs row={session} press={usePress()} /></Box>;
}
