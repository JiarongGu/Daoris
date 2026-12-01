import type { ReactNode } from "react";
import { toggleDrawer } from "../core/rail.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import "./bar.css";

/// The bar above a place's reading column: its title, one line under it, the state mark with its word, the parts as chips (they leave under 64rem, where a menu press opens the side panel as a drawer), and what the place offers at its end.
export function Bar({ title, sub, mark, parts, end }: { title: string; sub?: string; mark?: ReactNode; parts?: ReactNode; end?: ReactNode }) {
  return (
    <Box as="header" className="bar">
      <Box className="bar-menu"><Button size="square" variant="ghost" onClick={toggleDrawer} title={ui("nav.menu")} aria-label={ui("nav.menu")}><Icon name="menu" /></Button></Box>
      <Box className="bar-title"><Heading level={2}>{title}</Heading>{sub ? <Text tone="faint">{sub}</Text> : null}</Box>
      {mark}
      {parts}
      {end}
    </Box>
  );
}
