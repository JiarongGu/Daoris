import { Box } from "../atoms/box.tsx";
import { later } from "../gallery/rows.ts";
import { MetaLine } from "./meta-line.tsx";
import { Until } from "./until.tsx";

/// Words joined by a dot; a folder cut in its middle, a missing item that leaves no dot, and a node.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <MetaLine items={["daoris", "main", "builder"]} />
      <Box className="gallery-narrow"><MetaLine items={["src/Daoris.Views/Rows/Accounts/AccountWindowRows.cs", false, <Until iso={later} />]} /></Box>
    </Box>
  );
}
