import type { ReactNode } from "react";
import { useRailShown } from "../core/rail.ts";
import { Box } from "../atoms/box.tsx";
import { ActivityBar } from "../organisms/activity-bar.tsx";
import { StatusBar } from "../organisms/status-bar.tsx";
import "./shell.css";

/// The window's frame, VS Code's: the activity bar, the side panel the place gives, the pane, the rail beside it where the place has one (the owner shows and hides it;
/// below 80rem it stays closed), and the status bar. The core's shell row says which places and which status items there are; a place says only what stands in its
/// side, its pane and its rail.
export function Shell({ place, side, rail, children }: { place: string; side: ReactNode; rail?: ReactNode; children: ReactNode }) {
  const shown = useRailShown();
  return (
    <Box className="shell" data-rail={rail ? (shown ? "shown" : "hidden") : "none"}>
      <ActivityBar place={place} />
      <Box className="shell-side">{side}</Box>
      <Box as="main" className="shell-pane">{children}</Box>
      {rail && shown ? <Box className="shell-rail">{rail}</Box> : null}
      <StatusBar />
    </Box>
  );
}
