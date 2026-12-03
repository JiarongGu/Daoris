import type { Row } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import { usePress } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import "./requirement.css";

/// One requirement of a run, in the run's card and in the rail's Progress: its mark, what it is, who answered it (the check or the agent), the tier that ran, when, and
/// the acts its unit offers (a check that runs now offers its stop). A row that says what it opens (a proof: the line that gave it) has its words as the link.
export function RequirementRow({ row }: { row: Row }) {
  const press = usePress();
  return (
    <Box className="requirement" data-state={row.state}>
      <StateMark state={row.state} quiet />
      <Box className="requirement-words">
        {row.opens ? <Link href={`#${row.opens}`}><Text tone="strong">{show(row.title)}</Text></Link> : <Text tone="strong">{show(row.title)}</Text>}
        {row.detail ? <Text tone="soft">{show(row.detail)}</Text> : null}
        <RowActs row={row} press={press} primary={false} />
      </Box>
      <Box className="requirement-tier">
        {row.evidence.tier ? <Text tone="faint">{ui("evidence.tier", { tier: row.evidence.tier })}</Text> : null}
        {row.since ? <Time iso={row.since} brief /> : null}
      </Box>
    </Box>
  );
}
