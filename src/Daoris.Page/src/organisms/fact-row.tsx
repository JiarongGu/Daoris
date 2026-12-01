import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import "./fact-row.css";

/// One thing a unit states about what it describes, as a label and its value on one line with no state mark (*Repository  r*, *a.txt  +2 −1*), and the acts the unit offers
/// beside it (*Open folder*). A value too long for the line wraps under the label.
export function FactRow({ row, press }: { row: Row; press: Press }) {
  return (
    <Box className="fact" data-row={row.id}>
      <Text tone="soft">{show(row.title)}</Text>
      {row.detail ? <Text tone="strong">{show(row.detail)}</Text> : null}
      <RowActs row={row} press={press} primary={false} />
    </Box>
  );
}
