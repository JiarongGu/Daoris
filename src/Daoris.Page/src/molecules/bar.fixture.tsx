import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Chip } from "../atoms/chip.tsx";
import { Bar } from "./bar.tsx";
import { StateMark } from "./state-mark.tsx";

/// A session's bar (its line, its state, its cast as parts, its act) and a place's (a title alone).
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <Bar title="Rebuild the gallery" sub="daoris · main" mark={<StateMark state="Working" />}
        parts={<Box className="parts"><Chip>builder</Chip><Chip>reviewer</Chip></Box>} end={<Button size="sm">{ui("lines.act.stop")}</Button>} />
      <Bar title={ui("place.accounts")} />
    </Box>
  );
}
