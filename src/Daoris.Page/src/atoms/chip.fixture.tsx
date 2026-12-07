import { ui } from "../core/translate.ts";
import { Box } from "./box.tsx";
import { Chip, Count } from "./chip.tsx";

/// A chip as a part of a line and as a pick, picked or not; a count, neutral and the owner's.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      <Box className="gallery-row"><Chip>main</Chip><Chip>{ui("account.next")}</Chip></Box>
      <Box className="gallery-row"><Chip onClick={() => {}}>shenora</Chip><Chip picked onClick={() => {}}>daoris</Chip></Box>
      <Box className="gallery-row"><Count>3</Count><Count tone="you" label={ui("state.needs-you")}>12</Count></Box>
    </Box>
  );
}
