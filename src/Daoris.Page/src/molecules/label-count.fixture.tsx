import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { LabelCount } from "./label-count.tsx";

/// A neutral count, the owner's, and none stated.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      <LabelCount label={ui("side.label")} count="4" state="Idle" />
      <LabelCount label={ui("state.needs-you")} count="2" state="NeedsYou" />
      <LabelCount label={ui("state.done")} count="" state="Done" />
    </Box>
  );
}
