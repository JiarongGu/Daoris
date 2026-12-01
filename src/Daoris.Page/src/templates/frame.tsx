import type { ReactNode } from "react";
import { ui } from "../core/translate.ts";
import { places, type RailPlace } from "../core/router.ts";
import type { Key } from "../gen/contract.ts";
import { Box } from "../atoms/box.tsx";
import { Nav } from "../atoms/button.tsx";

const names: Record<RailPlace, Key> = { home: "rail.home", sessions: "rail.sessions", asks: "rail.asks", company: "rail.company" };

/// The window's frame: a rail of the places and one pane for the place shown. The rail holds only the places there are.
export function Frame({ current, children }: { current: RailPlace; children: ReactNode }) {
  return (
    <Box className="frame">
      <Box as="nav" className="rail" label={ui("rail.label")}>
        {places.map((place) => <Nav key={place} label={ui(names[place])} current={place === current} href={`#${place}`} />)}
      </Box>
      <Box as="main" className="pane">{children}</Box>
    </Box>
  );
}
