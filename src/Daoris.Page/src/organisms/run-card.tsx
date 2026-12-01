import type { Row } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import { useRow, type Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { Note } from "../molecules/note.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import "./run-card.css";

/// One requirement of a run: its mark, what it is, who answered it (the gate or the agent), the tier that ran, and when.
function Requirement({ id }: { id: string }) {
  const row = useRow(id);
  if (!row) return null;
  return (
    <Box as="li" className="requirement" data-state={row.state}>
      <StateMark state={row.state} quiet />
      <Box className="requirement-words">
        <Text tone="strong">{show(row.title)}</Text>
        {row.detail ? <Text tone="soft">{show(row.detail)}</Text> : null}
      </Box>
      <Box className="requirement-tier">
        {row.evidence.tier ? <Text tone="faint">{ui("evidence.tier", { tier: row.evidence.tier })}</Text> : null}
        {row.since ? <Time iso={row.since} brief /> : null}
      </Box>
    </Box>
  );
}

/// A delivery run, inline where the story reached it: its head is Delivery's own words (which attempt it is, and the short commit it judges), where it stands and
/// what it waits on, and how it is known; under it one line for each requirement (the gates, the reviews, the reader, the landing, what is the owner's). It is drawn
/// again in place as each requirement's line changes.
export function RunCard({ row, press }: { row: Row; press: Press }) {
  return (
    <Card as="section" className="run-card" label={show(row.title)} state={row.state}>
      <Box as="header" className="run-head">
        <Heading level={3}>{show(row.title)}</Heading>
        <StateMark state={row.state} />
        <Box className="run-head-acts"><RowActs row={row} press={press} primary={false} /></Box>
        <Box className="run-head-meta">
          {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
          <EvidenceLine evidence={row.evidence} />
        </Box>
      </Box>
      {row.waitsOn ? <Note tone="you">{show(row.waitsOn)}</Note> : null}
      <Box as="ul" className="requirements">{row.children.map((id) => <Requirement key={id} id={id} />)}</Box>
    </Card>
  );
}
