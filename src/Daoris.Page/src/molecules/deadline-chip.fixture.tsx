import { Box } from "../atoms/box.tsx";
import { later, soon } from "../gallery/rows.ts";
import { DeadlineChip } from "./deadline-chip.tsx";

/// A deadline near its end (red) and one hours off, from the gallery's held clock.
export function Fixture() {
  return <Box className="gallery-row"><DeadlineChip iso={soon} /><DeadlineChip iso={later} /></Box>;
}
