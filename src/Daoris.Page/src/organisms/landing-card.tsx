import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { Note } from "../molecules/note.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { RowView } from "./row-view.tsx";
import "./landing-card.css";

/// A landing, inline where the story reached it: its head is Delivery's own words (which attempt it is, and the short commit it judges), where it stands and
/// what it waits on, and how it is known; under it one line for each requirement (the checks, the reviews, the reader, the landing, what is the owner's). It is drawn
/// again in place as each requirement's line changes.
export function LandingCard({ row, press }: { row: Row; press: Press }) {
  return (
    <Card as="section" className="landing-card" label={show(row.title)} state={row.state}>
      <Box as="header" className="landing-head">
        <Heading level={3}>{show(row.title)}</Heading>
        <StateMark state={row.state} />
        <Box className="landing-head-acts"><RowActs row={row} press={press} primary={false} /></Box>
        <Box className="landing-head-meta">
          {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
          <EvidenceLine evidence={row.evidence} />
        </Box>
      </Box>
      {row.waitsOn ? <Note tone="you">{show(row.waitsOn)}</Note> : null}
      <Box className="requirements">{row.children.map((id) => <RowView key={id} id={id} />)}</Box>
    </Card>
  );
}
