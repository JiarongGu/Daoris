import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Icon } from "../atoms/icon.tsx";
import "./facts.css";

export function Facts({ items }: { items: [string, ReactNode][] }) {
  return <Box as="dl" data-facts="">{items.map(([label, value], index) => value != null && value !== false &&
    <Box key={index}><Box as="dt">{label}</Box><Box as="dd">{value}</Box></Box>)}</Box>;
}

/// `open` gives the disclosure to whoever remembers it. A `lazy` one draws what it holds only while it is open.
export function Fold({ summary, children, onToggle, open, lazy }: {
  summary: ReactNode; children: ReactNode; onToggle?: (open: boolean) => void; open?: boolean; lazy?: boolean;
}) {
  return <Box as="details" data-disclosure="" open={open} onToggle={onToggle && (event => onToggle(event.currentTarget.hasAttribute("open")))}>
    <Box as="summary"><Icon name="chevron" />{summary}</Box>
    {(!lazy || open) && <Box data-disclosed="">{children}</Box>}
  </Box>;
}
