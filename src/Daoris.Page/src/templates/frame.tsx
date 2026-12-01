import type { ReactNode } from "react";
import { ui } from "../core/translate.ts";
import { places, type Place } from "../core/router.ts";
import { Box } from "../atoms/box.tsx";
import { Nav } from "../atoms/button.tsx";

/// The window's frame: a rail of the places and one pane for the place shown. The rail holds only the places there are.
export function Frame({ current, children }: { current: Place; children: ReactNode }) {
  return (
    <Box className="frame">
      <Box as="nav" className="rail" label={ui("rail.label")}>
        {places.map((place) => <Nav key={place} label={ui(`rail.${place}`)} current={place === current} href={`#${place}`} />)}
      </Box>
      <Box as="main" className="pane">{children}</Box>
    </Box>
  );
}
