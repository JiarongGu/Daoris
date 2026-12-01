import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { DecisionCard } from "./decision-card.tsx";

/// One line for a row that asks nothing of the owner: its state, its title, what it waits on and since when.
function RowLine({ row }: { row: Row }) {
  return (
    <Box className="row-line">
      <StateMark state={row.state} />
      <Text tone="title">{show(row.title)}</Text>
      {row.waitsOn ? <Text tone="muted">{show(row.waitsOn)}</Text> : null}
      {row.since ? <Time iso={row.since} /> : null}
    </Box>
  );
}

/// The one renderer of a row, chosen by what the row offers: a row that needs the owner and offers acts is a decision card, any other a line. It is drawn
/// again whenever the store holds a newer version of that row, and of that row alone.
export function RowView({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  return <Box as="article" className="row" data={id}>{row.state === "NeedsYou" && row.acts.length > 0 ? <DecisionCard row={row} press={press} /> : <RowLine row={row} />}</Box>;
}
