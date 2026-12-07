import { Box } from "../atoms/box.tsx";
import { at } from "../gallery/rows.ts";
import { DeadlineChip } from "./deadline-chip.tsx";

/// A deadline past (red at its end) and one far off.
export function Fixture() {
  return <Box className="gallery-row"><DeadlineChip iso={at} /><DeadlineChip iso="2099-12-31T23:59:00Z" /></Box>;
}
