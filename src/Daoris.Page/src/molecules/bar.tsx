import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import "./bar.css";

/// The bar above a place's reading column: its title, one line under it, the state mark with its word, the parts as chips (they leave under 64rem, where the title strip's sidebar toggle opens the side panel as a drawer), and what the place offers at its end.
export function Bar({ title, sub, mark, parts, end }: { title: string; sub?: string; mark?: ReactNode; parts?: ReactNode; end?: ReactNode }) {
  return (
    <Box as="header" className="bar">
      <Box className="bar-title"><Heading level={2}>{title}</Heading>{sub ? <Text tone="faint">{sub}</Text> : null}</Box>
      {mark}
      {parts}
      {end}
    </Box>
  );
}
