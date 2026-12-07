import { Box } from "../atoms/box.tsx";
import { act, press } from "../gallery/rows.ts";
import { ActButton } from "./act-button.tsx";

/// The primary act with its tip, a plain one, and one held to confirm.
export function Fixture() {
  return (
    <Box className="gallery-row">
      <ActButton act={act("say", "lines.act.say", { tip: { key: "lines.act.say.tip" } })} primary press={press} />
      <ActButton act={act("stop-turn", "lines.act.stop-turn")} primary={false} press={press} />
      <ActButton act={act("remove", "agents.account.act.remove", { confirm: true })} primary={false} press={press} />
    </Box>
  );
}
