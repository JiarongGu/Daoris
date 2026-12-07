import { Box } from "../atoms/box.tsx";
import { at, later } from "../gallery/rows.ts";
import { SaidHead } from "./said-head.tsx";

/// An agent named with the tier that ran, and one unnamed.
export function Fixture() {
  return <Box className="gallery-stack"><SaidHead who="claude-code" tier="strong" iso={at} /><SaidHead iso={later} /></Box>;
}
