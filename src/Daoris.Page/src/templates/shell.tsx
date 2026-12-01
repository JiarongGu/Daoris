import { useEffect, type ReactNode } from "react";
import { closeFloats, useDrawerOpen, useRailShown, useSheetOpen } from "../core/rail.ts";
import { Box } from "../atoms/box.tsx";
import { ActivityBar } from "../organisms/activity-bar.tsx";
import { StatusBar } from "../organisms/status-bar.tsx";
import "./shell.css";

/// The window's frame, VS Code's: the activity bar, the side panel the place gives, the pane, the rail beside it where the place has one (the owner shows and hides it from 80rem;
/// below that it opens over the pane from the bar's chip, and under 64rem the side panel is a drawer), and the status bar. The core's shell row says which places and which status items there are; a place says only what stands in its
/// side, its pane and its rail.
export function Shell({ place, side, rail, children }: { place: string; side: ReactNode; rail?: ReactNode; children: ReactNode }) {
  const shown = useRailShown();
  const sheet = useSheetOpen();
  const drawer = useDrawerOpen();
  useEffect(() => { closeFloats(); }, [place]);   // opening a conversation from the drawer (or another place) puts it away
  const floating = drawer || (rail !== undefined && sheet);
  return (
    <Box className="shell" data-rail={rail ? (shown ? "shown" : "hidden") : "none"} data-sheet={rail && sheet ? "open" : "closed"} data-drawer={drawer ? "open" : "closed"}>
      <ActivityBar place={place} />
      <Box className="shell-side">{side}</Box>
      <Box as="main" className="shell-pane">{children}</Box>
      {rail && (shown || sheet) ? <Box className="shell-rail">{rail}</Box> : null}
      {floating ? <Box className="shell-scrim" onClick={closeFloats} /> : null}
      <StatusBar />
    </Box>
  );
}
