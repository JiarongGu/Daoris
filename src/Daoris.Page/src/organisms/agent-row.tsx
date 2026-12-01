import { useContext } from "react";
import type { Row } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import { OpenOutput } from "../core/rail.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Age } from "../atoms/time.tsx";
import { Card } from "../molecules/card.tsx";
import { MetaLine } from "../molecules/meta-line.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Until } from "../molecules/until.tsx";
import "./agent-row.css";

/// One actor at work for the line, as its unit says it: the agent, its state now (the cause worded by the unit, until when where it has a deadline), its account and the
/// tier that ran, how long it has been at it, a press to open what it gave over the cards, and the acts the unit offers (*Stop the turn*).
export function AgentRow({ row, press }: { row: Row; press: Press }) {
  const open = useContext(OpenOutput);
  const output = row.children[0];
  return (
    <Card className="agent-row" data={row.id} state={row.state}>
      <Box className="agent-main">
        <StateMark state={row.state} quiet />
        <Text tone="strong">{show(row.title)}</Text>
        {row.since ? <Age iso={row.since} /> : null}
      </Box>
      <MetaLine items={[row.waitsOn ? show(row.waitsOn) : null, row.detail ? show(row.detail) : null]} />
      {row.deadline ? <Until iso={row.deadline} /> : null}
      <Box className="agent-acts">
        {output ? <Button size="sm" onClick={() => open(output)}>{ui("rail.open")}</Button> : null}
        <RowActs row={row} press={press} primary={false} />
      </Box>
    </Card>
  );
}
