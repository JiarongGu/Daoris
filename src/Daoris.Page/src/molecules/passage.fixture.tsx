import { Box } from "../atoms/box.tsx";
import { Passage } from "./passage.tsx";

/// A file's text under its caption, and one with none.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <Passage caption="AGENTS.md" text={"# The brief\n\nEvery change keeps these:\n- Local operation needs no remote."} />
      <Passage text="A text with no caption." />
    </Box>
  );
}
