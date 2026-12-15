import type { ReactNode } from "react";
import type { Cast, Row, Words } from "../gen/views.ts";
import { ui, say } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import "./facts.css";

export function cast(value?: Cast, missing?: Words) {
  return [missing && say(missing), value?.provider, value?.model, value?.effort, value?.account].filter(Boolean).join(" · ");
}

export function fill(tokens: number, limit?: number) {
  return limit == null ? String(tokens) : `${tokens} / ${limit}`;
}

export function Facts({ items }: { items: [string, ReactNode][] }) {
  return <Box as="dl" className="facts">{items.map(([label, value], index) => value != null && value !== false &&
    <Box key={index}><Box as="dt">{label}</Box><Box as="dd">{value}</Box></Box>)}</Box>;
}

/// Adjacent short disclosures share a line until one opens.
export function DetailRow({ id, kind, shape, children }: {
  id: string; kind: string; shape?: "compact" | "bubble"; children: ReactNode;
}) {
  return <Box as="article" data={id} data-kind={kind} className={shape ? "detail-row " + shape : "detail-row"}>
    {children}
  </Box>;
}

export function Fold({ summary, children, onToggle }: { summary: ReactNode; children: ReactNode; onToggle?: (open: boolean) => void }) {
  return <Box as="details" className="disclosure" onToggle={onToggle && (event => onToggle(event.currentTarget.hasAttribute("open")))}>
    <Box as="summary"><Icon name="chevron" />{summary}</Box>
    <Box className="disclosed">{children}</Box>
  </Box>;
}

export function Wait({ row }: { row: Row }) {
  return row.wait && <Text tone="wait">{say(row.wait)}{row.until && <> · <Time iso={row.until} /></>}</Text>;
}
