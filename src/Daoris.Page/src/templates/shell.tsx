import { useEffect, useRef, type ReactNode } from "react";
import { useFocusTrap } from "../core/focus-trap.ts";
import { close, closeAside } from "../core/overlay.ts";
import { useDrawerOpen, useRailShown, useSheetOpen, useSideShown } from "../core/rail.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { ActivityBar } from "../organisms/activity-bar.tsx";
import { StatusBar } from "../organisms/status-bar.tsx";
import { TitleStrip } from "../organisms/title-strip.tsx";
import "./shell.css";

/// The window's frame, VS Code's: the title strip across the top (the window's own title bar), the activity bar, the side panel the place gives, the pane, the rail beside it where the place has one (the owner shows and hides it from 80rem;
/// below that it opens over the pane from the bar's chip, and under 64rem the side panel is a drawer), and the status bar. The core's shell row says which places and which status items there are; a place says only what stands in its
/// side, its pane and its rail. The drawer and the rail's sheet are overlays (`core/overlay.ts`): while one floats it is a dialog that holds the focus, Esc and the scrim put it away,
/// and the focus goes back to what opened it.
export function Shell({ place, side, rail, children }: { place: string; side: ReactNode; rail?: ReactNode; children: ReactNode }) {
  const shown = useRailShown();
  const sheet = useSheetOpen() && rail !== undefined;
  const drawer = useDrawerOpen();
  const sideBox = useRef<HTMLElement>(null);
  const railBox = useRef<HTMLElement>(null);
  useEffect(() => { closeAside(); }, [place]);   // opening a conversation from the drawer (or another place) puts it away
  useFocusTrap(sideBox, drawer);
  useFocusTrap(railBox, sheet);
  const floating = drawer || sheet;
  const sideShown = useSideShown();
  return (
    <Box className="shell" data-rail={rail ? (shown ? "shown" : "hidden") : "none"} data-side={sideShown ? "shown" : "hidden"} data-sheet={sheet ? "open" : "closed"} data-drawer={drawer ? "open" : "closed"}>
      <TitleStrip />
      <ActivityBar place={place} />
      <Box className="shell-side" reference={sideBox} {...(drawer ? { role: "dialog", "aria-modal": true, "aria-label": ui("nav.side") } : {})}>{side}</Box>
      <Box as="main" className="shell-pane">{children}</Box>
      {rail && (shown || sheet) ? <Box className="shell-rail" reference={railBox} {...(sheet ? { role: "dialog", "aria-modal": true, "aria-label": ui("rail.label") } : {})}>{rail}</Box> : null}
      {floating ? <Box className="shell-scrim" onClick={close} /> : null}
      <StatusBar />
    </Box>
  );
}
