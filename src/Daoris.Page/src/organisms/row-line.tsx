import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import { panelOf } from "../core/router.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { MetaLine } from "../molecules/meta-line.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Parts } from "./parts.tsx";
import "./row-line.css";

/// One line for a row that asks nothing of the owner: its state, its title (a line's is the address of its transcript), what it is and what it waits on, since when,
/// the rows it names as chips, and the acts it offers.
export function RowLine({ row, press }: { row: Row; press: Press }) {
  const title = <Text tone="title">{show(row.title)}</Text>;
  return (
    <Box className="row-line" data-state={row.state}>
      <Box className="row-line-main">
        <StateMark state={row.state} />
        {row.kind === "line" ? <Link href={panelOf(row.id)}>{title}</Link> : title}
        {row.since ? <Time iso={row.since} brief /> : null}
      </Box>
      <MetaLine items={[row.detail ? show(row.detail) : null, row.waitsOn ? show(row.waitsOn) : null]} />
      <Parts ids={row.children} />
      <RowActs row={row} press={press} primary={false} />
    </Box>
  );
}
