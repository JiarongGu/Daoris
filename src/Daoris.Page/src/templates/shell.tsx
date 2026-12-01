import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { ActivityBar } from "../organisms/activity-bar.tsx";
import { StatusBar } from "../organisms/status-bar.tsx";
import "./shell.css";

/// The window's frame, VS Code's: the activity bar, the side panel the place gives, the pane, and the status bar. The core's shell row says which places and which
/// status items there are; a place says only what stands in its side and its pane.
export function Shell({ place, side, children }: { place: string; side: ReactNode; children: ReactNode }) {
  return (
    <Box className="shell">
      <ActivityBar place={place} />
      <Box className="shell-side">{side}</Box>
      <Box as="main" className="shell-pane">{children}</Box>
      <StatusBar />
    </Box>
  );
}
