import { number } from "../core/translate.ts";
import { Box } from "./box.tsx";
import { Meter } from "./meter.tsx";
import { Text } from "./text.tsx";

/// A bar empty, part full, full and past full; a ring part full and full.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      {[0, 38, 100, 140].map((share) => <Box key={share} className="gallery-row"><Meter share={share} label={`${number(share)}%`} /><Text>{number(share)}%</Text></Box>)}
      <Box className="gallery-row"><Meter ring share={38} label="38%" /><Meter ring share={100} label="100%" /></Box>
    </Box>
  );
}
