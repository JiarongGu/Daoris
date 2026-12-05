import { useEffect, useRef, type ReactNode } from "react";
import { useFocusTrap } from "../core/focus-trap.ts";
import { close, closeAside } from "../core/overlay.ts";
import { useDrawerOpen, useRailBeside, useRailShown, useSheetOpen, useSideShown } from "../core/rail.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { useApplyWidth, type Kind } from "../core/panel.ts";
import { Rail } from "../organisms/rail.tsx";
import { StatusBar } from "../organisms/status-bar.tsx";
import "./shell.css";

/// The window's frame below the title strip (which `Window` mounts once, above every place): the side panel the place gives, the pane, the right panel beside it where the place has one (its `kind`: a main session, a session, Home; the owner shows and hides it where the
/// pane keeps its reading column, `core/rail.ts`, and drags its width, `core/panel.ts`; narrower it opens over the pane from the bar's chip or the strip's toggle, and under 64rem the side panel is a drawer), and the status bar. The core's shell row says which places and which status items there are; a place says only what stands in its
/// side and its pane, and the kind of panel it has, if any. The drawer and the rail's sheet are overlays (`core/overlay.ts`): while one floats it is a dialog that holds the focus, Esc and the scrim put it away,
/// and the focus goes back to what opened it.
export function Shell({ place, side, kind, children }: { place: string; side: ReactNode; kind?: Kind; children: ReactNode }) {
  useApplyWidth();
  const shown = useRailShown() && kind !== undefined;
  const open = useSheetOpen() && kind !== undefined;
  const beside = useRailBeside();   // every hook is called each render, whatever the sheet does
  const sheet = open && !beside;
  useEffect(() => { if (open && beside) close(); }, [open, beside]);   // the window grew while the sheet was open: the rail stands beside the pane, and no sheet is left to answer Esc
  const drawer = useDrawerOpen();
  const sideBox = useRef<HTMLElement>(null);
  const railBox = useRef<HTMLElement>(null);
  useEffect(() => { closeAside(); }, [place]);   // opening a conversation from the drawer (or another place) puts it away
  useFocusTrap(sideBox, drawer);
  useFocusTrap(railBox, sheet);
  const floating = drawer || sheet;
  const sideShown = useSideShown();
  return (
    <Box className="shell" data-rail={shown ? "shown" : "hidden"} data-side={sideShown ? "shown" : "hidden"} data-sheet={sheet ? "open" : "closed"} data-drawer={drawer ? "open" : "closed"}>
      <Box className="shell-side" reference={sideBox} {...(drawer ? { role: "dialog", "aria-modal": true, "aria-label": ui("nav.side") } : {})}>{side}</Box>
      <Box as="main" className="shell-pane">{children}</Box>
      {shown || sheet ? <Box className="shell-rail" reference={railBox} {...(sheet ? { role: "dialog", "aria-modal": true, "aria-label": ui("rail.label") } : {})}>{kind ? <Rail kind={kind} /> : null}</Box> : null}
      {floating ? <Box className="shell-scrim" onClick={close} /> : null}
      <StatusBar />
    </Box>
  );
}
