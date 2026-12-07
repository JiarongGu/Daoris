import { Box } from "../atoms/box.tsx";
import { at, later } from "../gallery/rows.ts";
import { EvidenceLine } from "./evidence-line.tsx";

/// Read, guessed by a model tier, and measured.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      <EvidenceLine evidence={{ how: "read", asOf: at }} />
      <EvidenceLine evidence={{ how: "guessed", asOf: at, tier: "fast" }} />
      <EvidenceLine evidence={{ how: "measured", asOf: later }} />
    </Box>
  );
}
