import type { ReactNode } from "react";
import { Disclosure } from "../atoms/disclosure.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { Card } from "./card.tsx";
import "./fold.css";

/// A summary line that opens in place to what it summarises (a burst of tool runs as one counted line, then one mono line each).
export function Fold({ summary, children }: { summary: string; children: ReactNode }) {
  return (
    <Card as="div" className="fold">
      <Disclosure summary={<><Icon name="chevron" /><Text tone="soft">{summary}</Text></>}>{children}</Disclosure>
    </Card>
  );
}
