import type { Row } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import { OpensAt } from "../molecules/opens-at.tsx";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Meter } from "../atoms/meter.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import "./fact-row.css";

/// One thing a unit states about what it describes, as a label and its value on one line with no state mark (*Repository  r*, *a.txt  +2 −1*), and the acts the unit offers
/// beside it (*Open folder*). A value too long for the line wraps under the label. A fact with a share (a context, an account's window) draws it as a bar under the line,
/// with when it resets, in the unit's words (a countdown and the clock), else as the row's deadline.
export function FactRow({ row, press }: { row: Row; press: Press }) {
  const share = row.figures?.share;
  return (
    <Box className="fact" data-row={row.id}>
      {row.opens ? <OpensAt row={row}>{show(row.title)}</OpensAt> : <Text tone="soft">{show(row.title)}</Text>}
      {row.detail ? <Text tone="strong">{show(row.detail)}</Text> : null}
      {share !== undefined ? <Meter share={share} label={show(row.detail ?? row.title)} /> : null}
      {share !== undefined && row.waitsOn ? <Text tone="faint">{show(row.waitsOn)}</Text> : row.deadline ? <Text tone="faint">{ui("meter.resets")} <Time iso={row.deadline} brief /></Text> : null}
      <RowActs row={row} press={press} primary={false} />
    </Box>
  );
}
