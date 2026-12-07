import { later } from "../gallery/rows.ts";
import { Until } from "./until.tsx";

/// When a wait ends.
export function Fixture() {
  return <Until iso={later} />;
}
