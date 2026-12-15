import type { ReactNode } from "react";
import type { Cast, Row } from "../gen/views.ts";
import { ui, say } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Disclosure } from "../atoms/disclosure.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";

export function cast(value?: Cast) {
  return [value?.provider, value?.model, value?.effort, value?.account].filter(Boolean).join(" · ") || ui("views.unreported");
}

export function Facts({ items }: { items: [string, ReactNode][] }) {
  return <Box as="dl" className="facts">{items.map(([label, value], index) => value != null && value !== false &&
    <Box key={index}><Box as="dt">{label}</Box><Box as="dd">{value}</Box></Box>)}</Box>;
}

export function Fold({ summary, children }: { summary: ReactNode; children: ReactNode }) {
  return <Disclosure summary={<><Icon name="chevron" />{summary}</>}>{children}</Disclosure>;
}

export function Wait({ row }: { row: Row }) {
  return row.wait && <Text tone="wait">{say(row.wait)}{row.until && <> · <Time iso={row.until} /></>}</Text>;
}
