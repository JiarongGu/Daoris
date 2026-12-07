import { instant, ui } from "../core/translate.ts";
import { at, later } from "../gallery/rows.ts";
import { Box } from "./box.tsx";
import { Age, Stamp, Time } from "./time.tsx";

/// An instant whole and brief, one with words of its own, and how long ago one was.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      <Time iso={at} />
      <Time iso={at} brief />
      <Stamp iso={later} className="time" tip={instant(later)}>{ui("state.until")}</Stamp>
      <Age iso={at} />
    </Box>
  );
}
